namespace JollyBBCEmu.Disk
{
    // Register-level 8271 non-DMA controller for standard single-density DFS media.
    // Timing is approximate 2 MHz CPU clocks, with a distinct NMI for each byte.
    public sealed class Fdc8271
    {
        public const int FirstByteCycles = 2000;
        public const int ByteCycles = 128;
        private const byte BusyMask = 0x80;
        private const byte ResultMask = 0x10;
        private const byte InterruptMask = 0x08;
        private const byte DataMask = 0x04;
        private const byte NotReady = 0x10;
        private const byte WriteProtected = 0x12;
        private const byte SectorNotFound = 0x18;
        private const byte LateData = 0x0A;

        private enum Phase
        {
            Idle,
            Parameters,
            Delay,
            Data,
            Complete
        }

        private readonly DfsDiskImage?[] drives = new DfsDiskImage?[2];
        private readonly byte[] registers = new byte[64];
        private readonly byte[] parameters = new byte[5];
        private readonly bool[] notReadyLatch = new bool[2];
        private readonly Queue<string> history = new();
        private Phase phase;
        private byte status;
        private byte result;
        private byte command;
        private int parameterCount;
        private int expectedParameters;
        private int remaining;
        private long clock;
        private long motorOffAt;
        private int unloadRevolutions;
        private bool nmiPending;
        private bool writing;
        private byte pendingResult;
        private int position;
        private int drive;
        private int side;
        private int track;
        private int sector;
        private int sectors;
        private byte[] buffer = [];
        private DfsDiskImage? transferDisk;

        public Fdc8271(bool fitted)
        {
            Fitted = fitted;
            Reset();
        }

        public bool Fitted { get; }
        public byte Status => Fitted ? status : (byte)0xFE;
        public byte LastCommand => command;
        public byte LastResult => result;
        public byte DriveControl => registers[0x23];
        public bool Motor => (DriveControl & 8) != 0;
        public long Commands { get; private set; }
        public long BytesRead { get; private set; }
        public long BytesWritten { get; private set; }
        public long NmiEdges { get; private set; }
        public long Errors { get; private set; }
        public long UnsupportedCommands { get; private set; }

        public void Mount(int number, DfsDiskImage? image)
        {
            if ((uint)number >= drives.Length)
            {
                throw new ArgumentOutOfRangeException(nameof(number));
            }

            // A changed disk cancels an in-flight operation on that drive.
            if ((status & BusyMask) != 0 && drive == number && phase != Phase.Parameters)
            {
                Finish(NotReady, true);
            }

            drives[number] = image;
            notReadyLatch[number] = false;
        }

        public DfsDiskImage? GetDisk(int number)
        {
            return (uint)number < drives.Length ? drives[number] : null;
        }

        public void Reset()
        {
            history.Clear();
            Array.Clear(registers);
            Array.Clear(parameters);
            Array.Clear(notReadyLatch);
            registers[0x10] = 0xFF;
            registers[0x11] = 0xFF;
            registers[0x18] = 0xFF;
            registers[0x19] = 0xFF;
            registers[0x17] = 0xC0;
            phase = Phase.Idle;
            status = 0;
            result = 0;
            command = 0;
            parameterCount = 0;
            expectedParameters = 0;
            remaining = 0;
            clock = 0;
            motorOffAt = 0;
            unloadRevolutions = 12;
            nmiPending = false;
            position = 0;
            writing = false;
            drive = side = track = sector = sectors = 0;
            buffer = [];
            transferDisk = null;
            Commands = 0;
            BytesRead = 0;
            BytesWritten = 0;
            NmiEdges = 0;
            Errors = 0;
            UnsupportedCommands = 0;
        }

        public bool TakeNmi()
        {
            bool pending = nmiPending;
            nmiPending = false;
            return pending;
        }

        private void AssertInterrupt()
        {
            if ((status & InterruptMask) == 0)
            {
                NmiEdges++;
                nmiPending = true;
            }

            status |= InterruptMask;
        }

        public byte Read(int address)
        {
            if (!Fitted)
            {
                return 0xFE;
            }

            int reg = address & 7;
            if (reg == 0)
            {
                return status;
            }

            if (reg == 1)
            {
                byte value = result;
                status &= unchecked((byte)~ResultMask);
                if ((status & DataMask) == 0)
                {
                    status &= unchecked((byte)~InterruptMask);
                }

                return value;
            }

            if (reg >= 4 && phase == Phase.Data && !writing)
            {
                byte value = buffer[position++];
                BytesRead++;
                AcknowledgeData();
                return value;
            }

            return 0xFF;
        }

