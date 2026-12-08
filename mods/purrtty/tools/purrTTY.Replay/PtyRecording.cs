using System.Buffers.Binary;
using System.Text;
using System.Text.Json;

namespace PurrTTY.Replay;

/// <summary>What a recorded event is.</summary>
internal enum RecordKind : byte
{
    /// <summary>Bytes the program wrote to the terminal (PTY output).</summary>
    Output = 1,

    /// <summary>Bytes the terminal sent to the program (replies to queries, keys, mouse).</summary>
    Input = 2,

    /// <summary>A resize: cols, rows, cell pixel width, cell pixel height (four little-endian int32).</summary>
    Resize = 3,

    /// <summary>A named snapshot point (UTF-8 name).</summary>
    Mark = 4,
}

/// <summary>One recorded event, timestamped in microseconds since the recording started.</summary>
internal readonly record struct RecordEvent(RecordKind Kind, long Micros, byte[] Data);

/// <summary>The recording's header: the geometry the program first saw and how it was started.</summary>
internal sealed record RecordingHeader
{
    public int Cols { get; init; }
    public int Rows { get; init; }
    public int CellWidth { get; init; }
    public int CellHeight { get; init; }
    public string Command { get; init; } = "";
    public string Created { get; init; } = "";
    public string Note { get; init; } = "";
}

/// <summary>
/// The <c>.ptyrec</c> format: <c>PTYREC1\n</c>, one JSON header line, then events of
/// <c>kind:u8 micros:i64 length:i32 payload</c> (little-endian). Append-only, so a recording cut short by a
/// crash still replays up to its last whole event.
/// </summary>
internal static class PtyRecording
{
    private static readonly byte[] Magic = "PTYREC1\n"u8.ToArray();

    internal sealed class Writer : IDisposable
    {
        private readonly Stream _stream;
        private readonly object _lock = new();
        private readonly System.Diagnostics.Stopwatch _clock = System.Diagnostics.Stopwatch.StartNew();

        public Writer(string path, RecordingHeader header)
        {
            _stream = File.Create(path);
            _stream.Write(Magic);
            _stream.Write(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(header) + "\n"));
        }

        public long Micros => (long)_clock.Elapsed.TotalMicroseconds;

        public void Add(RecordKind kind, ReadOnlySpan<byte> data)
        {
            Span<byte> head = stackalloc byte[13];
            head[0] = (byte)kind;
            lock (_lock)
            {
                BinaryPrimitives.WriteInt64LittleEndian(head[1..], Micros);
                BinaryPrimitives.WriteInt32LittleEndian(head[9..], data.Length);
                _stream.Write(head);
                _stream.Write(data);
            }
        }

        public void AddResize(int cols, int rows, int cellW, int cellH)
        {
            Span<byte> p = stackalloc byte[16];
            BinaryPrimitives.WriteInt32LittleEndian(p, cols);
            BinaryPrimitives.WriteInt32LittleEndian(p[4..], rows);
            BinaryPrimitives.WriteInt32LittleEndian(p[8..], cellW);
            BinaryPrimitives.WriteInt32LittleEndian(p[12..], cellH);
            Add(RecordKind.Resize, p);
        }

        public void Dispose()
        {
            lock (_lock)
            {
                _stream.Flush();
                _stream.Dispose();
            }
        }
    }

    public static (RecordingHeader Header, List<RecordEvent> Events) Read(string path)
    {
        byte[] all = File.ReadAllBytes(path);
        if (all.Length < Magic.Length || !all.AsSpan(0, Magic.Length).SequenceEqual(Magic))
        {
            throw new InvalidDataException($"{path} is not a .ptyrec recording");
        }

        int nl = Array.IndexOf(all, (byte)'\n', Magic.Length);
        var header = JsonSerializer.Deserialize<RecordingHeader>(all.AsSpan(Magic.Length, nl - Magic.Length))
            ?? throw new InvalidDataException("missing header");
        var events = new List<RecordEvent>();
        int pos = nl + 1;
        while (pos + 13 <= all.Length)
        {
            var kind = (RecordKind)all[pos];
            long micros = BinaryPrimitives.ReadInt64LittleEndian(all.AsSpan(pos + 1));
            int len = BinaryPrimitives.ReadInt32LittleEndian(all.AsSpan(pos + 9));
            if (len < 0 || pos + 13 + len > all.Length)
            {
                break; // truncated tail
            }

            events.Add(new RecordEvent(kind, micros, all.AsSpan(pos + 13, len).ToArray()));
            pos += 13 + len;
        }

        return (header, events);
    }

    public static (int Cols, int Rows, int CellW, int CellH) ParseResize(byte[] p) => (
        BinaryPrimitives.ReadInt32LittleEndian(p),
        BinaryPrimitives.ReadInt32LittleEndian(p.AsSpan(4)),
        BinaryPrimitives.ReadInt32LittleEndian(p.AsSpan(8)),
        BinaryPrimitives.ReadInt32LittleEndian(p.AsSpan(12)));
}
