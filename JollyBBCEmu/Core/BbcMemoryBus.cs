using JollyBBCEmu.Audio;
using JollyBBCEmu.CPU;
using JollyBBCEmu.Disk;
using JollyBBCEmu.Video;

namespace JollyBBCEmu.Core
{
    public sealed class BbcMemoryBus : IBus
    {
        private readonly byte[] os;
        private readonly byte[]?[] sideways = new byte[16][];
        private int romBank;
        private int scanColumn;
        private int peripheralDivider;
        private byte ic32 = 0xFF;
        private readonly Action<bool> syncChanged;
        private readonly Action<bool> adcEoc;
        private bool timingInstruction;
        private long instructionStart;
        private int accessCycles;
        private int waitCycles;
        private int advancedCycles;

        public BbcMemoryBus(byte[] osRom, byte[]? basicRom, byte[]? dfsRom = null)
        {
            if (osRom.Length != 0x4000 || basicRom != null && basicRom.Length != 0x4000 || dfsRom != null && dfsRom.Length != 0x4000)
            {
                throw new ArgumentException("BBC ROM banks must be 16 KiB each (8 KiB DFS is mirrored by the loader).");
            }

            os = (byte[])osRom.Clone();
            if (basicRom != null)
            {
                sideways[15] = (byte[])basicRom.Clone();
            }

            if (dfsRom != null)
            {
                sideways[14] = (byte[])dfsRom.Clone();
            }

            Floppy = new Fdc8271(dfsRom != null);
            SystemVia.PortAInput = ReadSlowBus;
            SystemVia.PortBInput = _ => 0xFF;
            SystemVia.PortAWritten = UpdateKeyboard;
            SystemVia.PortBWritten = UpdateLatch;
            syncChanged = SystemVia.SetCa1;
            adcEoc = SystemVia.SetCb1;
        }

        public byte[] Ram { get; } = new byte[0x8000];
        public BbcKeyboard Keyboard { get; } = new();
        public Via6522 SystemVia { get; } = new();
        public Via6522 UserVia { get; } = new();
        public Crtc6845 Crtc { get; } = new();
        public VideoUla Ula { get; } = new();
        public Sn76489 Sound { get; } = new();
        public Adc7002 Adc { get; } = new();
        public SerialAcia Serial { get; } = new();
        public Fdc8271 Floppy { get; }
        public long ElapsedCycles { get; private set; }
        public long BusWaitCycles { get; private set; }
        public int SelectedRomMask { get; private set; }
        public long CrtcWrites { get; private set; }
        public long UlaWrites { get; private set; }
        public byte Latch => ic32;
        public int RomBank => romBank;
        public bool Irq => SystemVia.Irq || UserVia.Irq;

        public void Reset(bool powerOn)
        {
            timingInstruction = false;
            BusWaitCycles = 0;
            SelectedRomMask = 1;
            CrtcWrites = 0;
            UlaWrites = 0;
            if (powerOn)
            {
                Array.Clear(Ram);
                Crtc.Reset();
                Ula.Reset();
                ic32 = 0xFF;
                SystemVia.Reset();
                Sound.Reset();
                ElapsedCycles = 0;
                scanColumn = 0;
                peripheralDivider = 0;
            }
            else
            {
                // BREAK resets the CPU and other devices, but not the system VIA.
                // MOS distinguishes BREAK from power-on by reading system VIA IER.
                Crtc.ResetTiming();
                syncChanged(false);
            }

            romBank = 0;
            UserVia.Reset();
            Serial.Reset();
            Floppy.Reset();
            Adc.Reset(adcEoc);
            UpdateKeyboard();
        }

        public void BeginInstruction()
        {
            timingInstruction = true;
            instructionStart = ElapsedCycles;
            accessCycles = 0;
            waitCycles = 0;
            advancedCycles = 0;
        }

        public int EndInstruction(int cpuCycles)
        {
            timingInstruction = false;
            int elapsed = Math.Max(cpuCycles, accessCycles) + waitCycles;
            Tick(Math.Max(0, elapsed - advancedCycles));
            BusWaitCycles += waitCycles;
            return elapsed;
        }

        private void TrackAccess(ushort address)
        {
            if (!timingInstruction)
            {
                return;
            }

            accessCycles++;
            bool slow = IsSlowAddress(address);
            if (slow)
            {
                // Stretch to two/three 2 MHz clocks depending on phase of the 1 MHz bus.
                waitCycles += 1 + (int)((instructionStart + accessCycles - 1 + waitCycles) & 1);
            }

            if (address is >= 0xFC00 and < 0xFF00)
            {
                int elapsed = accessCycles + waitCycles;
                Tick(elapsed - advancedCycles);
                advancedCycles = elapsed;
            }
        }

        public static bool IsSlowAddress(ushort address)
        {
            return address is >= 0xFC00 and < 0xFE20 or >= 0xFE40 and < 0xFE80 or >= 0xFEC0 and < 0xFEE0;
        }

        // A diagnostic peek is deliberately side-effect-free; it never acknowledges an IRQ.
        public byte Peek(ushort address)
        {
            if (address < 0x8000)
            {
                return Ram[address];
            }

            if (address < 0xC000)
            {
                return sideways[romBank]?[address - 0x8000] ?? (byte)0xFF;
            }

            return address < 0xFC00 || address >= 0xFF00 ? os[address - 0xC000] : (byte)0xFE;
        }

