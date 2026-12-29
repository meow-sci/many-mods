using System.IO.Compression;
using System.Numerics;
using System.Text;

namespace MeowSci.OneSmallStepLib;

internal static class SaveFile
{
    public const string Name = "one-small-step.bin.gz";
    private const uint Magic = 0x3153534F;
    private const ushort Version = 4;
    private const int MaxBytes = 4*1024*1024;
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);

    // KSA replaces the entire directory. Carry future versions through an overwrite unchanged.
    public static byte[]? PreserveNewer(string path)
    {
        if (!File.Exists(path)) return null;
        using var file = File.OpenRead(path);
        if (file.Length > MaxBytes) return null;
        using var gzip = new GZipStream(file, CompressionMode.Decompress);
        using var reader = new BinaryReader(gzip);
        if (reader.ReadUInt32() != Magic || reader.ReadUInt16() <= Version) return null;
        file.Position = 0;
        byte[] data = new byte[file.Length];
        file.ReadExactly(data);
        return data;
    }

    public static void Save(string path, Trail trail, int budget, byte[]? preserved)
    {
        string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                if (preserved != null) file.Write(preserved);
                else Write(file, trail, budget);
                file.Flush(true);
            }
            File.Move(temp, path, overwrite: true);
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }

    internal static void Write(Stream stream, Trail trail, int budget)
    {
        using var gzip = new GZipStream(stream, CompressionLevel.Fastest, leaveOpen: true);
        using var writer = new BinaryWriter(gzip);
        writer.Write(Magic);
        int count = trail.Retained(budget);
        // Write the oldest compatible version. Extended IDs still fit in the tile byte.
        ushort version = 2;
        for (int i = trail.Count-count; i < trail.Count; i++)
        {
            ref readonly Print p = ref trail[i];
            if (p.Tile >= Print.FirstImpact + Print.Layouts) { version = Version; break; }
            if (p.Scuff) version = 3;
        }
        writer.Write(version);
        writer.Write(count);
        Span<byte> id = stackalloc byte[255];
        for (int i = trail.Count-count; i < trail.Count; i++)
        {
            ref readonly Print p = ref trail[i];
            int length = Utf8.GetBytes(p.Body, id);
            writer.Write((byte)length);
            writer.Write(id[..length]);
            writer.Write(p.Centre.X);
            writer.Write(p.Centre.Y);
            writer.Write(p.Centre.Z);
            WriteVector(writer, p.Forward);
            WriteVector(writer, p.Normal);
            writer.Write(p.Tile);
            if (p.Scuff)
            {
                writer.Write(p.Force);
                writer.Write(p.Slip);
            }
        }
        writer.Write(~Magic);
    }

    private static void WriteVector(BinaryWriter writer, Vector3 value)
    {
        writer.Write(value.X);
        writer.Write(value.Y);
        writer.Write(value.Z);
    }

    private static Vector3 ReadVector(BinaryReader reader) =>
        new(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());

    public static Trail Read(Stream stream, int limit, IReadOnlyDictionary<string,string> bodies)
    {
        if (stream.Length > MaxBytes) throw new InvalidDataException("Oversized footprint file");
        using var gzip = new GZipStream(stream, CompressionMode.Decompress, leaveOpen: true);
        using var reader = new BinaryReader(gzip);
        uint magic = reader.ReadUInt32();
        ushort version = reader.ReadUInt16();
        if (magic != Magic || version is < 1 or > Version)
            throw new InvalidDataException("Unknown footprint format");
        int count = reader.ReadInt32();
        if (count is < 0 or > Trail.Max) throw new InvalidDataException("Bad footprint count");
        var result = new Trail();
        result.Resize(limit);
        Span<byte> id = stackalloc byte[255];
        string? pairBody = null;
        for (int i = 0; i < count; i++)
        {
            int length = reader.ReadByte();
            if (length == 0) throw new InvalidDataException("Empty body id");
            gzip.ReadExactly(id[..length]);
            string name = Utf8.GetString(id[..length]);
            bool known = bodies.TryGetValue(name, out string? body);
            var p = new Print(body!, new Point(reader.ReadDouble(),reader.ReadDouble(),reader.ReadDouble()),
                ReadVector(reader), ReadVector(reader), reader.ReadSByte());
            if (p.Scuff && version >= 3)
                p = p with { Force = reader.ReadByte(), Slip = reader.ReadByte() };
            if (!p.Valid || (version < 4 && p.Tile >= Print.FirstImpact + Print.Layouts)) throw new InvalidDataException("Invalid footprint");
            if ((version == 1 && p.Pair) || (pairBody != null ? p.Tile != Print.Landing || name != pairBody : p.Tile == Print.Landing))
                throw new InvalidDataException("Broken landing pair");
            pairBody = p.Tile == -Print.Landing ? name : null;
            if (known) result.Add(p);
        }
        if (pairBody != null || reader.ReadUInt32() != ~Magic || gzip.ReadByte() != -1)
            throw new InvalidDataException("Bad footprint footer");
        return result;
    }
}
