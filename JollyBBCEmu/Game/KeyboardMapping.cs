using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Input;
using JollyBBCEmu.Core;

namespace JollyBBCEmu.Game
{
    internal static class KeyboardMapping
    {
        // Windows translates the OEM key using the active keyboard layout.
        // Only punctuation/number keys take this path: letters, modifiers and
        // function keys always remain real BBC matrix keys.
        public static BbcKeyStroke Resolve(Key key, bool shifted, bool logical)
        {
            if ((int)key >= (int)Key.NumPad0 && (int)key <= (int)Key.NumPad9)
            {
                return Symbol((char)('0' + (int)key - (int)Key.NumPad0));
            }

            BbcKeyStroke keypad = key switch { Key.Multiply => Symbol('*'), Key.Add => Symbol('+'), Key.Subtract => Symbol('-'), Key.Divide => Symbol('/'), Key.Decimal => Symbol('.'), _ => new BbcKeyStroke(-1) };
            if (keypad.IsValid)
            {
                return keypad;
            }

            if (IsSymbolKey(key))
            {
                char? symbol = Translate(key, logical && shifted);
                if (symbol.HasValue)
                {
                    BbcKeyStroke translated = logical ? Symbol(symbol.Value) : PhysicalSymbol(symbol.Value);
                    if (translated.IsValid)
                    {
                        return translated;
                    }
                }

                // Unsupported characters must not quietly type a different
                // character in the logical layout.
                if (logical)
                {
                    return new BbcKeyStroke(-1);
                }
            }

            return new BbcKeyStroke(Code(key));
        }

        internal static bool IsUkOrUsLayout()
        {
            int language = (int)(GetKeyboardLayout(0).ToInt64() & 0xFFFF);
            return language is 0x0809 or 0x0409;
        }

        private static bool IsSymbolKey(Key key)
        {
            return ((int)key >= (int)Key.D0 && (int)key <= (int)Key.D9) || key is Key.OemMinus or Key.OemPlus or Key.OemOpenBrackets or Key.OemCloseBrackets or Key.OemTilde or Key.OemQuotes or Key.OemSemicolon or Key.OemComma or Key.OemPeriod or Key.OemQuestion or Key.OemBackslash or Key.OemPipe or Key.Oem8;
        }

        private static char? Translate(Key key, bool shifted)
        {
            int virtualKey = KeyInterop.VirtualKeyFromKey(key);
            if (virtualKey == 0)
            {
                return null;
            }

            IntPtr layout = GetKeyboardLayout(0);
            byte[] state = new byte[256];
            state[virtualKey] = 0x80;
            if (shifted)
            {
                state[0x10] = 0x80; // VK_SHIFT
                state[0xA0] = 0x80; // VK_LSHIFT
            }

            uint scan = MapVirtualKeyEx((uint)virtualKey, 0, layout);
            var buffer = new StringBuilder(8);
            // Bit 2 prevents a dead key from changing the Windows keyboard
            // translation state (Windows 10 version 1607 and newer).
            int count = ToUnicodeEx((uint)virtualKey, scan, state, buffer, buffer.Capacity, 4, layout);
            return count == 1 ? buffer[0] : null;
        }

        // Matrix position and actual shift level, independent of Windows.
        internal static BbcKeyStroke Symbol(char symbol)
        {
            return symbol switch { '0' => Unshifted(0x27), '1' => Unshifted(0x30), '2' => Unshifted(0x31), '3' => Unshifted(0x11), '4' => Unshifted(0x12), '5' => Unshifted(0x13), '6' => Unshifted(0x34), '7' => Unshifted(0x24), '8' => Unshifted(0x15), '9' => Unshifted(0x26), '!' => Shifted(0x30), '"' => Shifted(0x31), '#' => Shifted(0x11), '$' => Shifted(0x12), '%' => Shifted(0x13), '&' => Shifted(0x34), '\'' => Shifted(0x24), '(' => Shifted(0x15), ')' => Shifted(0x26), '-' => Unshifted(0x17), '=' => Shifted(0x17), '^' => Unshifted(0x18), '~' => Shifted(0x18), '@' => Unshifted(0x47), ':' => Unshifted(0x48), '*' => Shifted(0x48), ';' => Unshifted(0x57), '+' => Shifted(0x57), '[' => Unshifted(0x38), '{' => Shifted(0x38), ']' => Unshifted(0x58), '}' => Shifted(0x58), ',' => Unshifted(0x66), '<' => Shifted(0x66), '.' => Unshifted(0x67), '>' => Shifted(0x67), '/' => Unshifted(0x68), '?' => Shifted(0x68), '\\' => Unshifted(0x78), '|' => Shifted(0x78), '_' => Unshifted(0x28), '£' or '`' => Shifted(0x28), _ => new BbcKeyStroke(-1) };
        }