        public byte Read(ushort address)
        {
            TrackAccess(address);
            if (address < 0x8000)
            {
                return Ram[address];
            }

            if (address < 0xC000)
            {
                byte[]? rom = sideways[romBank];
                return rom == null ? (byte)0xFF : rom[address - 0x8000];
            }

            if (address < 0xFC00 || address >= 0xFF00)
            {
                return os[address - 0xC000];
            }

            if (address < 0xFE00)
            {
                return 0xFF;
            }

            int reg = address & 0xFF;
            if (reg < 8)
            {
                return (reg & 1) != 0 ? Crtc.Read() : (byte)0;
            }

            if (reg < 0x10)
            {
                return Serial.Read(reg);
            }

            if (reg is >= 0x40 and < 0x60)
            {
                return SystemVia.Read(reg & 15);
            }

            if (reg is >= 0x60 and < 0x80)
            {
                return UserVia.Read(reg & 15);
            }

            if (reg is >= 0x80 and < 0xA0)
            {
                return Floppy.Read(reg);
            }

            if (reg is >= 0xC0 and < 0xE0)
            {
                return Adc.Read(reg);
            }

            // Unfitted SHEILA devices read the idle bus value, with D0 clear.
            // In particular FEE0 bit 0 must be clear when no Tube is fitted.
            return 0xFE;
        }

        public void Write(ushort address, byte value)
        {
            TrackAccess(address);
            if (address < 0x8000)
            {
                Ram[address] = value;
                return;
            }

            if (address < 0xFE00 || address >= 0xFF00)
            {
                return;
            }

            int reg = address & 0xFF;
            if (reg < 8)
            {
                if ((reg & 1) == 0)
                {
                    Crtc.Select(value);
                }
                else
                {
                    Crtc.Write(value);
                    CrtcWrites++;
                }
            }
            else if (reg < 0x10)
            {
                Serial.Write(reg, value);
            }
            else if (reg < 0x18)
            {
                Serial.SerialUla = value;
            }
            else if (reg is >= 0x20 and < 0x30)
            {
                if ((reg & 1) == 0)
                {
                    Ula.Control = value;
                    UlaWrites++;
                }
                else
                {
                    Ula.WritePalette(value);
                }
            }
            else if (reg is >= 0x30 and < 0x40)
            {
                romBank = value & 15;
                SelectedRomMask |= 1 << romBank;
            }
            else if (reg is >= 0x40 and < 0x60)
            {
                SystemVia.Write(reg & 15, value);
                UpdateKeyboard();
            }
            else if (reg is >= 0x60 and < 0x80)
            {
                UserVia.Write(reg & 15, value);
            }
            else if (reg is >= 0x80 and < 0xA0)
            {
                Floppy.Write(reg, value);
            }
            else if ((reg is >= 0xC0 and < 0xE0) && (reg & 3) == 0)
            {
                Adc.Start(value, adcEoc);
            }
        }

        public void Tick(int cpuCycles)
        {
            if (cpuCycles <= 0)
            {
                return;
            }

            ElapsedCycles += cpuCycles;
            Sound.Tick(cpuCycles);
            Crtc.Advance(cpuCycles, Ula.FastClock, syncChanged);
            Adc.Tick(cpuCycles, adcEoc);
            if (Floppy.Fitted)
            {
                Floppy.Tick(cpuCycles);
            }

            peripheralDivider += cpuCycles;
            while (peripheralDivider >= 2)
            {
                peripheralDivider -= 2;
                SystemVia.Tick();
                UserVia.Tick();
                scanColumn = (scanColumn + 1) & 15;
                UpdateKeyboard();
            }
        }

        public void SetKey(int code, bool down)
        {
            Keyboard.SetKey(code, down);
            UpdateKeyboard();
        }

        public void ClearKeys()
        {
            Keyboard.Clear();
            UpdateKeyboard();
        }

        private void UpdateLatch(byte pins)
        {
            byte previous = ic32;
            int bit = pins & 7;
            int mask = 1 << bit;
            ic32 = (byte)((pins & 8) != 0 ? ic32 | mask : ic32 & ~mask);
            if ((previous & 1) != 0 && (ic32 & 1) == 0)
            {
                Sound.Write(SystemVia.OutputA);
            }

            UpdateKeyboard();
        }

        private byte ReadSlowBus(byte pins)
        {
            int code = pins & 0x7F;
            bool pressed = (ic32 & 8) == 0 && Keyboard.IsDown(code);
            return (byte)((pins & 0x7F) | (pressed ? 0x80 : 0));
        }

        private void UpdateKeyboard()
        {
            int column = (ic32 & 8) != 0 ? scanColumn : SystemVia.OutputA & 15;
            SystemVia.SetCa2(Keyboard.ColumnHasKey(column));
        }

        public int ReadVideoAddress(int ma, int raster)
        {
            if ((ma & 0x2000) != 0)
            {
                return ((ma & 0x0800) != 0 ? 0x7C00 : 0x3C00) | (ma & 0x3FF);
            }

            int address = (ma & 0xFFF) * 8 + (raster & 7);
            if ((ma & 0x1000) != 0)
            {
                int screenSize = ((ic32 >> 4) & 3) switch { 0 => 0x4000, 1 => 0x2000, 2 => 0x5000, _ => 0x2800 };
                address += 0x8000 - screenSize;
            }

            return address & 0x7FFF;
        }
    }
}
