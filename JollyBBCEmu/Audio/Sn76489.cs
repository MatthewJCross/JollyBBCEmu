namespace JollyBBCEmu.Audio
{
    // Register-compatible PSG with a simple 44.1 kHz mono square/noise generator.
    public sealed class Sn76489
    {
        private const int SampleRate = 44100;
        private const double ChipClock = 4_000_000.0;
        private readonly int[] periods = [1, 1, 1];
        private readonly int[] volume = [15, 15, 15, 15];
        private readonly double[] phases = new double[4];
        private int selected;
        private int noise;
        private int shift = 0x4000;
        private int sampleClock;
        private readonly byte[] buffer = new byte[4096];
        private int count;
        private static readonly double[] Levels = Enumerable.Range(0, 16)
            .Select(i => i == 15 ? 0.0 : Math.Pow(10, -i / 10.0))
            .ToArray();

        public byte[] Buffer => buffer;
        public int Count => count;

        public void Reset()
        {
            Array.Fill(periods, 1);
            Array.Fill(volume, 15);
            Array.Clear(phases);
            selected = 0;
            noise = 0;
            shift = 0x4000;
            sampleClock = 0;
            count = 0;
        }

        public void Write(byte value)
        {
            if ((value & 0x80) != 0)
            {
                selected = (value >> 4) & 7;
            }

            if ((selected & 1) != 0)
            {
                volume[selected >> 1] = value & 15;
            }
            else if (selected == 6)
            {
                noise = value & 7;
                shift = 0x4000;
            }
            else
            {
                int channel = selected >> 1;
                if ((value & 0x80) != 0)
                {
                    periods[channel] = (periods[channel] & 0x3F0) | (value & 15);
                }
                else
                {
                    periods[channel] = (periods[channel] & 15) | ((value & 63) << 4);
                }
            }
        }

        public void BeginFrame()
        {
            count = 0;
        }

        public void Tick(int cpuCycles)
        {
            sampleClock += cpuCycles * SampleRate;
            while (sampleClock >= 2_000_000)
            {
                sampleClock -= 2_000_000;
                short sample = NextSample();
                if (count + 2 <= buffer.Length)
                {
                    buffer[count++] = (byte)sample;
                    buffer[count++] = (byte)(sample >> 8);
                }
            }
        }

        private short NextSample()
        {
            double sum = 0;
            for (int channel = 0; channel < 3; channel++)
            {
                double frequency = ChipClock / (32 * Math.Max(1, periods[channel]));
                phases[channel] += frequency / SampleRate;
                phases[channel] -= Math.Floor(phases[channel]);
                sum += (phases[channel] < 0.5 ? 1 : -1) * Levels[volume[channel]];
            }

            int noisePeriod = (noise & 3) == 3 ? Math.Max(1, periods[2]) : 16 << (noise & 3);
            phases[3] += ChipClock / (32 * noisePeriod * SampleRate);
            while (phases[3] >= 1)
            {
                phases[3] -= 1;
                int feedback = (noise & 4) != 0 ? (shift ^ (shift >> 1)) & 1 : shift & 1;
                shift = (shift >> 1) | (feedback << 14);
            }

            sum += ((shift & 1) == 0 ? -1 : 1) * Levels[volume[3]];
            return (short)(sum * 6500);
        }
    }
}
