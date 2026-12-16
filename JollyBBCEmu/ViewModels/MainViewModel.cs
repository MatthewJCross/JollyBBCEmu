using System.Diagnostics;
using System.IO;
using System.Windows.Input;
using JollyBBCEmu.Core;
using JollyBBCEmu.Disk;
using JollyBBCEmu.Game;
using JollyBBCEmu.Video;
using JollyBBCEmu.Services;
using Microsoft.Win32;

namespace JollyBBCEmu.ViewModels
{
    public sealed class MainViewModel : ViewModelBase, IDisposable
    {
        private EmulatorSession? session;
        private byte[]? os;
        private byte[]? basic;
        private byte[]? dfs;
        private readonly DfsDiskImage?[] disks = new DfsDiskImage?[2];
        private string dfsName = "Missing";
        private string diskInfo = "Drive 0: Empty | Drive 1: Empty";
        private string diskActivity = "";
        private bool diskMotor;
        private string osName = "Missing";
        private string basicName = "Missing";
        private string state = "Load BBC MOS and BASIC ROMs";
        private string message = "Place your ROMs in the ROMs folder, or load them manually.";
        private string firmware = "MOS: Missing | BASIC: Missing | DFS: Missing";
        private string registers = "";
        private string performance = "";
        private string hardware = "";
        private string renderer = "Waiting for DirectX";
        private string pauseLabel = "Pause";
        private int speed = 100;
        private int volume = 70;
        private bool unlimited;
        private bool mute;
        private bool rawDisplay;
        private bool logicalKeyboard = true;
        private bool displayTest;
        private readonly byte[] testPixels = DisplayTestPattern.Create();
        private CancellationTokenSource? bootTestCancellation;
        private bool disposed;
        private readonly Stopwatch rateClock = Stopwatch.StartNew();
        private long lastFrames;
        private double rateTime;
        private double fps;

        public MainViewModel()
        {
            LoadOsCommand = new RelayCommand(() => LoadRom(true));
            LoadBasicCommand = new RelayCommand(() => LoadRom(false));
            LoadDfsCommand = new RelayCommand(LoadDfsRom);
            MountDisk0Command = new RelayCommand(() => MountDisk(0));
            MountDisk1Command = new RelayCommand(() => MountDisk(1));
            EjectDisk0Command = new RelayCommand(() => EjectDisk(0));
            EjectDisk1Command = new RelayCommand(() => EjectDisk(1));
            SaveDisk0Command = new RelayCommand(() => SaveDiskCopy(0));
            SaveDisk1Command = new RelayCommand(() => SaveDiskCopy(1));
            BootDiskCommand = new RelayCommand(BootDisk);
            DiagnosticDiskCommand = new RelayCommand(MountDiagnosticDisk);
            DiskTestCommand = new RelayCommand(() => _ = RunDiskTestAsync());
            BreakCommand = new RelayCommand(() => Reset(false));
            PowerCommand = new RelayCommand(() => Reset(true));
            PauseCommand = new RelayCommand(TogglePause);
            NormalSpeedCommand = new RelayCommand(() =>
            {
                Speed = 100;
                Unlimited = false;
            });
            DiagnosticsCommand = new RelayCommand(SaveDiagnostics);
            SelfTestCommand = new RelayCommand(SelfTest);
            BootTestCommand = new RelayCommand(() => _ = RunBootTestAsync());
        }

        public ICommand LoadOsCommand { get; }
        public ICommand LoadBasicCommand { get; }
        public ICommand LoadDfsCommand { get; }
        public ICommand MountDisk0Command { get; }
        public ICommand MountDisk1Command { get; }
        public ICommand EjectDisk0Command { get; }
        public ICommand EjectDisk1Command { get; }
        public ICommand SaveDisk0Command { get; }
        public ICommand SaveDisk1Command { get; }
        public ICommand BootDiskCommand { get; }
        public ICommand DiagnosticDiskCommand { get; }
        public ICommand DiskTestCommand { get; }
        public ICommand BreakCommand { get; }
        public ICommand PowerCommand { get; }
        public ICommand PauseCommand { get; }
        public ICommand NormalSpeedCommand { get; }
        public ICommand DiagnosticsCommand { get; }
        public ICommand SelfTestCommand { get; }
        public ICommand BootTestCommand { get; }

