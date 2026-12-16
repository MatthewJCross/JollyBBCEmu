using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using JollyBBCEmu.Core;
using JollyBBCEmu.Disk;
using JollyBBCEmu.Video;
using NAudio.Wave;

namespace JollyBBCEmu.Game
{
    internal sealed record MachineStatus(string State, long Frames, long Cycles, ushort Pc, byte A, byte X, byte Y, byte Sp, byte P, int RomBank, byte IrqFlags, byte Ula, int CrtcStart, int CrtcCursor, bool AudioAvailable, string? Error, string BootStage = "", long Fields = 0, long VSyncPulses = 0, long IrqEntries = 0, long WaitCycles = 0, byte Ier = 0, bool CursorVisible = false, bool DiskController = false, byte DiskStatus = 0, byte DiskResult = 0, bool DiskMotor = false, long DiskReads = 0, long DiskWrites = 0, long DiskErrors = 0, long NmiEntries = 0, long DiskCommands = 0);

    internal sealed class EmulatorSession : IDisposable
    {
        private readonly CancellationTokenSource cancellation = new();
        private readonly ConcurrentQueue<Action<BbcMachine>> operations = new();
        private readonly object frameLock = new();
        private readonly byte[] latest = new byte[BbcDisplay.Width * BbcDisplay.Height * 4];
        private readonly Task worker;
        private MachineStatus snapshot = new("Initialising", 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, false, null);
        private int frameAvailable;
        private int speed = 100;
        private int unlimited;
        private int paused;
        private int muted;
        private int volume = 70;
        private bool disposed;

