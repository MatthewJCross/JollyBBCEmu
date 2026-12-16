using System.Windows.Input;
using JollyBBCEmu.Core;

namespace JollyBBCEmu.Game
{
    internal static class KeyboardMappingSelfTest
    {
        public static void Run(Action<bool, string> check)
        {
            check(KeyboardMapping.Symbol('*') == new BbcKeyStroke(0x48, BbcShift.Pressed), "PC asterisk maps to BBC SHIFT+colon");
            check(KeyboardMapping.Symbol('=') == new BbcKeyStroke(0x17, BbcShift.Pressed), "PC equals maps to BBC SHIFT+minus");
            check(KeyboardMapping.Symbol('+') == new BbcKeyStroke(0x57, BbcShift.Pressed), "PC plus maps to BBC SHIFT+semicolon");
            check(KeyboardMapping.Symbol('@') == new BbcKeyStroke(0x47, BbcShift.Released), "PC at sign releases BBC SHIFT");
            check(KeyboardMapping.Symbol(':') == new BbcKeyStroke(0x48, BbcShift.Released), "PC colon releases BBC SHIFT");
            check(KeyboardMapping.Symbol('"') == new BbcKeyStroke(0x31, BbcShift.Pressed), "PC quote maps to BBC SHIFT+2");
            check(KeyboardMapping.Symbol('#') == new BbcKeyStroke(0x11, BbcShift.Pressed), "PC hash maps to BBC SHIFT+3");
            check(KeyboardMapping.Symbol('£') == new BbcKeyStroke(0x28, BbcShift.Pressed), "PC pound maps to BBC SHIFT+underscore");
            check(KeyboardMapping.Symbol('(') == new BbcKeyStroke(0x15, BbcShift.Pressed) && KeyboardMapping.Symbol(')') == new BbcKeyStroke(0x26, BbcShift.Pressed), "PC parentheses mapped correctly");
            check(KeyboardMapping.Symbol('&') == new BbcKeyStroke(0x34, BbcShift.Pressed) && KeyboardMapping.Symbol('\'') == new BbcKeyStroke(0x24, BbcShift.Pressed), "PC ampersand and apostrophe mapped correctly");
            check(KeyboardMapping.Symbol('^') == new BbcKeyStroke(0x18, BbcShift.Released) && KeyboardMapping.Symbol('_') == new BbcKeyStroke(0x28, BbcShift.Released), "PC caret and underscore mapped correctly");
            check(KeyboardMapping.Code(Key.CapsLock) == 0x40 && KeyboardMapping.Code(Key.Home) == 0x50 && KeyboardMapping.Code(Key.End) == 0x69, "CAPS LOCK, SHIFT LOCK and COPY");
            check(KeyboardMapping.Code(Key.F10) == 0x20 && KeyboardMapping.Code(Key.F1) == 0x71 && KeyboardMapping.Code(Key.F9) == 0x77, "BBC function keys");
            check(KeyboardMapping.Code(Key.Left) == 0x19 && KeyboardMapping.Code(Key.Right) == 0x79 && KeyboardMapping.Code(Key.Up) == 0x39 && KeyboardMapping.Code(Key.Down) == 0x29, "BBC cursor keys");
            if (KeyboardMapping.IsUkOrUsLayout())
            {
                check(KeyboardMapping.Resolve(Key.D8, true, true) == KeyboardMapping.Symbol('*'), "Windows Shift+8 resolves to BBC asterisk");
                check(KeyboardMapping.Resolve(Key.OemPlus, false, true) == KeyboardMapping.Symbol('='), "Windows equals resolves to BBC SHIFT+minus");
                check(KeyboardMapping.Resolve(Key.OemPlus, true, true) == KeyboardMapping.Symbol('+'), "Windows Shift+equals resolves to BBC plus");
                check(KeyboardMapping.Resolve(Key.OemSemicolon, true, true) == KeyboardMapping.Symbol(':'), "Windows Shift+semicolon resolves to BBC colon");
                check(KeyboardMapping.Resolve(Key.D8, true, false) == new BbcKeyStroke(0x15), "Physical layout leaves SHIFT+8 to the BBC");
            }

            byte[] os = new byte[0x4000];
            os[0] = 0x4C;
            os[1] = 0x00;
            os[2] = 0xC0;
            os[0x3FFC] = 0x00;
            os[0x3FFD] = 0xC0;
            var machine = new BbcMachine(os, null);
            HostKeyboard input = machine.Input;
            BbcKeyboard keyboard = machine.Bus.Keyboard;
            input.SetMappedKey(machine, 128, new BbcKeyStroke(0), true);
            input.SetMappedKey(machine, 129, new BbcKeyStroke(0), true);
            input.SetMappedKey(machine, 130, KeyboardMapping.Symbol(':'), true);
            check(!keyboard.IsDown(0) && keyboard.IsDown(0x48), "Logical colon suppresses physical SHIFT");
            input.SetMappedKey(machine, 130, KeyboardMapping.Symbol(':'), false);
            check(!keyboard.IsDown(0) && keyboard.IsDown(0x48), "Logical symbol tap retains its original SHIFT level");
            Advance(machine);
            check(keyboard.IsDown(0) && !keyboard.IsDown(0x48), "Physical SHIFT restores after symbol release");
            input.SetMappedKey(machine, 128, new BbcKeyStroke(0), false);
            Advance(machine);
            check(keyboard.IsDown(0), "Second physical SHIFT key remains active");
            input.SetMappedKey(machine, 129, new BbcKeyStroke(0), false);
            Advance(machine);
            check(!keyboard.IsDown(0), "Both physical SHIFT keys released");
            input.SetMappedKey(machine, 131, KeyboardMapping.Symbol('='), true);
            check(keyboard.IsDown(0) && keyboard.IsDown(0x17), "Logical equals synthesizes BBC SHIFT");
            input.SetMappedKey(machine, 131, KeyboardMapping.Symbol('='), false);
            Advance(machine);
            check(!keyboard.IsDown(0) && !keyboard.IsDown(0x17), "Synthetic SHIFT clears after equals");
            input.SetMappedKey(machine, 132, new BbcKeyStroke(0x41), true);
            input.SetMappedKey(machine, 133, new BbcKeyStroke(0x41), true);
            input.SetMappedKey(machine, 132, new BbcKeyStroke(0x41), false);
            Advance(machine);
            check(keyboard.IsDown(0x41), "Two host keys may share one BBC matrix key");
            input.SetMappedKey(machine, 134, new BbcKeyStroke(1), true);
            input.SetMappedKey(machine, 135, new BbcKeyStroke(0x52), true);
            check(keyboard.IsDown(1) && keyboard.IsDown(0x52), "CTRL game and BASIC combinations remain matrix input");
            machine.Reset(false, true);
            input.Clear(machine);
            check(keyboard.IsDown(0) && !keyboard.IsDown(1) && !keyboard.IsDown(0x41), "Focus loss clears matrix but preserves synthetic boot SHIFT");
            input.CancelBootShift(machine);
            check(!keyboard.IsDown(0), "Synthetic boot SHIFT releases cleanly");
        }

        private static void Advance(BbcMachine machine)
        {
            for (int frame = 0; frame < 4; frame++)
            {
                machine.RunFrame(false);
            }
        }
    }
}
