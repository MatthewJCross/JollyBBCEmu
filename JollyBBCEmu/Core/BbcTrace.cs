using System.Text;
using JollyBBCEmu.CPU;

namespace JollyBBCEmu.Core
{
    public sealed class BbcTrace
    {
        private const int Capacity = 256;
        private readonly TraceEntry[] entries = new TraceEntry[Capacity];
        private int next;
        private int count;

        private readonly record struct TraceEntry(long Cycle, ushort Pc, byte Opcode, byte A, byte X, byte Y, byte Sp, byte P, byte Bank, byte Ifr, bool Irq, bool Nmi);

        public void Reset()
        {
            next = 0;
            count = 0;
        }

        public void Record(long cycle, Cpu6502 cpu, byte opcode, byte bank, byte ifr, bool irq)
        {
            entries[next] = new TraceEntry(cycle, cpu.PC, opcode, cpu.A, cpu.X, cpu.Y, cpu.SP, cpu.P, bank, ifr, irq, false);
            next = (next + 1) % Capacity;
            count = Math.Min(count + 1, Capacity);
        }

        public void MarkLastIrq()
        {
            if (count != 0)
            {
                int index = (next - 1 + Capacity) % Capacity;
                entries[index] = entries[index] with
                {
                    Irq = true
                };
            }
        }

        public void MarkLastNmi()
        {
            if (count != 0)
            {
                int index = (next - 1 + Capacity) % Capacity;
                entries[index] = entries[index] with
                {
                    Nmi = true
                };
            }
        }

        public void AppendTo(StringBuilder builder)
        {
            builder.AppendLine("Last CPU operations (registers at instruction entry; oldest first):");
            int start = (next - count + Capacity) % Capacity;
            for (int i = 0; i < count; i++)
            {
                TraceEntry entry = entries[(start + i) % Capacity];
                string operation = entry.Nmi ? "NMI" : entry.Irq ? "IRQ" : InstructionSet.Instructions[entry.Opcode].Mnemonic;
                builder.AppendLine($"{entry.Cycle,10} PC={entry.Pc:X4} {entry.Opcode:X2} {operation,-4} A={entry.A:X2} X={entry.X:X2} Y={entry.Y:X2} SP={entry.Sp:X2} P={entry.P:X2} ROM={entry.Bank:X1} IFR={entry.Ifr:X2}");
            }
        }
    }
}