        public string State
        {
            get => state;
            private set => SetProperty(ref state, value);
        }

        public string Message
        {
            get => message;
            private set => SetProperty(ref message, value);
        }

        public string Firmware
        {
            get => firmware;
            private set => SetProperty(ref firmware, value);
        }

        public string DiskInfo
        {
            get => diskInfo;
            private set => SetProperty(ref diskInfo, value);
        }

        public string DiskActivity
        {
            get => diskActivity;
            private set => SetProperty(ref diskActivity, value);
        }

        public bool DiskMotor
        {
            get => diskMotor;
            private set => SetProperty(ref diskMotor, value);
        }

        public bool Drive0Writable
        {
            get => disks[0]?.WriteProtected == false;
            set => SetWritable(0, value);
        }

        public bool Drive1Writable
        {
            get => disks[1]?.WriteProtected == false;
            set => SetWritable(1, value);
        }

        public string Registers
        {
            get => registers;
            private set => SetProperty(ref registers, value);
        }

        public string Performance
        {
            get => performance;
            private set => SetProperty(ref performance, value);
        }

        public string Hardware
        {
            get => hardware;
            private set => SetProperty(ref hardware, value);
        }

        public string Renderer
        {
            get => renderer;
            set => SetProperty(ref renderer, value);
        }

        public string PauseLabel
        {
            get => pauseLabel;
            private set => SetProperty(ref pauseLabel, value);
        }

        public int Speed
        {
            get => speed;
            set
            {
                SetProperty(ref speed, value);
                Configure();
            }
        }

        public int Volume
        {
            get => volume;
            set
            {
                SetProperty(ref volume, value);
                Configure();
            }
        }

        public bool Unlimited
        {
            get => unlimited;
            set
            {
                SetProperty(ref unlimited, value);
                Configure();
            }
        }

        public bool Mute
        {
            get => mute;
            set
            {
                SetProperty(ref mute, value);
                Configure();
            }
        }

        public bool LogicalKeyboard
        {
            get => logicalKeyboard;
            set
            {
                if (SetProperty(ref logicalKeyboard, value))
                {
                    ClearKeys();
                    Message = value ? "PC keyboard symbols selected. Click display to type." : "BBC physical keyboard selected. Click display to play.";
                }
            }
        }

        public bool RawDisplay
        {
            get => Volatile.Read(ref rawDisplay);
            set
            {
                if (RawDisplay == value)
                {
                    return;
                }

                Volatile.Write(ref rawDisplay, value);
                OnPropertyChanged(nameof(RawDisplay));
            }
        }

        public bool DisplayTest
        {
            get => Volatile.Read(ref displayTest);
            set
            {
                if (DisplayTest == value)
                {
                    return;
                }

                Volatile.Write(ref displayTest, value);
                OnPropertyChanged(nameof(DisplayTest));
                Message = value ? "Display test pattern (independent of BBC CPU and ROMs)." : "Live BBC framebuffer. Click display to type.";
            }
        }

        public void AutoLoad()
        {
            try
            {
                string root = Path.Combine(AppContext.BaseDirectory, "ROMs");
                string? osPath = FindRom(root, ["OS12.ROM", "OS120.ROM", "OS1.20.ROM", "MOS120.ROM", "MOS12.ROM", "OS.ROM", "OS12.BIN", "OS.BIN", "BBCOS.ROM", "MOS.ROM"]);
                string? basicPath = FindRom(root, ["BASIC2.ROM", "BASICII.ROM", "BASIC20.ROM", "BASIC.ROM", "BASIC2.BIN", "BASIC.BIN"]);
                if (osPath != null)
                {
                    os = ReadRom(osPath, true);
                    osName = Path.GetFileName(osPath);
                }

                if (basicPath != null)
                {
                    basic = ReadRom(basicPath, false);
                    basicName = Path.GetFileName(basicPath);
                }

                string? dfsPath = FindRom(root, ["DFS.ROM", "DFS120.ROM", "DFS1.20.ROM", "DFS090.ROM", "DFS0.90.ROM", "DNFS.ROM", "DFS.BIN", "DFS120.BIN"]);
                string? dfsError = null;
                if (dfsPath != null)
                {
                    try
                    {
                        dfs = ReadDfsRom(dfsPath);
                        dfsName = Path.GetFileName(dfsPath);
                    }
                    catch (Exception ex)
                    {
                        dfsError = ex.Message;
                        Logger.Warning(dfsError);
                    }
                }

                RefreshFirmware();
                BootIfReady();
                if (dfsError != null)
                {
                    Message = dfsError;
                }
            }
            catch (Exception ex)
            {
                Message = ex.Message;
                RefreshFirmware();
            }
        }

