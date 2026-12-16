namespace JollyBBCEmu.Video
{
    public static class DisplayTestPattern
    {
        public static byte[] Create()
        {
            var pixels = new byte[BbcDisplay.Width * BbcDisplay.Height * 4];

            // The border lets the user check the actual framebuffer size.
            // Text is drawn using the same glyph masks as the live Mode 7 display.
            for (int y = 0; y < BbcDisplay.Height; y++)
            {
                for (int x = 0; x < BbcDisplay.Width; x++)
                {
                    int color = y < 300 ? 0 : y < 400 ? x * 8 / BbcDisplay.Width : ((x / 32 + y / 32) & 1) == 0 ? 7 : 0;
                    if (x < 4 || y < 4 || x >= BbcDisplay.Width - 4 || y >= BbcDisplay.Height - 4)
                    {
                        color = 7;
                    }

                    SetPixel(pixels, x, y, color);
                }
            }

            DrawText(pixels, 1, 1, "MODE 7 TEXT TEST", 7);
            DrawText(pixels, 1, 3, "ABCDEFGHIJKLMNOPQRSTUVWXYZ", 7);
            DrawText(pixels, 1, 4, "abcdefghijklmnopqrstuvwxyz", 7);
            DrawText(pixels, 1, 5, "0123456789", 7);
            DrawText(pixels, 1, 7, "HELLO - BBC BASIC", 7);
            DrawText(pixels, 1, 9, ">PRINT 2+2", 7);
            DrawText(pixels, 1, 10, "         4", 7);
            DrawText(pixels, 1, 11, ">", 7);
            DrawText(pixels, 1, 13, "RED", 1);
            DrawText(pixels, 5, 13, "GREEN", 2);
            DrawText(pixels, 11, 13, "YELLOW", 3);
            DrawText(pixels, 18, 13, "CYAN", 6);
            DrawText(pixels, 23, 13, "WHITE", 7);
            return pixels;
        }

        private static void DrawText(byte[] pixels, int column, int row, string text, int color)
        {
            int cellWidth = TeletextFont.CellWidth;
            int cellHeight = TeletextFont.CellHeight;
            for (int character = 0; character < text.Length; character++)
            {
                int left = (column + character) * cellWidth;
                int top = row * cellHeight;
                for (int y = 0; y < cellHeight; y++)
                {
                    ushort bits = TeletextFont.Row(text[character], y);
                    for (int x = 0; x < cellWidth; x++)
                    {
                        if ((bits & (0x8000 >> x)) != 0)
                        {
                            SetPixel(pixels, left + x, top + y, color);
                        }
                    }
                }
            }
        }

        private static void SetPixel(byte[] pixels, int x, int y, int color)
        {
            int index = (y * BbcDisplay.Width + x) * 4;
            pixels[index] = (color & 4) != 0 ? (byte)255 : (byte)0;
            pixels[index + 1] = (color & 2) != 0 ? (byte)255 : (byte)0;
            pixels[index + 2] = (color & 1) != 0 ? (byte)255 : (byte)0;
            pixels[index + 3] = 255;
        }
    }
}
