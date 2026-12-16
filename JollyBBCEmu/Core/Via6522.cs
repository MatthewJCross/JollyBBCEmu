namespace JollyBBCEmu.Core
{
    // Register-level NMOS 6522. A tick is one 1 MHz peripheral clock.
    public sealed class Via6522
    {
        private byte ora;
        private byte orb;
        private byte ddra;
        private byte ddrb;
        private byte acr;
        private byte pcr;
        private byte ifr;
        private byte ier;
        private byte sr;
        private ushort t1Latch = 0xFFFF;
        private int t1Counter = 0xFFFF;
        private int t2Counter = 0xFFFF;
        private byte t2Low = 0xFF;
        private bool t1Running;
        private bool t2Running;
        private bool t1Fired;
        private bool t2Fired;
        private bool ca1;
        private bool ca2;
        private bool cb1;
        private bool cb2;
        private bool pb7;
        private byte? t1HighRead;
        private byte? t2HighRead;
        private byte inputLatchA = 0xFF;
        private byte inputLatchB = 0xFF;

        public byte InterruptEnable => (byte)(ier | 0x80);
        public byte AuxiliaryControl => acr;
        public byte PeripheralControl => pcr;
        public byte DirectionA => ddra;
        public byte DirectionB => ddrb;
        public ushort Timer1Counter => (ushort)t1Counter;
        public ushort Timer1Latch => t1Latch;
        public ushort Timer2Counter => (ushort)t2Counter;
        public long Timer1Events { get; private set; }
        public long Ca1Events { get; private set; }
        public long Ca2Events { get; private set; }
        public long Cb1Events { get; private set; }

        public Func<byte, byte>? PortAInput { get; set; }
        public Func<byte, byte>? PortBInput { get; set; }
        public Action<byte>? PortBWritten { get; set; }
        public Action? PortAWritten { get; set; }
        public bool Irq => (ifr & ier & 0x7F) != 0;
        public byte InterruptFlags => (byte)(ifr | (Irq ? 0x80 : 0));
        public byte OutputA => (byte)(ora | ~ddra);
        public byte OutputB => (byte)(orb | ~ddrb);
        public bool Ca2 => ca2;

        public void Reset()
        {
            ora = 0;
            orb = 0;
            ddra = 0;
            ddrb = 0;
            acr = 0;
            pcr = 0;
            ifr = 0;
            ier = 0;
            sr = 0;
            t1Latch = 0xFFFF;
            t1Counter = 0xFFFF;
            t2Counter = 0xFFFF;
            t2Low = 0xFF;
            t1Running = false;
            t2Running = false;
            t1Fired = false;
            t2Fired = false;
            ca1 = false;
            ca2 = false;
            cb1 = false;
            cb2 = false;
            pb7 = false;
            t1HighRead = null;
            t2HighRead = null;
            inputLatchA = 0xFF;
            inputLatchB = 0xFF;
            Timer1Events = 0;
            Ca1Events = 0;
            Ca2Events = 0;
            Cb1Events = 0;
        }

        public byte Read(int register)
        {
            switch (register & 15)
            {
                case 0:
                    ClearPortBFlags();
                    byte inputB = (acr & 2) != 0 ? inputLatchB : PortBInput?.Invoke(OutputB) ?? (byte)0xFF;
                    byte valueB = (byte)((orb & ddrb) | (inputB & ~ddrb));
                    if ((acr & 0x80) != 0)
                    {
                        valueB = (byte)((valueB & 0x7F) | (pb7 ? 0x80 : 0));
                    }
                    return valueB;
                case 1:
                    ClearPortAFlags();
                    return ReadPortA();
                case 2:
                    return ddrb;
                case 3:
                    return ddra;
                case 4:
                    Clear(0x40);
                    t1HighRead = (byte)(t1Counter >> 8);
                    return (byte)t1Counter;
                case 5:
                    byte t1High = t1HighRead ?? (byte)(t1Counter >> 8);
                    t1HighRead = null;
                    return t1High;
                case 6:
                    return (byte)t1Latch;
                case 7:
                    return (byte)(t1Latch >> 8);
                case 8:
                    Clear(0x20);
                    t2HighRead = (byte)(t2Counter >> 8);
                    return (byte)t2Counter;
                case 9:
                    byte t2High = t2HighRead ?? (byte)(t2Counter >> 8);
                    t2HighRead = null;
                    return t2High;
                case 10:
                    Clear(0x04);
                    return sr;
                case 11:
                    return acr;
                case 12:
                    return pcr;
                case 13:
                    return InterruptFlags;
                case 14:
                    return (byte)(ier | 0x80);
                default:
                    return ReadPortA();
            }
        }

        private byte ReadPortA()
        {
            byte inputA = (acr & 1) != 0 ? inputLatchA : PortAInput?.Invoke(OutputA) ?? (byte)0xFF;
            return (byte)((ora & ddra) | (inputA & ~ddra));
        }

        public void Write(int register, byte value)
        {
            switch (register & 15)
            {
                case 0:
                    orb = value;
                    ClearPortBFlags();
                    PortBWritten?.Invoke(OutputB);
                    break;
                case 1:
                    ClearPortAFlags();
                    ora = value;
                    PortAWritten?.Invoke();
                    break;
                case 2:
                    ddrb = value;
                    PortBWritten?.Invoke(OutputB);
                    break;
                case 3:
                    ddra = value;
                    PortAWritten?.Invoke();
                    break;
                case 4:
                case 6:
                    t1Latch = (ushort)((t1Latch & 0xFF00) | value);
                    break;
                case 5:
                    t1Latch = (ushort)((t1Latch & 0xFF) | (value << 8));
                    t1Counter = t1Latch + 1;
                    t1Running = true;
                    t1Fired = false;
                    pb7 = false;
                    Clear(0x40);
                    break;
                case 7:
                    t1Latch = (ushort)((t1Latch & 0xFF) | (value << 8));
                    Clear(0x40);
                    break;
                case 8:
                    t2Low = value;
                    break;
                case 9:
                    t2Counter = (value << 8) | t2Low;
                    t2Counter++;
                    t2Running = true;
                    t2Fired = false;
                    Clear(0x20);
                    break;
                case 10:
                    sr = value;
                    Clear(0x04);
                    break;
                case 11:
                    acr = value;
                    break;
                case 12:
                    pcr = value;
                    break;
                case 13:
                    Clear(value);
                    break;
                case 14:
                    if ((value & 0x80) != 0)
                    {
                        ier |= (byte)(value & 0x7F);
                    }
                    else
                    {
                        ier &= (byte)~value;
                    }
                    break;
                case 15:
                    ora = value;
                    PortAWritten?.Invoke();
                    break;
            }
        }

        public void Tick()
        {
            if (t1Running && --t1Counter < 0)
            {
                if ((acr & 0x40) != 0)
                {
                    ifr |= 0x40;
                    Timer1Events++;
                    pb7 = !pb7;
                    t1Counter = t1Latch + 1;
                }
                else
                {
                    if (!t1Fired)
                    {
                        ifr |= 0x40;
                        Timer1Events++;
                        pb7 = true;
                        t1Fired = true;
                    }

                    t1Counter = 0xFFFF;
                }
            }

            if (t2Running && (acr & 0x20) == 0 && --t2Counter < 0)
            {
                if (!t2Fired)
                {
                    ifr |= 0x20;
                    t2Fired = true;
                }

                t2Counter = 0xFFFF;
            }
        }

        public void SetCa1(bool high)
        {
            if (SetEdge(ref ca1, high, (pcr & 1) != 0, 0x02))
            {
                Ca1Events++;
                if ((acr & 1) != 0)
                {
                    inputLatchA = PortAInput?.Invoke(OutputA) ?? (byte)0xFF;
                }
            }
        }

        public void SetCa2(bool high)
        {
            if ((pcr & 0x08) == 0)
            {
                if (SetEdge(ref ca2, high, (pcr & 0x04) != 0, 0x01))
                {
                    Ca2Events++;
                }
            }
        }

        public void SetCb1(bool high)
        {
            if (SetEdge(ref cb1, high, (pcr & 0x10) != 0, 0x10))
            {
                Cb1Events++;
                if ((acr & 2) != 0)
                {
                    inputLatchB = PortBInput?.Invoke(OutputB) ?? (byte)0xFF;
                }
            }
        }

        public void SetCb2(bool high)
        {
            if ((pcr & 0x80) == 0)
            {
                SetEdge(ref cb2, high, (pcr & 0x40) != 0, 0x08);
            }
        }

        private bool SetEdge(ref bool line, bool high, bool rising, byte flag)
        {
            if (line == high)
            {
                return false;
            }

            line = high;
            if (high != rising)
            {
                return false;
            }

            ifr |= flag;
            return true;
        }

        private void Clear(byte mask)
        {
            ifr &= (byte)~mask;
        }

        private void ClearPortAFlags()
        {
            Clear(0x02);
            if ((pcr & 0x02) == 0)
            {
                Clear(0x01);
            }
        }

        private void ClearPortBFlags()
        {
            Clear(0x10);
            if ((pcr & 0x20) == 0)
            {
                Clear(0x08);
            }
        }
    }
}
