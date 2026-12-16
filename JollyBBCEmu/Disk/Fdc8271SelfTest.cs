using JollyBBCEmu.Core;
using JollyBBCEmu.CPU;

namespace JollyBBCEmu.Disk
{
    internal static class Fdc8271SelfTest
    {
        public static void Run(Action<bool, string> check)
        {
            var disk = DfsDiskImage.CreateBootTest();
            byte[] source = disk.Snapshot();
            check(disk.Tracks == 40 && disk.Sides == 1 && source.Length == 102400 && source[0x105] == 8 && source[0x106] == 0x31, "DFS diagnostic catalogue geometry");
            var shortened = (byte[])source[..768].Clone();
            shortened[0x106] = 0x33;
            shortened[0x107] = 0x20;
            check(DfsDiskImage.FromBytes("short.ssd", shortened).Snapshot().Length == 204800, "Truncated 80-track SSD expands to catalogue size");
            byte[] doubleSided = new byte[40 * DfsDiskImage.TrackBytes * 2];
            doubleSided[0] = 0x10;
            doubleSided[DfsDiskImage.TrackBytes] = 0x20;
            doubleSided[DfsDiskImage.TrackBytes * 2] = 0x30;
            doubleSided[DfsDiskImage.TrackBytes * 3] = 0x40;
            var dsd = DfsDiskImage.FromBytes("two-sided.dsd", doubleSided);
            byte[] sector = new byte[256];
            check(dsd.ReadSectors(0, 0, 0, 1, sector) && sector[0] == 0x10, "DSD side 0 track 0");
            check(dsd.ReadSectors(1, 0, 0, 1, sector) && sector[0] == 0x20, "DSD side 1 track 0");
            check(dsd.ReadSectors(0, 1, 0, 1, sector) && sector[0] == 0x30, "DSD side 0 track 1");
            check(dsd.ReadSectors(1, 1, 0, 1, sector) && sector[0] == 0x40, "DSD side 1 track 1");
            var fdc = new Fdc8271(true);
            fdc.Mount(0, disk);
            Issue(fdc, 0x53, 0, 0, 0x22);
            check(fdc.Status == 0x80, "8271 multi-sector read busy");
            fdc.Tick(Fdc8271.FirstByteCycles - 1);
            check(!fdc.TakeNmi() && fdc.Status == 0x80, "8271 initial delay");
            fdc.Tick(1);
            bool bytesMatch = true;
            bool interruptsMatch = true;
            for (int i = 0; i < 512; i++)
            {
                interruptsMatch &= fdc.Status == 0x8C && fdc.TakeNmi() && !fdc.TakeNmi();
                bytesMatch &= fdc.Read(4) == source[i] && fdc.Status == 0x80;
                fdc.Tick(Fdc8271.ByteCycles);
            }

            check(bytesMatch, "8271 two sectors match raw image");
            check(interruptsMatch, "8271 per-byte NMI, cleared on data acknowledgement");
            check(fdc.Status == 0x18 && fdc.TakeNmi() && fdc.Read(1) == 0 && fdc.Status == 0 && fdc.NmiEdges == 513, "8271 completion result and separate NMI");
            Issue(fdc, 0x4B, 0, 2, 0x21);
            fdc.Tick(Fdc8271.FirstByteCycles);
            check(fdc.TakeNmi() && fdc.Read(1) == 0x12 && !disk.Dirty, "8271 write-protected read-only disk");
            disk.WriteProtected = false;
            Issue(fdc, 0x4B, 0, 2, 0x21);
            fdc.Tick(Fdc8271.FirstByteCycles);
            bool writesMatch = true;
            for (int i = 0; i < 256; i++)
            {
                writesMatch &= fdc.TakeNmi() && fdc.Status == 0x8C;
                fdc.Write(4, (byte)i);
                fdc.Tick(Fdc8271.ByteCycles);
            }

            check(writesMatch && fdc.TakeNmi() && fdc.Read(1) == 0 && disk.Dirty, "8271 writable disk transfer and dirty flag");
            check(disk.ReadSectors(0, 0, 2, 1, sector) && sector.SequenceEqual(Enumerable.Range(0, 256).Select(i => (byte)i)) && source[512] == (byte)'P', "Written sector persisted only in mounted image");
            Issue(fdc, 0x93, 0, 0, 0x21);
            fdc.Tick(Fdc8271.FirstByteCycles);
            check(fdc.TakeNmi() && fdc.Read(1) == 0x10, "8271 missing physical drive 1");
            Issue(fdc, 0x53, 0, 10, 0x21);
            fdc.Tick(Fdc8271.FirstByteCycles);
            check(fdc.TakeNmi() && fdc.Read(1) == 0x18, "8271 invalid sector");
            fdc.Mount(0, dsd);
            Issue(fdc, 0x3A, 0x23, 0x60);
            Issue(fdc, 0x3D, 0x23);
            check(fdc.Read(1) == 0x60, "8271 drive-output register readback");
            Issue(fdc, 0x53, 0, 0, 0x21);
            fdc.Tick(Fdc8271.FirstByteCycles);
            check(fdc.TakeNmi() && fdc.Read(4) == 0x20, "8271 DSD side selection");
            fdc.Tick(Fdc8271.ByteCycles * 2);
            check(fdc.Read(1) == 0x0A && fdc.TakeNmi(), "8271 late-data result");
            fdc.Reset();
            check(fdc.Status == 0 && !fdc.TakeNmi() && ReferenceEquals(fdc.GetDisk(0), dsd), "8271 reset retains disk");
            Issue(fdc, 0x69, 1);
            fdc.Tick(Fdc8271.FirstByteCycles);
            check(fdc.TakeNmi() && fdc.Read(1) == 0, "8271 seek");
            byte[] os = new byte[0x4000];
            os[0] = 0xEA;
            os[0x3FFA] = 0;
            os[0x3FFB] = 0xC1;
            os[0x3FFC] = 0;
            os[0x3FFD] = 0xC0;
            byte[] handler = [0xAD, 0x84, 0xFE, 0x8D, 0x00, 0x02, 0x40];
            handler.CopyTo(os, 0x100);
            var machine = new BbcMachine(os, new byte[0x4000], new byte[0x4000]);
            BbcMemoryBus bus = machine.Bus;
            bus.Floppy.Mount(0, DfsDiskImage.CreateBootTest());
            machine.Cpu.SetFlag(Flag.I, true);
            bus.Write(0xFE80, 0x53);
            bus.Write(0xFE81, 0);
            bus.Write(0xFE81, 0);
            bus.Write(0xFE81, 0x21);
            bus.Tick(Fdc8271.FirstByteCycles);
            machine.Step();
            check(machine.Cpu.PC == 0xC100 && machine.NmiEntries == 1, "8271 hardware NMI vector despite I flag");
            machine.Step();
            machine.Step();
            machine.Step();
            check(bus.Ram[0x200] == (byte)'J' && machine.Cpu.PC == 0xC000, "Reused CPU NMI handler reads disk register and returns");
            machine.Reset(false, true);
            machine.Input.Clear(machine);
            check(bus.Keyboard.IsDown(0) && bus.Floppy.GetDisk(0) != null, "SHIFT+BREAK holds SHIFT and retains media");
            machine.Input.CancelBootShift(machine);
            check(!bus.Keyboard.IsDown(0), "Synthetic SHIFT releases");
            check(new BbcMachine(os, null).Bus.Read(0xFE80) == 0xFE, "Controller absent without DFS");
        }

        private static void Issue(Fdc8271 fdc, byte command, params byte[] parameters)
        {
            fdc.Write(0, command);
            foreach (byte parameter in parameters)
            {
                fdc.Write(1, parameter);
            }
        }
    }
}