        private static string? FindRom(string root, string[] names)
        {
            if (!Directory.Exists(root))
            {
                return null;
            }

            string[] files = Directory.GetFiles(root);
            foreach (string name in names)
            {
                string? path = files.FirstOrDefault(file => string.Equals(Path.GetFileName(file), name, StringComparison.OrdinalIgnoreCase));
                if (path != null)
                {
                    return path;
                }
            }

            return null;
        }

        private static byte[] ReadRom(string path, bool system)
        {
            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length != 16384)
            {
                throw new InvalidDataException($"Expected a 16 KiB BBC ROM, got {bytes.Length} bytes: {Path.GetFileName(path)}.");
            }

            if (system)
            {
                int reset = bytes[0x3FFC] | bytes[0x3FFD] << 8;
                if (reset < 0xC000 || (reset >= 0xFC00 && reset < 0xFF00) || reset == 0xFFFF)
                {
                    throw new InvalidDataException($"Invalid MOS reset vector &{reset:X4}. Check that the OS ROM is not a BASIC ROM.");
                }
            }
            else if ((bytes[6] & 0x40) == 0)
            {
                throw new InvalidDataException("The ROM does not have the expected BBC language ROM header. Select BASIC II.");
            }

            return bytes;
        }

        private void LoadRom(bool system)
        {
            var dialog = new OpenFileDialog
            {
                Title = system ? "Select BBC MOS 1.20" : "Select BBC BASIC II",
                Filter = "ROM images (*.rom;*.bin)|*.rom;*.bin|All files (*.*)|*.*"
            };

            if (dialog.ShowDialog() != true)
            {
                return;
            }

            try
            {
                byte[] rom = ReadRom(dialog.FileName, system);
                if (system)
                {
                    os = rom;
                    osName = Path.GetFileName(dialog.FileName);
                }
                else
                {
                    basic = rom;
                    basicName = Path.GetFileName(dialog.FileName);
                }

                RefreshFirmware();
                BootIfReady();
            }
            catch (Exception ex)
            {
                Message = ex.Message;
            }
        }

        private static byte[] ReadDfsRom(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            if (bytes.Length is not (8192 or 16384) || (bytes[6] & 0x80) == 0)
            {
                throw new InvalidDataException("Select an 8 or 16 KiB BBC service ROM for the Intel 8271 DFS controller.");
            }

            if (bytes.Length == 8192)
            {
                byte[] mirrored = new byte[16384];
                Buffer.BlockCopy(bytes, 0, mirrored, 0, 8192);
                Buffer.BlockCopy(bytes, 0, mirrored, 8192, 8192);
                return mirrored;
            }

            return bytes;
        }

        private void LoadDfsRom()
        {
            var dialog = new OpenFileDialog
            {
                Title = "Select an Intel 8271 DFS ROM",
                Filter = "ROM images (*.rom;*.bin)|*.rom;*.bin|All files (*.*)|*.*"
            };

            if (dialog.ShowDialog() != true)
            {
                return;
            }

            try
            {
                dfs = ReadDfsRom(dialog.FileName);
                dfsName = Path.GetFileName(dialog.FileName);
                RefreshFirmware();
                BootIfReady();
            }
            catch (Exception ex)
            {
                Message = ex.Message;
            }
        }

        private void RefreshFirmware()
        {
            Firmware = $"MOS: {osName}  |  BASIC: {basicName}  |  DFS: {dfsName}";
        }

