namespace JollyBBCEmu.Video
{
    public sealed class VideoUla
    {
        private readonly byte[] palette = new byte[16];

        public byte Control { get; set; }
        public bool Teletext => (Control & 2) != 0;
        public bool FastClock => (Control & 0x10) != 0;
        public int DotsPerByte => 1 << ((Control >> 2) & 3);

        public void Reset()
        {
            Control = 0;
            Array.Fill(palette, (byte)7);
        }

        public void WritePalette(byte value)
        {
            palette[value >> 4] = (byte)(value & 15);
        }

        public int PaletteColor(int index)
        {
            int raw = palette[index & 15];
            bool inverse = (raw & 8) != 0 && (Control & 1) != 0;
            return (raw & 7) ^ (inverse ? 0 : 7);
        }

        public int PixelColor(int shift)
        {
            int index = ((shift >> 4) & 8) | ((shift >> 3) & 4) | ((shift >> 2) & 2) | ((shift >> 1) & 1);
            return PaletteColor(index);
        }
    }
}
