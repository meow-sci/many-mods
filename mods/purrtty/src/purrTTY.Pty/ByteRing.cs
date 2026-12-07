namespace purrTTY.Pty;

/// <summary>
/// A fixed-capacity byte FIFO. Writes take what fits (a short write when the ring is full), reads
/// take what is there. Not thread-safe: <see cref="GamePty"/> guards its rings with its own lock.
/// Never allocates after construction.
/// </summary>
public sealed class ByteRing
{
    private readonly byte[] _buffer;
    private int _head;    // index of the oldest byte
    private int _count;

    /// <summary>A ring holding at most <paramref name="capacity"/> bytes.</summary>
    public ByteRing(int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(capacity, 1);
        _buffer = new byte[capacity];
    }

    /// <summary>The most bytes the ring holds.</summary>
    public int Capacity => _buffer.Length;

    /// <summary>Bytes waiting to be read.</summary>
    public int Count => _count;

    /// <summary>Bytes that can still be written.</summary>
    public int Free => _buffer.Length - _count;

    /// <summary>Appends as much of <paramref name="data"/> as fits; returns how many bytes were taken.</summary>
    public int Write(ReadOnlySpan<byte> data)
    {
        int n = Math.Min(data.Length, Free);
        if (n == 0) return 0;
        int tail = (_head + _count) % _buffer.Length;
        int first = Math.Min(n, _buffer.Length - tail);
        data[..first].CopyTo(_buffer.AsSpan(tail, first));
        if (n > first) data[first..n].CopyTo(_buffer.AsSpan(0, n - first));
        _count += n;
        return n;
    }

    /// <summary>Appends all of <paramref name="data"/>, or nothing when it does not fit; true when it was taken.</summary>
    public bool TryWriteAll(ReadOnlySpan<byte> data)
    {
        if (data.Length > Free) return false;
        Write(data);
        return true;
    }

    /// <summary>Moves up to <paramref name="destination"/>.Length of the oldest bytes out; returns how many.</summary>
    public int Read(Span<byte> destination)
    {
        int n = Math.Min(destination.Length, _count);
        if (n == 0) return 0;
        int first = Math.Min(n, _buffer.Length - _head);
        _buffer.AsSpan(_head, first).CopyTo(destination);
        if (n > first) _buffer.AsSpan(0, n - first).CopyTo(destination[first..]);
        _head = (_head + n) % _buffer.Length;
        _count -= n;
        if (_count == 0) _head = 0;
        return n;
    }

    /// <summary>Discards every waiting byte.</summary>
    public void Clear()
    {
        _head = 0;
        _count = 0;
    }
}