        public EmulatorSession(byte[] os, byte[] basic, byte[]? dfs, DfsDiskImage? disk0, DfsDiskImage? disk1, bool bootDisk = false)
        {
            worker = Task.Factory.StartNew(() => Run(os, basic, dfs, disk0, disk1, bootDisk), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
        }

        public MachineStatus Status => Volatile.Read(ref snapshot);
        public bool IsPaused => Volatile.Read(ref paused) != 0;

        public void Configure(int percent, bool fast, bool mute, int level)
        {
            Volatile.Write(ref speed, Math.Clamp(percent, 10, 1000));
            Volatile.Write(ref unlimited, fast ? 1 : 0);
            Volatile.Write(ref muted, mute ? 1 : 0);
            Volatile.Write(ref volume, Math.Clamp(level, 0, 100));
        }

        public void Pause(bool value)
        {
            Volatile.Write(ref paused, value ? 1 : 0);
        }

        public void Break(bool cold, bool shiftBoot = false)
        {
            operations.Enqueue(machine =>
            {
                machine.Reset(cold, shiftBoot);
                Pause(false);
            });
        }

        public void MountDisk(int drive, DfsDiskImage? image)
        {
            operations.Enqueue(machine => machine.Bus.Floppy.Mount(drive, image));
        }

        public void Key(int hostId, BbcKeyStroke stroke, bool down)
        {
            operations.Enqueue(machine => machine.Input.SetMappedKey(machine, hostId, stroke, down));
        }

        public void ClearKeys()
        {
            operations.Enqueue(machine => machine.Input.Clear(machine));
        }

        public bool CopyFrame(byte[] target)
        {
            lock (frameLock)
            {
                if (frameAvailable == 0 || target.Length < latest.Length)
                {
                    return false;
                }

                Buffer.BlockCopy(latest, 0, target, 0, latest.Length);
                return true;
            }
        }

        private void PublishFrame(BbcMachine machine)
        {
            lock (frameLock)
            {
                Buffer.BlockCopy(machine.Display.Pixels, 0, latest, 0, latest.Length);
                frameAvailable = 1;
            }
        }

        private void PublishStatus(BbcMachine machine, string state, bool audio, string? error)
        {
            var cpu = machine.Cpu;
            var bus = machine.Bus;
            Volatile.Write(ref snapshot, new MachineStatus(state, machine.Frames, machine.TotalCycles, cpu.PC, cpu.A, cpu.X, cpu.Y, cpu.SP, cpu.P, bus.RomBank, bus.SystemVia.InterruptFlags, bus.Ula.Control, bus.Crtc.Start, bus.Crtc.Cursor, audio, error, machine.BootStage, bus.Crtc.Fields, bus.Crtc.VSyncPulses, machine.IrqEntries, bus.BusWaitCycles, bus.SystemVia.InterruptEnable, bus.Crtc.CursorVisible(bus.Crtc.Fields), bus.Floppy.Fitted, bus.Floppy.Status, bus.Floppy.LastResult, bus.Floppy.Motor, bus.Floppy.BytesRead, bus.Floppy.BytesWritten, bus.Floppy.Errors, machine.NmiEntries, bus.Floppy.Commands));
        }

        public bool SaveDiagnostics(string path)
        {
            if (worker.IsCompleted)
            {
                return false;
            }

            operations.Enqueue(machine =>
            {
                try
                {
                    File.WriteAllText(path, machine.CreateDiagnostics());
                }
                catch (Exception ex)
                {
                    Volatile.Write(ref snapshot, Status with
                    {
                        Error = "Diagnostics: " + ex.Message
                    });
                }
            });
            return true;
        }

        private void Run(byte[] os, byte[] basic, byte[]? dfs, DfsDiskImage? disk0, DfsDiskImage? disk1, bool bootDisk)
        {
            WaveOut? output = null;
            BufferedWaveProvider? audio = null;
            BbcMachine? machine = null;
            try
            {
                machine = new BbcMachine(os, basic, dfs);
                machine.Bus.Floppy.Mount(0, disk0);
                machine.Bus.Floppy.Mount(1, disk1);
                if (bootDisk)
                {
                    machine.Reset(true, true);
                }

                try
                {
                    audio = new BufferedWaveProvider(new WaveFormat(44100, 16, 1), TimeSpan.FromMilliseconds(250))
                    {
                        DiscardOnBufferOverflow = true,
                        ReadFully = true
                    };
                    output = new WaveOut();
                    output.Init(audio);
                    output.Play();
                }
                catch
                {
                    output?.Dispose();
                    output = null;
                    audio = null;
                }

                Stopwatch clock = Stopwatch.StartNew();
                double next = clock.Elapsed.TotalSeconds;
                bool audioLive = false;
                bool lastFast = false;
                int lastSpeed = 0;
                while (!cancellation.IsCancellationRequested)
                {
                    while (operations.TryDequeue(out Action<BbcMachine>? operation))
                    {
                        operation(machine);
                    }

                    bool fast = Volatile.Read(ref unlimited) != 0;
                    int percent = Volatile.Read(ref speed);
                    bool run = !IsPaused && !machine.Cpu.IsHalted;
                    if (output != null)
                    {
                        output.Volume = Volatile.Read(ref volume) / 100f;
                    }

                    bool audioWanted = run && !fast && percent == 100 && Volatile.Read(ref muted) == 0 && audio != null;
                    if (audioLive != audioWanted)
                    {
                        audio?.ClearBuffer();
                        audioLive = audioWanted;
                    }

                    if (!run)
                    {
                        PublishFrame(machine);
                        PublishStatus(machine, machine.Cpu.IsHalted ? "CPU halted — press Break or Power cycle" : "Paused", output != null, null);
                        next = clock.Elapsed.TotalSeconds;
                        cancellation.Token.WaitHandle.WaitOne(10);
                        continue;
                    }

                    if (lastFast != fast || lastSpeed != percent)
                    {
                        next = clock.Elapsed.TotalSeconds;
                        lastFast = fast;
                        lastSpeed = percent;
                    }

                    bool completed = machine.RunFrame();
                    PublishFrame(machine);
                    PublishStatus(machine, completed ? "Running" : "CPU halted", output != null, null);
                    if (audioLive && audio != null)
                    {
                        if (audio.BufferedDuration > TimeSpan.FromMilliseconds(180))
                        {
                            audio.ClearBuffer();
                        }

                        audio.AddSamples(machine.Bus.Sound.Buffer, 0, machine.Bus.Sound.Count);
                    }

                    if (!fast)
                    {
                        next += 2.0 / percent;
                        double remaining = next - clock.Elapsed.TotalSeconds;
                        if (remaining > 0.001)
                        {
                            cancellation.Token.WaitHandle.WaitOne(Math.Max(1, (int)(remaining * 1000)));
                        }
                        else if (remaining < -0.1)
                        {
                            next = clock.Elapsed.TotalSeconds;
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                string detail = ex.ToString();
                if (machine != null)
                {
                    try
                    {
                        string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JollyBBCEmu", "Diagnostics");
                        Directory.CreateDirectory(directory);
                        string path = Path.Combine(directory, $"bbc-error-{DateTime.Now:yyyyMMdd-HHmmss-fff}.log");
                        File.WriteAllText(path, detail + Environment.NewLine + machine.CreateDiagnostics());
                        detail = ex.Message + " | Diagnostics: " + path;
                    }
                    catch
                    {
                        // Preserve the original error if writing the log is unavailable.
                    }
                }

                Volatile.Write(ref snapshot, Status with
                {
                    State = "Emulation stopped",
                    Error = detail
                });
            }
            finally
            {
                output?.Stop();
                output?.Dispose();
            }
        }

        public void Dispose()
        {
            if (disposed)
            {
                return;
            }

            disposed = true;
            cancellation.Cancel();
            try
            {
                worker.GetAwaiter().GetResult();
            }
            finally
            {
                cancellation.Dispose();
            }
        }
    }
}
