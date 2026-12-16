using System.Security.Cryptography;
using System.Text;
using JollyBBCEmu.CPU;
using JollyBBCEmu.Video;

namespace JollyBBCEmu.Core
{
    public sealed class BbcMachine
    {
        public const int CpuClock = 2_000_000;
        public const int CyclesPerFrame = CpuClock / 50;
        private int carryCycles;
        private readonly string osHash;
        private readonly string basicHash;
        private readonly string dfsHash;
        private string[] visibleText = [];
        private string bootStage = "Reset vector";
        private bool sawBasic;
        private bool sawPrompt;

        public BbcMachine(byte[] osRom, byte[]? basicRom, byte[]? dfsRom = null)
        {
            osHash = Convert.ToHexString(SHA256.HashData(osRom));
            basicHash = basicRom == null ? "Not installed" : Convert.ToHexString(SHA256.HashData(basicRom));
            dfsHash = dfsRom == null ? "Not installed" : Convert.ToHexString(SHA256.HashData(dfsRom));
            Bus = new BbcMemoryBus(osRom, basicRom, dfsRom);
            Cpu = new Cpu6502(Bus);
            Reset(true);
        }

        public BbcMemoryBus Bus { get; }
        public Cpu6502 Cpu { get; }
        public BbcDisplay Display { get; } = new();
        public BbcTrace Trace { get; } = new();
        public HostKeyboard Input { get; } = new();
        public long Frames { get; private set; }
        public long TotalCycles { get; private set; }
        public long IrqEntries { get; private set; }
        public long NmiEntries { get; private set; }
        public ushort ResetVector { get; private set; }
        public string BootStage => bootStage;
        public bool PromptSeen => sawPrompt;
        public IReadOnlyList<string> VisibleText => visibleText;

        public void Reset(bool powerOn, bool shiftBoot = false)
        {
            Input.CancelBootShift(this);
            Bus.Reset(powerOn);
            if (powerOn)
            {
                Input.Clear(this);
            }

            Cpu.Reset();
            Cpu.HybridEnabled = false;
            carryCycles = 0;
            Frames = 0;
            TotalCycles = 0;
            IrqEntries = 0;
            NmiEntries = 0;
            ResetVector = Cpu.PC;
            sawBasic = false;
            sawPrompt = false;
            visibleText = [];
            bootStage = powerOn ? "Power-on reset" : "BREAK reset";
            Trace.Reset();
            Input.OnBreak(this);
            if (shiftBoot)
            {
                Input.BeginBootShift(this);
            }

            Display.Render(Bus, 0);
        }

        public int Step()
        {
            // Feed the original C64 CPU's IRQ slot as a level. I/O clocks are managed by the BBC bus.
            Cpu._interrupts[(int)InterruptTypeEnum.IRQ] = Bus.Irq;
            if (Bus.Floppy.TakeNmi())
            {
                Cpu._interrupts[(int)InterruptTypeEnum.NMI] = true;
            }

            bool nmi = Cpu._interrupts[(int)InterruptTypeEnum.NMI];
            byte opcode = Bus.Peek(Cpu.PC);
            ushort pc = Cpu.PC;
            int previousBank = Bus.RomBank;
            uint count = Cpu.Instructions;
            bool irqLine = Bus.Irq;
            Trace.Record(TotalCycles, Cpu, opcode, (byte)Bus.RomBank, Bus.SystemVia.InterruptFlags, false);
            Bus.BeginInstruction();
            int coreCycles = Cpu.ExecuteInstruction();
            int elapsed = Bus.EndInstruction(coreCycles);
            Cpu.Cycles = unchecked(Cpu.Cycles + elapsed - coreCycles);
            TotalCycles += elapsed;
            if (nmi && Cpu.Instructions == count && coreCycles == 7)
            {
                NmiEntries++;
                Trace.MarkLastNmi();
            }
            else if (irqLine && Cpu.Instructions == count && coreCycles == 7)
            {
                IrqEntries++;
                Trace.MarkLastIrq();
            }

            if (pc is >= 0x8000 and < 0xC000 && previousBank == 15)
            {
                sawBasic = true;
            }

            return Cpu.IsHalted ? 0 : elapsed;
        }

        public bool RunFrame(bool render = true)
        {
            int cycles = carryCycles;
            Bus.Sound.BeginFrame();
            Input.Advance(this);
            while (cycles < CyclesPerFrame)
            {
                int elapsed = Step();
                if (elapsed <= 0)
                {
                    ObserveBoot();
                    if (render)
                    {
                        Display.Render(Bus, Bus.Crtc.Fields);
                    }

                    return false;
                }

                cycles += elapsed;
            }

            carryCycles = cycles - CyclesPerFrame;
            Frames++;
            ObserveBoot();
            if (render)
            {
                Display.Render(Bus, Bus.Crtc.Fields);
            }

            return true;
        }

        private void ObserveBoot()
        {
            visibleText = ReadMode7Text();
            if (sawBasic && visibleText.Any(line => line.Trim() == ">"))
            {
                sawPrompt = true;
            }

            bootStage = Cpu.IsHalted ? "CPU halted" : sawPrompt ? "BASIC prompt observed" : sawBasic ? "BASIC ROM executing" : Bus.CrtcWrites > 0 && Bus.UlaWrites > 0 ? "Video initialized" : Bus.SelectedRomMask != 1 ? "MOS scanning sideways ROMs" : "MOS initializing";
        }