        private static BbcKeyStroke Unshifted(int code)
        {
            return new BbcKeyStroke(code, BbcShift.Released);
        }

        private static BbcKeyStroke Shifted(int code)
        {
            return new BbcKeyStroke(code, BbcShift.Pressed);
        }

        private static BbcKeyStroke PhysicalSymbol(char symbol)
        {
            // Standard UK ISO physical layout; SHIFT is never synthesized.
            return new BbcKeyStroke(symbol switch { '`' => 0x28, '[' => 0x47, ']' => 0x38, '#' => 0x58, '\'' => 0x48, '\\' => 0x78, '-' => 0x17, '=' => 0x18, ';' => 0x57, ',' => 0x66, '.' => 0x67, '/' => 0x68, _ => Symbol(symbol).Code });
        }

        [DllImport("user32.dll")]
        private static extern IntPtr GetKeyboardLayout(uint idThread);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern uint MapVirtualKeyEx(uint code, uint mapType, IntPtr keyboardLayout);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        private static extern int ToUnicodeEx(uint virtualKey, uint scanCode, byte[] keyState, StringBuilder buffer, int bufferLength, uint flags, IntPtr keyboardLayout);

        // Matrix code = row * 16 + column, not ASCII.
        internal static int Code(Key key)
        {
            return key switch { Key.LeftShift or Key.RightShift => 0x00, Key.LeftCtrl or Key.RightCtrl => 0x01, Key.Q => 0x10, Key.D3 => 0x11, Key.D4 => 0x12, Key.D5 => 0x13, Key.F4 => 0x14, Key.D8 => 0x15, Key.F7 => 0x16, Key.OemMinus => 0x17, Key.OemPlus => 0x18, Key.Left => 0x19, Key.F10 => 0x20, Key.W => 0x21, Key.E => 0x22, Key.T => 0x23, Key.D7 => 0x24, Key.I => 0x25, Key.D9 => 0x26, Key.D0 => 0x27, Key.PageUp or Key.Insert => 0x28, Key.Down => 0x29, Key.D1 => 0x30, Key.D2 => 0x31, Key.D => 0x32, Key.R => 0x33, Key.D6 => 0x34, Key.U => 0x35, Key.O => 0x36, Key.P => 0x37, Key.OemOpenBrackets => 0x38, Key.Up => 0x39, Key.CapsLock => 0x40, Key.A => 0x41, Key.X => 0x42, Key.F => 0x43, Key.Y => 0x44, Key.J => 0x45, Key.K => 0x46, Key.OemTilde => 0x47, Key.Oem8 => 0x28, Key.OemQuotes => 0x48, Key.Return => 0x49, Key.Home => 0x50, Key.S => 0x51, Key.C => 0x52, Key.G => 0x53, Key.H => 0x54, Key.N => 0x55, Key.L => 0x56, Key.OemSemicolon => 0x57, Key.OemCloseBrackets => 0x58, Key.Back or Key.Delete => 0x59, Key.Tab => 0x60, Key.Z => 0x61, Key.Space => 0x62, Key.V => 0x63, Key.B => 0x64, Key.M => 0x65, Key.OemComma => 0x66, Key.OemPeriod => 0x67, Key.OemQuestion => 0x68, Key.End or Key.F11 => 0x69, Key.Escape => 0x70, Key.F1 => 0x71, Key.F2 => 0x72, Key.F3 => 0x73, Key.F5 => 0x74, Key.F6 => 0x75, Key.F8 => 0x76, Key.F9 => 0x77, Key.OemBackslash or Key.OemPipe => 0x78, Key.Right => 0x79, _ => -1 };
        }
    }
}
