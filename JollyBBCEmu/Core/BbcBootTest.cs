using System.Text;
using JollyBBCEmu.Video;
using JollyBBCEmu.Game;

namespace JollyBBCEmu.Core
{
    public sealed record BootTestResult(bool Passed, string Summary, string Report);

    // Never writes a BASIC prompt or an answer to video RAM. Every character must come from the supplied ROMs.
    public static class BbcBootTest
    {
        public static BootTestResult Run(byte[] os, byte[] basic, CancellationToken token = default)
        {
            var machine = new BbcMachine(os, basic);
            var report = new StringBuilder();
            report.AppendLine("Real-ROM boot test — MOS and BASIC II, default Mode 7");
            bool booted = false;
            bool calculated = false;
            bool cursorBlinks = false;
            bool mappedSymbols = false;
            try
            {
                for (int frame = 0; frame < 250; frame++)
                {
                    token.ThrowIfCancellationRequested();
                    if (!machine.RunFrame(false))
                    {
                        break;
                    }

                    if (machine.PromptSeen)
                    {
                        booted = true;
                        break;
                    }
                }

                report.AppendLine(booted ? "PASS: Genuine Mode 7 BASIC prompt observed." : "FAIL: No BASIC prompt within five emulated seconds.");
                if (booted)
                {
                    for (int frame = 0; frame < 5; frame++)
                    {
                        Advance(machine, token);
                    }

                    // PRINT 2+2, composed using BBC matrix codes. No OSWRCH/OSRDCH hooks.
                    Tap(machine, 0x37, false, token); // P
                    Tap(machine, 0x33, false, token); // R
                    Tap(machine, 0x25, false, token); // I
                    Tap(machine, 0x55, false, token); // N
                    Tap(machine, 0x23, false, token); // T
                    Tap(machine, 0x62, false, token); // space
                    Tap(machine, 0x31, false, token); // 2
                    Tap(machine, 0x57, true, token);  // shift + semicolon = plus
                    Tap(machine, 0x31, false, token); // 2
                    Tap(machine, 0x49, false, token); // return

                    for (int frame = 0; frame < 100; frame++)
                    {
                        Advance(machine, token);
                        string[] text = machine.ReadMode7Text();
                        int answer = Array.FindIndex(text, line => line.Trim() == "4");
                        if (answer >= 0 && text.Skip(answer + 1).Any(line => line.Trim() == ">"))
                        {
                            calculated = true;
                            break;
                        }
                    }

                    report.AppendLine(calculated ? "PASS: Matrix keyboard command PRINT 2+2 returned 4 and a new prompt." : "FAIL: Expected answer and new prompt not observed.");
                    cursorBlinks = VerifyCursor(machine);
                    report.AppendLine(cursorBlinks ? "PASS: Cursor cell pixels change between the visible and hidden phases." : "FAIL: Cursor blink pixel check.");
                    if (calculated)
                    {
                        // PRINT "KEY OK";6*7, using the same symbol-to-matrix
                        // translator as the live PC keyboard.
                        foreach (int code in new[]
                        {
                            0x37,
                            0x33,
                            0x25,
                            0x55,
                            0x23,
                            0x62
                        })
                        {
                            TapMapped(machine, new BbcKeyStroke(code), token);
                        }

                        TapMapped(machine, KeyboardMapping.Symbol('"'), token);
                        foreach (int code in new[]
                        {
                            0x46,
                            0x22,
                            0x44,
                            0x62,
                            0x36,
                            0x46
                        })
                        {
                            TapMapped(machine, new BbcKeyStroke(code), token);
                        }

                        foreach (char symbol in new[]
                        {
                            '"',
                            ';',
                            '6',
                            '*',
                            '7'
                        })
                        {
                            TapMapped(machine, KeyboardMapping.Symbol(symbol), token);
                        }

                        TapMapped(machine, new BbcKeyStroke(0x49), token);
                        for (int frame = 0; frame < 100; frame++)
                        {
                            Advance(machine, token);
                            if (machine.ReadMode7Text().Any(line => line.Trim().StartsWith("KEY OK", StringComparison.Ordinal)
                                && line.Trim().EndsWith("42", StringComparison.Ordinal)))
                            {
                                mappedSymbols = true;
                                break;
                            }
                        }
                    }

                    report.AppendLine(mappedSymbols ? "PASS: PC symbol mapping types BASIC quotes and arithmetic correctly." : "FAIL: PC symbol mapping BASIC test.");
                }
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                report.AppendLine("FAIL: " + ex.Message);
            }

            report.AppendLine();
            report.Append(machine.CreateDiagnostics());
            bool success = booted && calculated && cursorBlinks && mappedSymbols;
            return new BootTestResult(success, success ? "PASS: ROM boot, matrix keyboard, PC symbols, BASIC calculation and cursor blink." : "Boot test did not pass all checks; see diagnostic log.", report.ToString());
        }