        public string[] ReadMode7Text()
        {
            if (!Bus.Ula.Teletext || Bus.Crtc.Columns == 0 || Bus.Crtc.Rows == 0)
            {
                return [];
            }

            int rows = Math.Min(25, Bus.Crtc.Rows);
            int columns = Math.Min(40, Bus.Crtc.Columns);
            var lines = new string[rows];
            for (int row = 0; row < rows; row++)
            {
                var chars = new char[columns];
                for (int col = 0; col < columns; col++)
                {
                    int ma = (Bus.Crtc.Start + row * Bus.Crtc.Columns + col) & 0x3FFF;
                    int value = Bus.Ram[Bus.ReadVideoAddress(ma, 0)] & 0x7F;
                    chars[col] = value >= 32 && value < 127 ? (char)value : ' ';
                }

                lines[row] = new string(chars);
            }

            return lines;
        }

        public string CreateDiagnostics()
        {
            var builder = new StringBuilder();
            builder.AppendLine("JollyBBCEmu 0.3.1 diagnostics");
            builder.AppendLine(DateTime.UtcNow.ToString("O"));
            builder.AppendLine($"OS SHA256: {osHash}");
            builder.AppendLine($"BASIC SHA256: {basicHash}");
            builder.AppendLine($"DFS SHA256: {dfsHash}");
            builder.AppendLine($"Boot: {BootStage}; reset vector={ResetVector:X4}; BASIC execution={sawBasic}; prompt observed={sawPrompt}");
            builder.AppendLine($"PC={Cpu.PC:X4} A={Cpu.A:X2} X={Cpu.X:X2} Y={Cpu.Y:X2} SP={Cpu.SP:X2} P={Cpu.P:X2}");
            builder.AppendLine($"Cycles={TotalCycles} Frames={Frames} Instructions={Cpu.Instructions} Halted={Cpu.IsHalted} IRQ entries={IrqEntries} NMI entries={NmiEntries} I/O wait cycles={Bus.BusWaitCycles}");
            builder.AppendLine($"ROMSEL={Bus.RomBank:X2} visited banks={Bus.SelectedRomMask:X4} IC32={Bus.Latch:X2} ULA={Bus.Ula.Control:X2}");
            builder.AppendLine($"CRTC fields={Bus.Crtc.Fields} VSYNC pulses={Bus.Crtc.VSyncPulses} raster line={Bus.Crtc.RasterLine} writes={Bus.CrtcWrites} display={Bus.Crtc.Columns}x{Bus.Crtc.Rows}");
            builder.AppendLine($"CRTC start={Bus.Crtc.Start:X4} cursor={Bus.Crtc.Cursor:X4} cursor raster={Bus.Crtc.CursorStart}-{Bus.Crtc.CursorEnd} mode={Bus.Crtc.CursorMode} visible={Bus.Crtc.CursorVisible(Bus.Crtc.Fields)}");
            builder.Append("CRTC registers:");
            for (int reg = 0; reg < 18; reg++)
            {
                builder.Append($" R{reg}={Bus.Crtc.PeekRegister(reg):X2}");
            }

            builder.AppendLine();
            AppendVia(builder, "SYSTEM", Bus.SystemVia);
            AppendVia(builder, "USER", Bus.UserVia);
            builder.AppendLine($"ADC conversions={Bus.Adc.Conversions} busy={Bus.Adc.Busy}; ACIA control={Bus.Serial.Control:X2}; serial ULA={Bus.Serial.SerialUla:X2}");
            builder.AppendLine(Bus.Floppy.CreateDiagnostics());
            for (int drive = 0; drive < 2; drive++)
            {
                builder.AppendLine($"Physical drive {drive}: {Bus.Floppy.GetDisk(drive)?.Description ?? "Empty"}");
            }

            builder.AppendLine("Visible Mode 7 text (in CRTC scroll order):");
            foreach (string line in ReadMode7Text())
            {
                builder.AppendLine(line);
            }

            builder.AppendLine();
            builder.AppendLine("Mode 7 memory dump (&7C00–&7FFF; ASCII view):");
            for (int i = 0x7C00; i < 0x8000; i += 40)
            {
                builder.Append($"{i:X4}: ");
                for (int j = i; j < Math.Min(i + 40, 0x8000); j++)
                {
                    int value = Bus.Ram[j] & 0x7F;
                    builder.Append(value is >= 32 and < 127 ? (char)value : '.');
                }

                builder.AppendLine();
            }

            builder.AppendLine();
            Trace.AppendTo(builder);
            return builder.ToString();
        }

        private static void AppendVia(StringBuilder builder, string name, Via6522 via)
        {
            builder.AppendLine($"{name} VIA IFR={via.InterruptFlags:X2} IER={via.InterruptEnable:X2} PCR={via.PeripheralControl:X2} ACR={via.AuxiliaryControl:X2} DDRA={via.DirectionA:X2} DDRB={via.DirectionB:X2}");
            builder.AppendLine($"  T1={via.Timer1Counter:X4} T1 latch={via.Timer1Latch:X4} T2={via.Timer2Counter:X4} T1 events={via.Timer1Events} CA1={via.Ca1Events} CA2={via.Ca2Events} CB1={via.Cb1Events}");
        }
    }
}
