using System.Text;
using JollyBBCEmu.Disk;

namespace JollyBBCEmu.Core
{
    public static class DfsBootTest
    {
        public static BootTestResult Run(byte[] os, byte[] basic, byte[] dfs, CancellationToken token = default)
        {
            var machine = new BbcMachine(os, basic, dfs);
            machine.Bus.Floppy.Mount(0, DfsDiskImage.CreateBootTest());
            machine.Reset(true);
            var report = new StringBuilder();
            report.AppendLine("Real-ROM DFS test — independent machine, generated read-only disk");
            bool catalogue = false;
            bool boot = false;
            try
            {
                for (int frame = 0; frame < 500 && !machine.PromptSeen; frame++)
                {
                    BbcBootTest.Advance(machine, token);
                }

                if (!machine.PromptSeen)
                {
                    throw new InvalidOperationException("No BASIC prompt during initial MOS/DFS startup.");
                }

                for (int frame = 0; frame < 5; frame++)
                {
                    BbcBootTest.Advance(machine, token);
                }

                // *DISC, then *CAT using the physical BBC keyboard.
                Command(machine, [0x32, 0x25, 0x51, 0x52], token);
                Command(machine, [0x52, 0x41, 0x23], token);
                for (int frame = 0; frame < 500; frame++)
                {
                    BbcBootTest.Advance(machine, token);
                    string visible = string.Join("\n", machine.VisibleText);
                    if (visible.Contains("JOLLYBBCTEST", StringComparison.OrdinalIgnoreCase) && visible.Contains("!BOOT", StringComparison.OrdinalIgnoreCase) && machine.Bus.Floppy.BytesRead >= 512 && machine.NmiEntries > 0)
                    {
                        catalogue = true;
                        break;
                    }
                }

                report.AppendLine(catalogue ? "PASS: Actual DFS catalogue and disk NMI transfers." : "FAIL: Expected DFS catalogue not observed.");
                report.AppendLine(machine.CreateDiagnostics());
                machine.Reset(false, true);
                for (int frame = 0; frame < 500; frame++)
                {
                    BbcBootTest.Advance(machine, token);
                    if (machine.VisibleText.Any(line => line.Trim() == "DISK BOOT OK"))
                    {
                        boot = machine.Bus.Floppy.BytesRead > 512 && machine.NmiEntries > 0;
                        break;
                    }
                }

                report.AppendLine(boot ? "PASS: SHIFT+BREAK executed !BOOT via real DFS." : "FAIL: Diagnostic !BOOT message not observed after SHIFT+BREAK.");
            }
            catch (OperationCanceledException)
            {
                throw;
            }
            catch (Exception ex)
            {
                report.AppendLine("FAIL: " + ex.Message);
            }

            report.AppendLine(machine.CreateDiagnostics());
            bool passed = catalogue && boot;
            return new BootTestResult(passed, passed ? "PASS: DFS catalogue and SHIFT+BREAK disk boot." : "DFS test did not pass all checks; see diagnostic log.", report.ToString());
        }

        private static void Command(BbcMachine machine, int[] codes, CancellationToken token)
        {
            BbcBootTest.Tap(machine, 0x48, true, token);
            foreach (int code in codes)
            {
                BbcBootTest.Tap(machine, code, false, token);
            }

            BbcBootTest.Tap(machine, 0x49, false, token);
        }
    }
}
