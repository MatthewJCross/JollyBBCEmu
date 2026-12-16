namespace JollyBBCEmu.Core
{
    public sealed class BbcKeyboard
    {
        private readonly bool[] matrix = new bool[128];

        public void SetKey(int code, bool down)
        {
            if ((uint)code < (uint)matrix.Length && (code & 15) < 10)
            {
                matrix[code] = down;
            }
        }

        public bool IsDown(int code)
        {
            return (uint)code < (uint)matrix.Length && matrix[code];
        }

        public bool ColumnHasKey(int column)
        {
            if (column >= 10)
            {
                return false;
            }

            for (int row = 1; row < 8; row++)
            {
                if (matrix[row * 16 + column])
                {
                    return true;
                }
            }

            return false;
        }

        public void Clear()
        {
            Array.Clear(matrix);
        }
    }
}