        public void Write(int address, byte value)
        {
            if (!Fitted)
            {
                return;
            }

            int reg = address & 7;
            if (reg == 0)
            {
                StartCommand(value);
            }
            else if (reg == 1 && phase == Phase.Parameters)
            {
                parameters[parameterCount++] = value;
                if (parameterCount == expectedParameters)
                {
                    Execute();
                }
            }
            else if (reg == 2 && (value & 1) != 0)
            {
                Reset();
            }
            else if (reg >= 4 && phase == Phase.Data && writing)
            {
                buffer[position++] = value;
                BytesWritten++;
                AcknowledgeData();
            }
        }

        private void StartCommand(byte value)
        {
            if ((status & BusyMask) != 0)
            {
                return;
            }

            command = value;
            Commands++;
            status = BusyMask;
            result = 0;
            parameterCount = 0;
            remaining = 0;
            position = 0;
            pendingResult = 0;
            writing = false;
            buffer = [];
            transferDisk = null;
            Array.Clear(parameters);
            byte select = (byte)(command & 0xC0);
            if (select != 0)
            {
                registers[0x23] = (byte)((registers[0x23] & 0x3F) | select);
            }

            expectedParameters = (command & 0x3F) switch { 0x00 or 0x04 or 0x23 => 5, 0x35 => 4, 0x0B or 0x0F or 0x13 or 0x17 or 0x1B or 0x1F => 3, 0x0A or 0x0E or 0x12 or 0x16 or 0x1E or 0x3A => 2, 0x29 or 0x3D => 1, _ => 0 };
            if (expectedParameters == 0)
            {
                Execute();
            }
            else
            {
                phase = Phase.Parameters;
            }
        }

        private int SelectedDrive => (registers[0x23] & 0x80) != 0 ? 1 : 0;

        private byte ReadDriveStatus(bool clearLatch)
        {
            int selected = SelectedDrive;
            byte value = 0;
            if (registers[selected == 0 ? 0x12 : 0x1A] == 0)
            {
                value |= 0x02;
            }

            if (drives[selected]?.WriteProtected == true)
            {
                value |= 0x08;
            }

            if (Motor && clock % 400000 < 8000)
            {
                value |= 0x10;
            }

            for (int d = 0; d < 2; d++)
            {
                int select = d == 0 ? 0x40 : 0x80;
                bool ready = drives[d] != null && Motor && (DriveControl & select) != 0;
                if (ready && !notReadyLatch[d])
                {
                    value |= d == 0 ? (byte)0x04 : (byte)0x40;
                }

                if (clearLatch)
                {
                    notReadyLatch[d] = false;
                }
            }

            return value;
        }

        private void Execute()
        {
            Remember($"CMD &{command:X2} params: {Convert.ToHexString(parameters.AsSpan(0, parameterCount))}");
            int op = command & 0x3F;
            switch (op)
            {
                case 0x2C:
                    Immediate(ReadDriveStatus(true));
                    return;
                case 0x3D:
                    int reg = parameters[0] & 0x3F;
                    Immediate(reg == 0x22 ? ReadDriveStatus(false) : registers[reg]);
                    return;
                case 0x3A:
                    int index = parameters[0] & 0x3F;
                    registers[index] = parameters[1];
                    if (index == 0x23 && !Motor)
                    {
                        motorOffAt = 0;
                    }

                    Immediate(null);
                    return;
                case 0x35:
                    Specify();
                    Immediate(null);
                    return;
            }

            drive = SelectedDrive;
            side = (DriveControl >> 5) & 1;
            track = parameters[0];
            sector = parameters[1];
            transferDisk = drives[drive];
            registers[0x23] |= 8;
            motorOffAt = 0;
            if (transferDisk == null || notReadyLatch[drive])
            {
                notReadyLatch[drive] = true;
                DelayResult(NotReady);
                return;
            }

            if (track >= transferDisk.Tracks || side >= transferDisk.Sides)
            {
                DelayResult(SectorNotFound);
                return;
            }

            registers[drive == 0 ? 0x12 : 0x1A] = (byte)track;
            if (op == 0x29)
            {
                DelayResult(0);
                return;
            }

            if (op == 0x1B)
            {
                int count = parameters[2] & 0x1F;
                if (count == 0 || count > DfsDiskImage.SectorsPerTrack)
                {
                    DelayResult(SectorNotFound);
                    return;
                }

                // Standard DFS IDs are track, head (zero), sector, size code 1.
                buffer = new byte[count * 4];
                for (int id = 0; id < count; id++)
                {
                    buffer[id * 4] = (byte)track;
                    buffer[id * 4 + 1] = 0;
                    buffer[id * 4 + 2] = (byte)id;
                    buffer[id * 4 + 3] = 1;
                }

                BeginTransfer(false);
                return;
            }

            if (op is not (0x0B or 0x13 or 0x17 or 0x1F))
            {
                // Raw images cannot preserve alternate sector sizes, deleted
                // marks, scan/format layouts or magnetic-track copy protection.
                UnsupportedCommands++;
                DelayResult(SectorNotFound);
                return;
            }

            sectors = parameters[2] & 0x1F;
            int sizeCode = parameters[2] >> 5;
            if (sizeCode != 1 || !transferDisk.CanTransfer(side, track, sector, sectors))
            {
                DelayResult(SectorNotFound);
                return;
            }

            if (op == 0x1F)
            {
                DelayResult(0);
                return;
            }

            buffer = new byte[sectors * DfsDiskImage.SectorBytes];
            if (op == 0x0B)
            {
                if (transferDisk.WriteProtected)
                {
                    DelayResult(WriteProtected);
                    return;
                }

                BeginTransfer(true);
            }
            else if (transferDisk.ReadSectors(side, track, sector, sectors, buffer))
            {
                BeginTransfer(false);
            }
            else
            {
                DelayResult(SectorNotFound);
            }
        }

