namespace JollyBBCEmu.CPU
{
    internal static class NmosArithmetic
    {
        public static (byte A, byte P) Execute(byte a, byte value, byte p, bool subtract)
        {
            int carry = p & 1;
            int binary = subtract ? a - value - (1 - carry) : a + value + carry;
            int result = binary;
            int flagsResult = binary;
            bool carryOut = subtract ? binary >= 0 : binary > 255;
            if ((p & 8) != 0)
            {
                if (subtract)
                {
                    int low = (a & 15) - (value & 15) - (1 - carry);
                    int high = (a >> 4) - (value >> 4);
                    if (low < 0)
                    {
                        low -= 6;
                        high--;
                    }

                    if (high < 0)
                        high -= 6;

                    result = (high << 4) | (low & 15);
                }
                else
                {
                    int low = (a & 15) + (value & 15) + carry;
                    if (low >= 10)
                        low = ((low + 6) & 15) + 16;

                    flagsResult = (a & 240) + (value & 240) + low;
                    result = flagsResult;
                    if (result >= 160)
                        result += 96;

                    carryOut = result > 255;
                }
            }

            bool overflow = ((subtract ? (a ^ value) & (a ^ flagsResult) : ~(a ^ value) & (a ^ flagsResult)) & 128) != 0;
            p = (byte)((p & 0x3C) | (carryOut ? 1 : 0) | ((binary & 255) == 0 ? 2 : 0) | (overflow ? 64 : 0) | (flagsResult & 128));
            return (unchecked((byte)result), p);
        }
    }
}