        private void BootIfReady(bool shiftBoot = false)
        {
            if (disposed || os == null || basic == null)
            {
                State = "Waiting for ROMs";
                return;
            }

            EmulatorSession? previous = Interlocked.Exchange(ref session, null);
            previous?.Dispose();
            var current = new EmulatorSession(os, basic, dfs, disks[0], disks[1], shiftBoot);
            Volatile.Write(ref session, current);
            Configure();
            lastFrames = 0;
            rateTime = rateClock.Elapsed.TotalSeconds;
            fps = 0;
            PauseLabel = "Pause";
            Message = dfs == null ? "Click display to type. Load an 8271 DFS ROM for disk support." : "Click display to type. F12 = BREAK; Shift+F12 = disk boot.";
            State = "Booting BBC Model B";
            Logger.Info($"Booting BBC Model B with {osName}, {basicName}, DFS {dfsName}.");
        }

        public void Reset(bool cold, bool shiftBoot = false)
        {
            var current = Volatile.Read(ref session);
            if (cold || current == null || current.Status.State == "Emulation stopped")
            {
                BootIfReady(shiftBoot);
            }
            else
            {
                current.Break(false, shiftBoot);
                PauseLabel = "Pause";
                Message = shiftBoot ? "SHIFT+BREAK asserted." : "BREAK asserted.";
            }
        }

        private void MountDisk(int drive)
        {
            var dialog = new OpenFileDialog
            {
                Title = $"Mount DFS disk in physical drive {drive}",
                Filter = "BBC DFS disk images (*.ssd;*.dsd)|*.ssd;*.dsd"
            };

            if (dialog.ShowDialog() != true)
            {
                return;
            }

            try
            {
                DfsDiskImage image = DfsDiskImage.Load(dialog.FileName);
                ReplaceDisk(drive, image);
            }
            catch (Exception ex)
            {
                Message = "Disk: " + ex.Message;
                Logger.Error(Message, ex);
            }
        }

        private void MountDiagnosticDisk()
        {
            ReplaceDisk(0, DfsDiskImage.CreateBootTest());
        }

        private bool ConfirmDiscard(int drive)
        {
            return disks[drive]?.Dirty != true || DialogService.Confirm($"Drive {drive} contains unsaved changes. Discard those changes?");
        }

        private void ReplaceDisk(int drive, DfsDiskImage image)
        {
            if (!ConfirmDiscard(drive))
            {
                return;
            }

            disks[drive] = image;
            Volatile.Read(ref session)?.MountDisk(drive, image);
            RefreshDiskInfo();
            Message = dfs == null ? $"Mounted {image.Name}. Load an Intel 8271 DFS ROM first." : $"Mounted {image.Name} in drive {drive} (read-only). {(drive == 0 ? "Click Boot disk or enter *CAT." : "Use *DRIVE 1 and *CAT.")}";
            Logger.Info(Message);
        }

        private void EjectDisk(int drive)
        {
            if (disks[drive] == null || !ConfirmDiscard(drive))
            {
                return;
            }

            disks[drive] = null;
            Volatile.Read(ref session)?.MountDisk(drive, null);
            RefreshDiskInfo();
            Message = $"Drive {drive} ejected.";
        }

        private void SetWritable(int drive, bool enabled)
        {
            if (disks[drive] is DfsDiskImage image)
            {
                image.WriteProtected = !enabled;
                Message = enabled ? $"Drive {drive} write-enabled in memory. Use Save disk copy to keep changes." : $"Drive {drive} write-protected.";
            }

            RefreshDiskInfo();
        }

        private void RefreshDiskInfo()
        {
            DiskInfo = $"Drive 0: {disks[0]?.Description ?? "Empty"}  |  Drive 1: {disks[1]?.Description ?? "Empty"}";
            OnPropertyChanged(nameof(Drive0Writable));
            OnPropertyChanged(nameof(Drive1Writable));
        }

        private void SaveDiskCopy(int drive)
        {
            if (disks[drive] is not DfsDiskImage image)
            {
                Message = $"Drive {drive} is empty.";
                return;
            }

            string extension = image.Sides == 1 ? ".ssd" : ".dsd";
            var dialog = new SaveFileDialog
            {
                Title = "Save modified disk as a copy",
                Filter = $"DFS image (*{extension})|*{extension}",
                FileName = Path.GetFileNameWithoutExtension(image.Name) + "_copy" + extension,
                DefaultExt = extension,
                AddExtension = true,
                OverwritePrompt = true
            };

            if (dialog.ShowDialog() != true)
            {
                return;
            }

            try
            {
                image.SaveCopy(dialog.FileName);
                RefreshDiskInfo();
                Message = $"Saved disk copy: {dialog.FileName}";
            }
            catch (Exception ex)
            {
                Message = "Save disk: " + ex.Message;
                Logger.Error(Message, ex);
            }
        }

