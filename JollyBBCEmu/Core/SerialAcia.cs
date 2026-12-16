namespace JollyBBCEmu.Core
{
    // Idle 6850 and serial ULA state. No tape or RS423 transport is attached.
    public sealed class SerialAcia
    {
        public byte Control { get; private set; }
        public byte SerialUla { get; set; }
        public byte LastTransmitted { get; private set; }

        public void Reset()
        {
            Control = 0;
            SerialUla = 0;
            LastTransmitted = 0;
        }

        public byte Read(int register)
        {
            // Transmitter empty; no received byte or carrier; IRQ clear.
            return (register & 1) == 0 ? (byte)0x06 : (byte)0;
        }

        public void Write(int register, byte value)
        {
            if ((register & 1) == 0)
            {
                Control = value;
                if ((value & 3) == 3)
                {
                    LastTransmitted = 0;
                }
            }
            else
            {
                LastTransmitted = value;
            }
        }
    }
}