        private void Specify()
        {
            int selector = parameters[0];
            if (selector == 0x0D)
            {
                unloadRevolutions = parameters[3] >> 4;
            }
            else if (selector == 0x10 || selector == 0x18)
            {
                registers[selector] = parameters[1];
                registers[selector + 1] = parameters[2];
                registers[selector + 2] = parameters[3];
            }
        }

        private void Immediate(byte? value)
        {
            phase = Phase.Idle;
            status = value.HasValue ? ResultMask : (byte)0;
            result = value ?? 0;
            Remember($"Immediate result &{result:X2}");
        }

        private void DelayResult(byte code)
        {
            pendingResult = code;
            phase = Phase.Complete;
            remaining = FirstByteCycles;
        }

        private void BeginTransfer(bool write)
        {
            writing = write;
            position = 0;
            phase = Phase.Delay;
            remaining = FirstByteCycles;
        }

        private void AcknowledgeData()
        {
            status = BusyMask;
            // Keep the next request on the same byte cadence rather than
            // advancing by an additional byte time after the CPU's response.
            remaining = Math.Max(1, remaining);
            if (position == buffer.Length)
            {
                pendingResult = 0;
                if (writing && (transferDisk == null || !transferDisk.WriteSectors(side, track, sector, sectors, buffer)))
                {
                    pendingResult = transferDisk?.WriteProtected == true ? WriteProtected : NotReady;
                }

                phase = Phase.Complete;
            }
            else
            {
                phase = Phase.Delay;
            }
        }

        private void Finish(byte code, bool interrupt)
        {
            result = code;
            Remember($"Result &{code:X2} after {position} bytes");
            if (code != 0)
            {
                Errors++;
            }

            bool wasInterrupting = (status & InterruptMask) != 0;
            phase = Phase.Idle;
            status = ResultMask;
            remaining = 0;
            buffer = [];
            transferDisk = null;
            if (interrupt)
            {
                if (wasInterrupting)
                {
                    status |= InterruptMask;
                }
                else
                {
                    AssertInterrupt();
                }
            }

            if (Motor && unloadRevolutions != 15)
            {
                motorOffAt = clock + Math.Max(1, unloadRevolutions) * 400000L;
            }
        }

        public void Tick(int cpuCycles)
        {
            if (!Fitted || cpuCycles <= 0)
            {
                return;
            }

            clock += cpuCycles;
            if (phase is Phase.Delay or Phase.Data or Phase.Complete)
            {
                remaining -= cpuCycles;
                while (remaining <= 0 && (phase is Phase.Delay or Phase.Data or Phase.Complete))
                {
                    int overshoot = -remaining;
                    switch (phase)
                    {
                        case Phase.Delay:
                            phase = Phase.Data;
                            status |= DataMask;
                            AssertInterrupt();
                            remaining = ByteCycles - overshoot;
                            break;
                        case Phase.Data:
                            // A data request expired; real hardware reports late
                            // transfer. The already asserted interrupt stays high.
                            Finish(LateData, true);
                            break;
                        case Phase.Complete:
                            Finish(pendingResult, true);
                            break;
                    }
                }
            }

            if (motorOffAt != 0 && clock >= motorOffAt && phase == Phase.Idle)
            {
                registers[0x23] &= 0x37;
                motorOffAt = 0;
            }
        }

        private void Remember(string entry)
        {
            if (history.Count >= 40)
            {
                history.Dequeue();
            }

            history.Enqueue($"{clock}: {entry}");
        }

        public string CreateDiagnostics()
        {
            return $"8271 fitted={Fitted} status={Status:X2} command={LastCommand:X2} result={LastResult:X2} phase={phase} drive={drive} side={side} track={track} sector={sector} pos={position} port={DriveControl:X2} mode={registers[0x17]:X2} motor={Motor}; commands={Commands}, read={BytesRead}, write={BytesWritten}, NMI edges={NmiEdges}, errors={Errors}, unsupported={UnsupportedCommands}\nRecent 8271 commands:\n{string.Join(Environment.NewLine, history)}";
        }
    }
}