        private void BootDisk()
        {
            if (dfs == null || disks[0] == null)
            {
                Message = "Load an Intel 8271 DFS ROM and mount an SSD/DSD in drive 0 before disk boot.";
                return;
            }

            if (os == null || basic == null)
            {
                Message = "Load MOS and BASIC ROMs first.";
                return;
            }

            Reset(false, true);
            Message = "SHIFT+BREAK disk boot. If the disk has no !BOOT, use *CAT and CHAIN or *RUN.";
        }

        public bool ConfirmClose()
        {
            return !disks.Any(disk => disk?.Dirty == true) || DialogService.Confirm("There are unsaved disk changes. Close without saving a copy?");
        }

        private void TogglePause()
        {
            var current = Volatile.Read(ref session);
            if (current == null)
            {
                return;
            }

            bool paused = !current.IsPaused;
            current.Pause(paused);
            PauseLabel = paused ? "Resume" : "Pause";
        }

        private void Configure()
        {
            Volatile.Read(ref session)?.Configure(Speed, Unlimited, Mute, Volume);
        }

        public void Key(int hostId, BbcKeyStroke stroke, bool down)
        {
            Volatile.Read(ref session)?.Key(hostId, stroke, down);
        }

        public void ClearKeys()
        {
            Volatile.Read(ref session)?.ClearKeys();
        }

        public bool CopyFrame(byte[] pixels)
        {
            if (DisplayTest)
            {
                if (pixels.Length < testPixels.Length)
                {
                    return false;
                }

                Buffer.BlockCopy(testPixels, 0, pixels, 0, testPixels.Length);
                return true;
            }

            return Volatile.Read(ref session)?.CopyFrame(pixels) == true;
        }

        public void RefreshStatus()
        {
            DiskInfo = $"Drive 0: {disks[0]?.Description ?? "Empty"}  |  Drive 1: {disks[1]?.Description ?? "Empty"}";
            var current = Volatile.Read(ref session);
            if (current == null)
            {
                return;
            }

            MachineStatus status = current.Status;
            State = status.State == "Running" ? $"Running — {status.BootStage}" : status.State;
            double now = rateClock.Elapsed.TotalSeconds;
            if (status.Frames < lastFrames)
            {
                lastFrames = status.Frames;
                rateTime = now;
                fps = 0;
            }
            else if (now - rateTime >= 0.5)
            {
                fps = (status.Frames - lastFrames) / (now - rateTime);
                lastFrames = status.Frames;
                rateTime = now;
            }

            Performance = $"Emulation: {fps:F1} fps  |  {fps * 2:F0}%  |  Cycles: {status.Cycles:N0}  |  Audio: {(status.AudioAvailable ? "Ready" : "Unavailable")}";
            Registers = $"PC &{status.Pc:X4}   A &{status.A:X2}   X &{status.X:X2}   Y &{status.Y:X2}   SP &{status.Sp:X2}   P &{status.P:X2}";
            Hardware = $"ROM &{status.RomBank:X2}  IFR/IER &{status.IrqFlags:X2}/&{status.Ier:X2}  ULA &{status.Ula:X2}  CRTC &{status.CrtcStart:X4}/&{status.CrtcCursor:X4}  IRQs {status.IrqEntries:N0}  VSYNC {status.VSyncPulses:N0}  CUR {(status.CursorVisible ? "ON" : "OFF")}";
            DiskMotor = status.DiskMotor;
            DiskActivity = status.DiskController ? $"8271 {(status.DiskMotor ? "MOTOR ON" : "idle")}  ST &{status.DiskStatus:X2}  RES &{status.DiskResult:X2}  CMD {status.DiskCommands:N0}  Read {status.DiskReads:N0} B  Write {status.DiskWrites:N0} B  NMI {status.NmiEntries:N0}  Errors {status.DiskErrors:N0}" : "8271 not fitted (load DFS ROM)";
            if (status.Error != null)
            {
                Message = status.Error;
            }
        }

