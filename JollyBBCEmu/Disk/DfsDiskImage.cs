using System.IO;
using System.Text;

namespace JollyBBCEmu.Disk
{
    // Raw Acorn DFS sectors. DSD interleaves the two sides, one track at a time.
    // Host files are never changed automatically; writes stay in this memory image.
    public sealed class DfsDiskImage
    {
        public const int SectorBytes = 256;
        public const int SectorsPerTrack = 10;
        public const int TrackBytes = SectorBytes * SectorsPerTrack;

        private readonly object gate = new();
        private readonly byte[] bytes;
        private bool writeProtected = true;
        private long revision;
        private long savedRevision;

        private DfsDiskImage(string name, int tracks, int sides, byte[] data)
        {
            Name = name;
            Tracks = tracks;
            Sides = sides;
            bytes = data;
        }

        public string Name { get; }
        public int Tracks { get; }
        public int Sides { get; }

        public bool WriteProtected
        {
            get
            {
                lock (gate)
                {
                    return writeProtected;
                }
            }
            set
            {
                lock (gate)
                {
                    writeProtected = value;
                }
            }
        }

        public bool Dirty
        {
            get
            {
                lock (gate)
                {
                    return revision != savedRevision;
                }
            }
        }

        public string Description
        {
            get
            {
                lock (gate)
                {
                    return $"{Name} ({Tracks}T/{Sides}S, {(writeProtected ? "RO" : "RW")}{(revision != savedRevision ? ", modified" : "")})";
                }
            }
        }

        public static DfsDiskImage Load(string path)
        {
            return FromBytes(Path.GetFileName(path), File.ReadAllBytes(path));
        }

        public static DfsDiskImage FromBytes(string name, byte[] data)
        {
            string extension = Path.GetExtension(name).ToLowerInvariant();
            int sides = extension switch { ".ssd" => 1, ".dsd" => 2, _ => throw new InvalidDataException("Select a .ssd or .dsd DFS disk image.") };
            if (data.Length < SectorBytes * 2 || data.Length % SectorBytes != 0 || data.Length > 80 * TrackBytes * sides)
            {
                throw new InvalidDataException("Expected a sector-aligned 40- or 80-track DFS image (256-byte sectors).");
            }

            int count = CatalogueSectors(data, 0);
            if (sides == 2 && data.Length >= TrackBytes + SectorBytes * 2)
            {
                count = Math.Max(count, CatalogueSectors(data, TrackBytes));
            }

            int tracks = count == 800 || data.Length > 40 * TrackBytes * sides ? 80 : 40;
            var expanded = new byte[tracks * TrackBytes * sides];
            Buffer.BlockCopy(data, 0, expanded, 0, data.Length);
            return new DfsDiskImage(name, tracks, sides, expanded);
        }

        private static int CatalogueSectors(byte[] data, int offset)
        {
            int sectors = ((data[offset + 0x106] & 3) << 8) | data[offset + 0x107];
            return sectors == 400 || sectors == 800 ? sectors : 0;
        }

        public bool CanTransfer(int side, int track, int sector, int count)
        {
            return (uint)side < (uint)Sides && (uint)track < (uint)Tracks && (uint)sector < SectorsPerTrack && count > 0 && count <= SectorsPerTrack - sector;
        }

        private int Offset(int side, int track, int sector)
        {
            return ((track * Sides + side) * SectorsPerTrack + sector) * SectorBytes;
        }

        public bool ReadSectors(int side, int track, int sector, int count, byte[] target)
        {
            if (!CanTransfer(side, track, sector, count) || target.Length != count * SectorBytes)
            {
                return false;
            }

            lock (gate)
            {
                Buffer.BlockCopy(bytes, Offset(side, track, sector), target, 0, target.Length);
                return true;
            }
        }

        public bool WriteSectors(int side, int track, int sector, int count, byte[] source)
        {
            if (!CanTransfer(side, track, sector, count) || source.Length != count * SectorBytes)
            {
                return false;
            }

            lock (gate)
            {
                if (writeProtected)
                {
                    return false;
                }

                Buffer.BlockCopy(source, 0, bytes, Offset(side, track, sector), source.Length);
                revision++;
                return true;
            }
        }

        public byte[] Snapshot()
        {
            lock (gate)
            {
                return (byte[])bytes.Clone();
            }
        }

        public void SaveCopy(string path)
        {
            string expected = Sides == 1 ? ".ssd" : ".dsd";
            if (!string.Equals(Path.GetExtension(path), expected, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidDataException($"Use the {expected} extension for this image.");
            }

            byte[] copy;
            long version;
            lock (gate)
            {
                copy = (byte[])bytes.Clone();
                version = revision;
            }

            string destination = Path.GetFullPath(path);
            string temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllBytes(temporary, copy);
                File.Move(temporary, destination, true);
            }
            finally
            {
                if (File.Exists(temporary))
                {
                    File.Delete(temporary);
                }
            }

            lock (gate)
            {
                savedRevision = version;
            }
        }

        // Original diagnostic disk, containing a DFS !BOOT text file, not a game or ROM.
        public static DfsDiskImage CreateBootTest()
        {
            byte[] data = new byte[40 * TrackBytes];
            Encoding.ASCII.GetBytes("JOLLYBBC").CopyTo(data, 0);
            Encoding.ASCII.GetBytes("TEST").CopyTo(data, 0x100);
            Encoding.ASCII.GetBytes("!BOOT  $").CopyTo(data, 8);
            byte[] contents = Encoding.ASCII.GetBytes("PRINT \"DISK BOOT OK\"\r");
            data[0x104] = 1;
            data[0x105] = 8;
            data[0x106] = 0x31; // EXEC !BOOT, 400 sectors.
            data[0x107] = 0x90;
            data[0x10C] = (byte)contents.Length;
            data[0x10D] = (byte)(contents.Length >> 8);
            data[0x10F] = 2;
            Buffer.BlockCopy(contents, 0, data, 2 * SectorBytes, contents.Length);
            return FromBytes("BOOTTEST.ssd", data);
        }
    }
}
