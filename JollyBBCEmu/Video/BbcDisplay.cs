using JollyBBCEmu.Core;

namespace JollyBBCEmu.Video
{
    // Full-frame preview. The output is a top-down BGRA32 buffer.
    public sealed class BbcDisplay
    {
        public const int Width = 640;
        public const int Height = 512;
        public byte[] Pixels { get; } = new byte[Width * Height * 4];

        public void Render(BbcMemoryBus bus, long frame)
        {
            Array.Clear(Pixels);
            for (int i = 3; i < Pixels.Length; i += 4)
            {
                Pixels[i] = 255;
            }

            if (bus.Ula.Teletext)
            {
                RenderTeletext(bus, frame);
            }
            else
            {
                RenderBitmap(bus, frame);
            }
        }

        private void RenderTeletext(BbcMemoryBus bus, long frame)
        {
            Crtc6845 crtc = bus.Crtc;
            int columns = Math.Min(40, crtc.Columns);
            int rows = Math.Min(25, crtc.Rows);
            const int cellWidth = TeletextFont.CellWidth;
            const int cellHeight = TeletextFont.CellHeight;
            int top = (Height - rows * cellHeight) / 2;
            int left = (Width - columns * cellWidth) / 2;
            bool flashOn = frame % 50 < 38;
            bool lowerHalf = false;
            for (int r = 0; r < rows; r++)
            {
                int foreground = 7;
                int background = 0;
                bool graphics = false;
                bool flash = false;
                bool conceal = false;
                bool separated = false;
                bool hold = false;
                bool doubleHeight = false;
                bool doubleHeightSeen = false;
                int held = 32;

                // In double-height mode, the next row's memory is parsed separately
                // but displays the bottom half of the previous row.
                int dataRow = lowerHalf ? r - 1 : r;
                for (int c = 0; c < columns; c++)
                {
                    int ma = (crtc.Start + dataRow * crtc.Columns + c) & 0x3FFF;
                    int raw = bus.Ram[bus.ReadVideoAddress(ma, 0)] & 0x7F;
                    if (raw == 0x1C)
                    {
                        background = 0;
                    }
                    else if (raw == 0x1D)
                    {
                        background = foreground;
                    }
                    else if (raw == 0x18)
                    {
                        conceal = true;
                    }
                    else if (raw == 0x19)
                    {
                        separated = false;
                    }
                    else if (raw == 0x1A)
                    {
                        separated = true;
                    }
                    else if (raw == 0x1E)
                    {
                        hold = true;
                    }

                    int code = raw;
                    if (raw < 32)
                    {
                        code = graphics && hold ? held : 32;
                    }
                    else if (graphics && IsMosaic(raw))
                    {
                        held = raw;
                    }

                    bool visible = !conceal && (!flash || flashOn) && (!lowerHalf || doubleHeight);
                    int cursorMa = (crtc.Start + r * crtc.Columns + c) & 0x3FFF;
                    bool cursor = (bus.Ula.Control & 0xE0) != 0 && cursorMa == crtc.Cursor && crtc.CursorVisible(frame);
                    for (int y = 0; y < cellHeight; y++)
                    {
                        int glyphY = doubleHeight ? (lowerHalf ? cellHeight / 2 : 0) + y / 2 : y;
                        ushort glyph = TeletextFont.Row(code, glyphY);
                        for (int x = 0; x < cellWidth; x++)
                        {
                            bool mark = graphics && IsMosaic(code) ? MosaicPixel(code, x, glyphY / 2, separated) : (glyph & (0x8000 >> x)) != 0;
                            int color = visible && mark ? foreground : background;
                            // Typical mode 7 cursor uses the last two scanlines.
                            if (cursor && crtc.CursorOnRaster(y))
                            {
                                color ^= 7;
                            }

                            SetPixel(left + c * cellWidth + x, top + r * cellHeight + y, color);
                        }
                    }

                    if (raw is >= 1 and <= 7)
                    {
                        foreground = raw;
                        graphics = false;
                        conceal = false;
                        held = 32;
                    }
                    else if (raw is >= 0x11 and <= 0x17)
                    {
                        foreground = raw & 7;
                        graphics = true;
                        conceal = false;
                    }
                    else if (raw == 8)
                    {
                        flash = true;
                    }
                    else if (raw == 9)
                    {
                        flash = false;
                    }
                    else if (raw == 0x0C)
                    {
                        doubleHeight = false;
                    }
                    else if (raw == 0x0D)
                    {
                        doubleHeight = true;
                        doubleHeightSeen = true;
                    }
                    else if (raw == 0x1F)
                    {
                        hold = false;
                    }
                }

                lowerHalf = !lowerHalf && doubleHeightSeen;
            }
        }

        private static bool IsMosaic(int code)
        {
            return (code & 0x20) != 0;
        }

        private static bool MosaicPixel(int code, int x, int y, bool separated)
        {
            int column = x / 8;
            int row = y < 3 ? 0 : y < 7 ? 1 : 2;
            int bit = row == 2 ? 4 + column : row * 2 + column;
            int mask = bit == 5 ? 0x40 : 1 << bit;
            bool inset = !separated || (x % 8 != 0 && x % 8 != 7 && y != 0 && y != 3 && y != 7);
            return inset && (code & mask) != 0;
        }

        private void RenderBitmap(BbcMemoryBus bus, long frame)
        {
            Crtc6845 crtc = bus.Crtc;
            VideoUla ula = bus.Ula;
            int byteWidth = ula.FastClock ? 8 : 16;
            int columns = Math.Min(Width / byteWidth, crtc.Columns);
            int rasters = Math.Min(16, crtc.Scanlines);
            int rows = Math.Min(Height / (rasters * 2), crtc.Rows);
            int left = (Width - columns * byteWidth) / 2;
            int top = (Height - rows * rasters * 2) / 2;
            int dots = Math.Min(byteWidth, ula.DotsPerByte * (ula.FastClock ? 1 : 2));
            int scale = Math.Max(1, byteWidth / dots);
            for (int row = 0; row < rows; row++)
            {
                for (int raster = 0; raster < rasters; raster++)
                {
                    int y = top + (row * rasters + raster) * 2;
                    for (int column = 0; column < columns; column++)
                    {
                        int ma = (crtc.Start + row * crtc.Columns + column) & 0x3FFF;
                        int shift = raster < 8 ? bus.Ram[bus.ReadVideoAddress(ma, raster)] : 0;
                        bool cursor = (ula.Control & 0xE0) != 0 && ma == crtc.Cursor && crtc.CursorVisible(frame) && crtc.CursorOnRaster(raster);
                        for (int dot = 0; dot < dots; dot++)
                        {
                            int color = raster < 8 ? ula.PixelColor(shift) : 0;
                            if (cursor)
                            {
                                color ^= 7;
                            }

                            int x = left + column * byteWidth + dot * scale;
                            for (int s = 0; s < scale; s++)
                            {
                                SetPixel(x + s, y, color);
                                SetPixel(x + s, y + 1, color);
                            }

                            shift = ((shift << 1) | 1) & 255;
                        }
                    }
                }
            }
        }

        private void SetPixel(int x, int y, int color)
        {
            if ((uint)x >= Width || (uint)y >= Height)
            {
                return;
            }

            int index = (y * Width + x) * 4;
            Pixels[index] = (color & 4) != 0 ? (byte)255 : (byte)0;
            Pixels[index + 1] = (color & 2) != 0 ? (byte)255 : (byte)0;
            Pixels[index + 2] = (color & 1) != 0 ? (byte)255 : (byte)0;
            Pixels[index + 3] = 255;
        }
    }
}