        private void SaveDiagnostics()
        {
            var current = Volatile.Read(ref session);
            if (current == null)
            {
                Message = "Start the emulator before saving diagnostics.";
                return;
            }

            var dialog = new SaveFileDialog
            {
                Filter = "Diagnostics (*.log)|*.log",
                FileName = $"bbc-boot-0.3.0-{DateTime.Now:yyyyMMdd-HHmmss}.log"
            };

            if (dialog.ShowDialog() == true)
            {
                Message = current.SaveDiagnostics(dialog.FileName) ? "Diagnostics save queued: " + dialog.FileName : "Emulation worker is stopped.";
            }
        }

        private async Task RunBootTestAsync()
        {
            byte[]? osRom = os;
            byte[]? basicRom = basic;
            if (osRom == null || basicRom == null)
            {
                Message = "Load the 16 KiB MOS and BASIC II ROMs before running the real-ROM boot test.";
                return;
            }

            if (bootTestCancellation != null)
            {
                Message = "The real-ROM boot test is already running.";
                return;
            }

            var cancellation = new CancellationTokenSource();
            bootTestCancellation = cancellation;
            Message = "Testing an independent BBC machine: waiting for the ROM prompt, then typing PRINT 2+2.";
            try
            {
                BootTestResult result = await Task.Run(() => BbcBootTest.Run(osRom, basicRom, cancellation.Token), cancellation.Token);
                if (disposed)
                {
                    return;
                }

                string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JollyBBCEmu", "Diagnostics");
                Directory.CreateDirectory(directory);
                string path = Path.Combine(directory, $"bbc-real-rom-test-{DateTime.Now:yyyyMMdd-HHmmss-fff}.log");
                File.WriteAllText(path, result.Report);
                Message = result.Summary + " Log: " + path;
                Logger.Info(Message);
            }
            catch (OperationCanceledException)
            {
                if (!disposed)
                {
                    Message = "Boot test cancelled.";
                }
            }
            catch (Exception ex)
            {
                if (!disposed)
                {
                    Message = "Boot test: " + ex.Message;
                }
            }
            finally
            {
                bootTestCancellation = null;
                cancellation.Dispose();
            }
        }

        private async Task RunDiskTestAsync()
        {
            byte[]? osRom = os;
            byte[]? basicRom = basic;
            byte[]? dfsRom = dfs;
            if (osRom == null || basicRom == null || dfsRom == null)
            {
                Message = "Load MOS, BASIC II and an Intel 8271 DFS ROM before the disk test.";
                return;
            }

            if (bootTestCancellation != null)
            {
                Message = "A real-ROM test is already running.";
                return;
            }

            var cancellation = new CancellationTokenSource();
            bootTestCancellation = cancellation;
            Message = "Testing DFS catalogue and SHIFT+BREAK on an independent diagnostic disk.";
            try
            {
                BootTestResult result = await Task.Run(() => DfsBootTest.Run(osRom, basicRom, dfsRom, cancellation.Token), cancellation.Token);
                if (disposed)
                {
                    return;
                }

                string directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "JollyBBCEmu", "Diagnostics");
                Directory.CreateDirectory(directory);
                string path = Path.Combine(directory, $"bbc-dfs-test-{DateTime.Now:yyyyMMdd-HHmmss-fff}.log");
                File.WriteAllText(path, result.Report);
                Message = result.Summary + " Log: " + path;
                Logger.Info(Message);
            }
            catch (OperationCanceledException)
            {
                if (!disposed)
                {
                    Message = "Disk test cancelled.";
                }
            }
            catch (Exception ex)
            {
                if (!disposed)
                {
                    Message = "Disk test: " + ex.Message;
                    Logger.Error(Message, ex);
                }
            }
            finally
            {
                bootTestCancellation = null;
                cancellation.Dispose();
            }
        }

        private void SelfTest()
        {
            try
            {
                Message = BbcSelfTest.Run();
                Logger.Info(Message);
            }
            catch (Exception ex)
            {
                Message = "Self-test failed: " + ex.Message;
                Logger.Error(Message, ex);
            }
        }

        public void Dispose()
        {
            disposed = true;
            bootTestCancellation?.Cancel();
            Interlocked.Exchange(ref session, null)?.Dispose();
        }
    }
}
