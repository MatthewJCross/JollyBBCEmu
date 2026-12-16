namespace JollyBBCEmu.Video
{
    // Character-clock field timing. Rendering still takes a snapshot once per 40,000 CPU clocks.
    public sealed class Crtc6845
    {
        private static readonly byte[] RegisterMasks =
        [
            0xFF, 0xFF, 0xFF, 0xFF, 0x7F, 0x1F, 0x7F, 0x7F,
            0xF3, 0x1F, 0x7F, 0x1F, 0x3F, 0xFF, 0x3F, 0xFF
        ];

        private readonly byte[] registers = new byte[18];
        private int selected;
        private int divider;
        private int character;
        private int scanline;
        private int vsyncCharacters;
        private bool timingReady;
        private bool vsync;

        public int Columns => registers[1];
        public int Rows => registers[6];
        public int VideoScanlines => InterlaceVideo ? FieldRowLines * 2 : registers[9] + 1;
        public int Scanlines => registers[9] + 1;
        public int HorizontalTotal => registers[0] + 1;
        public int FieldRowLines => InterlaceVideo ? registers[9] / 2 + 1 : registers[9] + 1;
        public int FieldLines => (registers[4] + 1) * FieldRowLines + registers[5] + (InterlaceSync && (Fields & 1) == 0 ? 1 : 0);
        public bool InterlaceSync => (registers[8] & 1) != 0;
        public bool InterlaceVideo => (registers[8] & 3) == 3;
        public int Start => ((registers[12] & 63) << 8) | registers[13];
        public int Cursor => ((registers[14] & 63) << 8) | registers[15];
        public int CursorStart => registers[10] & 31;
        public int CursorEnd => registers[11] & 31;
        public int CursorMode => (registers[10] >> 5) & 3;
        public int CursorSkew => (registers[8] >> 6) & 3;
        public long Fields { get; private set; }
        public long VSyncPulses { get; private set; }
        public bool VSync => vsync;
        public int RasterLine => scanline;
        public bool TimingReady => timingReady;

        public void Reset()
        {
            Array.Clear(registers);
            selected = 0;
            ResetTiming();
        }

        public void ResetTiming()
        {
            divider = 0;
            character = 0;
            scanline = 0;
            vsyncCharacters = 0;
            timingReady = false;
            vsync = false;
            Fields = 0;
            VSyncPulses = 0;
        }

        public void Select(byte value)
        {
            selected = value & 31;
        }

        public void Write(byte value)
        {
            if (selected < 16)
            {
                registers[selected] = (byte)(value & RegisterMasks[selected]);
            }
        }

        public byte Read()
        {
            return selected >= 12 && selected < registers.Length ? registers[selected] : (byte)0;
        }

        public byte PeekRegister(int register)
        {
            return (uint)register < registers.Length ? registers[register] : (byte)0;
        }

        public void Advance(int cpuCycles, bool fastClock, Action<bool> syncChanged)
        {
            // Do not generate a flood of fictitious fields while MOS has yet to program the CRTC.
            bool configured = HorizontalTotal >= 16 && registers[4] > 0 && registers[7] <= registers[4] && registers[9] > 0;
            if (!configured)
            {
                if (vsync)
                {
                    vsync = false;
                    syncChanged(false);
                }

                timingReady = false;
                return;
            }

            if (!timingReady)
            {
                character = 0;
                scanline = 0;
                divider = 0;
                vsyncCharacters = 0;
                timingReady = true;
            }

            int clocks = cpuCycles;
            if (!fastClock)
            {
                divider += cpuCycles;
                clocks = divider / 2;
                divider &= 1;
            }
            else
            {
                divider = 0;
            }

            for (int i = 0; i < clocks; i++)
            {
                if (vsyncCharacters > 0 && --vsyncCharacters == 0)
                {
                    vsync = false;
                    syncChanged(false);
                }

                int syncCharacter = InterlaceSync && (Fields & 1) == 0 ? HorizontalTotal / 2 : 0;
                if (!vsync && scanline == registers[7] * FieldRowLines && character == syncCharacter)
                {
                    int width = registers[3] >> 4;
                    vsyncCharacters = (width == 0 ? 16 : width) * HorizontalTotal;
                    vsync = true;
                    VSyncPulses++;
                    syncChanged(true);
                }

                character++;
                if (character >= HorizontalTotal)
                {
                    character = 0;
                    scanline++;
                    if (scanline >= FieldLines)
                    {
                        scanline = 0;
                        Fields++;
                    }
                }
            }
        }

        public bool CursorVisible(long field)
        {
            if (CursorSkew == 3)
            {
                return false;
            }

            // Modes 2/3 have complete on+off periods of 16/32 fields.
            return CursorMode switch { 0 => true, 1 => false, 2 => (field & 8) == 0, _ => (field & 16) == 0 };
        }

        public bool CursorOnRaster(int raster)
        {
            return CursorStart <= CursorEnd && raster >= CursorStart && raster <= CursorEnd;
        }
    }
}