        private static void TapMapped(BbcMachine machine, BbcKeyStroke stroke, CancellationToken token)
        {
            const int testHostId = 1000;
            machine.Input.SetMappedKey(machine, testHostId, stroke, true);
            for (int i = 0; i < 4; i++)
            {
                Advance(machine, token);
            }

            machine.Input.SetMappedKey(machine, testHostId, stroke, false);
            for (int i = 0; i < 4; i++)
            {
                Advance(machine, token);
            }
        }

        internal static void Tap(BbcMachine machine, int code, bool shift, CancellationToken token)
        {
            // The emulated keyboard gets realistic press/release durations.
            if (shift)
            {
                machine.Bus.SetKey(0, true);
            }

            machine.Bus.SetKey(code, true);
            for (int i = 0; i < 4; i++)
            {
                Advance(machine, token);
            }

            machine.Bus.SetKey(code, false);
            if (shift)
            {
                machine.Bus.SetKey(0, false);
            }

            for (int i = 0; i < 4; i++)
            {
                Advance(machine, token);
            }
        }

        internal static void Advance(BbcMachine machine, CancellationToken token)
        {
            token.ThrowIfCancellationRequested();
            if (!machine.RunFrame(false))
            {
                throw new InvalidOperationException($"CPU halted at &{machine.Cpu.PC:X4}.");
            }
        }

        private static bool VerifyCursor(BbcMachine machine)
        {
            var crtc = machine.Bus.Crtc;
            if (!machine.Bus.Ula.Teletext || crtc.CursorMode < 2 || crtc.Columns <= 0 || crtc.Rows <= 0)
            {
                return false;
            }

            int offset = (crtc.Cursor - crtc.Start) & 0x3FFF;
            int row = offset / crtc.Columns;
            int column = offset % crtc.Columns;
            int columns = Math.Min(40, crtc.Columns);
            int rows = Math.Min(25, crtc.Rows);
            if (row >= rows || column >= columns)
            {
                return false;
            }

            int x = (BbcDisplay.Width - columns * TeletextFont.CellWidth) / 2 + column * TeletextFont.CellWidth;
            int y = (BbcDisplay.Height - rows * TeletextFont.CellHeight) / 2 + row * TeletextFont.CellHeight;
            var display = new BbcDisplay();
            display.Render(machine.Bus, 0);
            byte[] on = (byte[])display.Pixels.Clone();
            display.Render(machine.Bus, crtc.CursorMode == 2 ? 8 : 16);
            for (int line = 0; line < TeletextFont.CellHeight; line++)
            {
                int index = ((y + line) * BbcDisplay.Width + x) * 4;
                if (!on.AsSpan(index, TeletextFont.CellWidth * 4).SequenceEqual(display.Pixels.AsSpan(index, TeletextFont.CellWidth * 4)))
                {
                    return true;
                }
            }

            return false;
        }
    }
}
