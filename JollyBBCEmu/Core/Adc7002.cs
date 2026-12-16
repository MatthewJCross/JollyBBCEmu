namespace JollyBBCEmu.Core
{
    // Neutral analogue inputs for MOS housekeeping; no host joystick mapping yet.
    public sealed class Adc7002
    {
        private readonly ushort[] inputs = [0x800, 0x800, 0x800, 0x800];
        private int clocksRemaining;
        private byte control;
        private ushort result;

        public bool Busy => clocksRemaining > 0;
        public long Conversions { get; private set; }

        public void Reset(Action<bool> eoc)
        {
            clocksRemaining = 0;
            control = 0;
            result = 0;
            Conversions = 0;
            eoc(true);
        }

        public void Start(byte value, Action<bool> eoc)
        {
            control = (byte)(value & 15);
            clocksRemaining = (control & 8) != 0 ? 20000 : 8000;
            eoc(true);
        }

        public void Tick(int cpuClocks, Action<bool> eoc)
        {
            if (!Busy)
            {
                return;
            }

            clocksRemaining = Math.Max(0, clocksRemaining - cpuClocks);
            if (clocksRemaining == 0)
            {
                result = inputs[control & 3];
                Conversions++;
                eoc(false);
            }
        }

        public byte Read(int register)
        {
            return (register & 3) switch { 0 => (byte)((Busy ? 0x80 : 0x40) | ((result >> 6) & 0x30) | control), 1 => (byte)(result >> 4), 2 => (byte)(result << 4), _ => 0xFE };
        }
    }
}
