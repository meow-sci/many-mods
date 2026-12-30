using System.Buffers.Binary;
using System.IO.Compression;
using System.Numerics;
using System.Text;

namespace MeowSci.OutOfOptions.Rovers;

internal readonly record struct SavedTrack(string BodyId, TrackStrip Strip);

internal enum TrackReadStatus { Valid, UnsupportedVersion, Invalid }

internal readonly record struct TrackReadResult(TrackReadStatus Status, SavedTrack[] Marks, string? Problem = null);

/// <summary>
/// The gzip-compressed tire-mark sidecar. Positions retain all three body-fixed doubles. The compact
/// geometry fields are already the representation used by the renderer. A body table replaces repeated IDs
/// with two-byte indices. The records are stored by byte column so similar high bytes compress together.
/// Current-schema data is validated completely before returning any marks.
/// </summary>
internal static class TrackSaveCodec
{
    public const string FileName = "ooo-rovers-core-tracks.bin.gz";
    public const ushort Version = 2;
    public const int MaxTracks = 8192;
    public const int MaxCompressedBytes = 4 * 1024 * 1024;
    private const int MaxBodyIdBytes = 256;
    private const uint Magic = 0x4B52545A; // ZTRK
    private const uint EndMagic = 0x444E455A; // ZEND
    private const int LegacyBytes = 70; // body index, double centre, float directions, float appearance
    private const int StripBytes = LegacyBytes + 5; // signed lateral slip and contact kind
    private const int HeaderBytes = 12;
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);

    public static void Write(Stream target, ReadOnlySpan<SavedTrack> marks)
    {
        if (marks.Length > MaxTracks) throw new InvalidDataException("too many tire marks");
        var bodies = new List<string>();
        var bodyIndices = new Dictionary<string, ushort>(StringComparer.Ordinal);
        foreach (ref readonly SavedTrack mark in marks)
        {
            if (string.IsNullOrEmpty(mark.BodyId) || Utf8.GetByteCount(mark.BodyId) > MaxBodyIdBytes)
                throw new InvalidDataException("invalid tire mark body ID");
            if (bodyIndices.ContainsKey(mark.BodyId)) continue;
            bodyIndices.Add(mark.BodyId, (ushort)bodies.Count);
            bodies.Add(mark.BodyId);
        }

        using var zip = new GZipStream(target, CompressionLevel.Optimal, leaveOpen: true);
        using var writer = new BinaryWriter(zip, Utf8, leaveOpen: true);
        writer.Write(Magic);
        writer.Write(Version);
        writer.Write((ushort)bodies.Count);
        writer.Write(marks.Length);
        foreach (string body in bodies)
        {
            byte[] bytes = Utf8.GetBytes(body);
            writer.Write((ushort)bytes.Length);
            writer.Write(bytes);
        }
        byte[] records = new byte[marks.Length * StripBytes];
        using (var recordWriter = new BinaryWriter(new MemoryStream(records)))
            foreach (ref readonly SavedTrack mark in marks)
                WriteRecord(recordWriter, bodyIndices[mark.BodyId], mark.Strip);
        WritePlanes(writer, records, marks.Length);
        writer.Write(EndMagic);
    }

    private static void WriteRecord(BinaryWriter writer, ushort bodyIndex, TrackStrip strip)
    {
        writer.Write(bodyIndex);
        writer.Write(strip.Centre.X);
        writer.Write(strip.Centre.Y);
        writer.Write(strip.Centre.Z);
        WriteDirection(writer, strip.Forward);
        WriteDirection(writer, strip.Normal);
        writer.Write(strip.Width);
        writer.Write(strip.Length);
        writer.Write(strip.Phase);
        writer.Write(strip.Strength);
        writer.Write(strip.Slip);
        writer.Write(strip.Side);
        writer.Write((byte)strip.Kind);
    }

    // Transpose the fixed-width records without changing a single floating-point bit. One scratch plane
    // suffices; repeated high bytes from nearby body-fixed positions and directions become adjacent for gzip.
    private static void WritePlanes(BinaryWriter writer, byte[] records, int count)
    {
        var plane = new byte[count];
        for (int column = 0; column < StripBytes; column++)
        {
            int offset = column;
            for (int row = 0; row < count; row++, offset += StripBytes)
                plane[row] = records[offset];
            writer.Write(plane);
        }
    }

    private static byte[] ReadPlanes(Stream input, int count, int bytes)
    {
        var records = new byte[count * bytes];
        var plane = new byte[count];
        for (int column = 0; column < bytes; column++)
        {
            input.ReadExactly(plane);
            int offset = column;
            for (int row = 0; row < count; row++, offset += bytes)
                records[offset] = plane[row];
        }
        return records;
    }

    private static void WriteDirection(BinaryWriter writer, Vector3 direction)
    {
        writer.Write(direction.X);
        writer.Write(direction.Y);
        writer.Write(direction.Z);
    }

    /// <summary>For preserving an unsupported file when the native save operation replaces its directory.</summary>
    public static ushort? ProbeVersion(Stream input)
    {
        if (!Bounded(input)) return null;
        try
        {
            using var zip = new GZipStream(input, CompressionMode.Decompress, leaveOpen: true);
            using var reader = new BinaryReader(zip, Utf8, leaveOpen: true);
            return reader.ReadUInt32() == Magic ? reader.ReadUInt16() : null;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException)
        {
            return null;
        }
    }

    public static TrackReadResult Read(Stream input)
    {
        if (!Bounded(input)) return Invalid("invalid compressed file size");
        try
        {
            // The gzip size trailer detects even a file truncated just after its last deflate block.
            // GZipStream also verifies the gzip CRC while draining its final bytes.
            long start = input.Position;
            input.Position = input.Length - sizeof(uint);
            Span<byte> trailer = stackalloc byte[sizeof(uint)];
            input.ReadExactly(trailer);
            uint rawLength = BinaryPrimitives.ReadUInt32LittleEndian(trailer);
            input.Position = start;

            using var zip = new GZipStream(input, CompressionMode.Decompress, leaveOpen: true);
            using var reader = new BinaryReader(zip, Utf8, leaveOpen: true);
            if (reader.ReadUInt32() != Magic) return Invalid("not a tire mark sidecar");
            ushort version = reader.ReadUInt16();
            if (version is not (1 or Version))
                return new TrackReadResult(TrackReadStatus.UnsupportedVersion, [], $"unsupported tire mark schema {version}");
            int bodyCount = reader.ReadUInt16();
            int count = reader.ReadInt32();
            if (count < 0 || count > MaxTracks || bodyCount > count || (count > 0 && bodyCount == 0))
                return Invalid("invalid tire mark counts");
            int recordSize = version == 1 ? LegacyBytes : StripBytes;
            int expectedBytes = HeaderBytes + count * recordSize + sizeof(uint);
            var bodies = new string[bodyCount];
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < bodyCount; i++)
            {
                int size = reader.ReadUInt16();
                if (size == 0 || size > MaxBodyIdBytes) return Invalid("invalid tire mark body ID length");
                byte[] bytes = reader.ReadBytes(size);
                if (bytes.Length != size) return Invalid("truncated tire mark body ID");
                string id = Utf8.GetString(bytes);
                if (!seen.Add(id)) return Invalid("duplicate tire mark body ID");
                bodies[i] = id;
                expectedBytes += sizeof(ushort) + size;
            }
            // Bound and check the entire current-schema payload before publishing even one segment.
            if (rawLength != expectedBytes) return Invalid("wrong uncompressed tire mark length");
            using var recordReader = new BinaryReader(new MemoryStream(ReadPlanes(zip, count, recordSize), writable: false));
            if (reader.ReadUInt32() != EndMagic || zip.ReadByte() != -1)
                return Invalid("unexpected tire mark payload ending");
            var marks = new SavedTrack[count];
            for (int i = 0; i < count; i++)
            {
                int index = recordReader.ReadUInt16();
                if ((uint)index >= (uint)bodies.Length) return Invalid("invalid tire mark body index");
                if (!TryReadStrip(recordReader, version, out TrackStrip strip)) return Invalid("invalid tire mark geometry");
                marks[i] = new SavedTrack(bodies[index], strip);
            }
            return new TrackReadResult(TrackReadStatus.Valid, marks);
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or DecoderFallbackException)
        {
            return Invalid(ex.Message);
        }
    }

    private static bool Bounded(Stream input) =>
        input.CanSeek && input.Length - input.Position is >= 18 and <= MaxCompressedBytes;

    private static TrackReadResult Invalid(string problem) => new(TrackReadStatus.Invalid, [], problem);

    private static bool TryReadStrip(BinaryReader reader, ushort version, out TrackStrip strip)
    {
        strip = default;
        var centre = new Vec3d(reader.ReadDouble(), reader.ReadDouble(), reader.ReadDouble());
        var forward = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        var normal = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        float width = reader.ReadSingle(), length = reader.ReadSingle(), phase = reader.ReadSingle();
        float strength = reader.ReadSingle(), slip = reader.ReadSingle();
        // V1 stored only an absolute ratio. Preserve its original softening
        // without inferring drive or braking from an unknown sign.
        float side = version == 1 ? 0 : reader.ReadSingle();
        TrackKind kind = version == 1 ? TrackKind.Legacy : (TrackKind)reader.ReadByte();
        if (!centre.IsFinite || !Unit(forward) || !Unit(normal) || !(Math.Abs(Vector3.Dot(forward, normal)) < .001f)
            || !(width > 0) || !float.IsFinite(width) || !(length > 0) || !float.IsFinite(length)
            || !(phase >= 0 && phase < 1) || !(strength >= 0 && strength <= 1)
            || !(slip >= -1 && slip <= 1 && side >= -1 && side <= 1) || kind > TrackKind.Legacy
            || (kind == TrackKind.Legacy && (slip < 0 || side != 0)))
            return false;
        // Preserve the serialized float directions exactly; the constructor rebuilds the derived basis and bounds.
        strip = new TrackStrip(centre, new Vec3d(forward.X, forward.Y, forward.Z), new Vec3d(normal.X, normal.Y, normal.Z),
            width, length, phase, strength, slip, side, kind);
        return float.IsFinite(strip.Radius);
    }

    private static bool Unit(Vector3 direction) => direction.LengthSquared() is > .999f and < 1.001f;

    /// <summary>Keep the newest known-body entries in original order under the current user limit.</summary>
    public static int Restore<TBody>(ReadOnlySpan<SavedTrack> marks, IReadOnlyDictionary<string, TBody> bodies,
        int limit, Action<TBody, TrackStrip> add) where TBody : notnull
    {
        int remaining = Math.Clamp(limit, 0, MaxTracks);
        int first = marks.Length;
        while (first > 0 && remaining > 0)
            if (bodies.ContainsKey(marks[--first].BodyId)) remaining--;
        int restored = 0;
        for (int i = first; i < marks.Length; i++)
        {
            if (!bodies.TryGetValue(marks[i].BodyId, out TBody? body)) continue;
            add(body, marks[i].Strip);
            restored++;
        }
        return restored;
    }
}
