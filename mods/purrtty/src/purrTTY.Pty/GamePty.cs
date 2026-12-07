using System.Text.Unicode;

namespace purrTTY.Pty;

/// <summary>
/// One in-game pseudo-terminal, <c>PTY[n]</c>: the byte pipes between a program and the screens
/// showing it, with no OS process anywhere. It exists on its own — programs open and close it,
/// screens attach and detach — and owns:
/// <list type="bullet">
/// <item>a 4 KiB <b>stdin</b> ring (screens → program) and a 64 KiB <b>stdout</b> ring (program → screens);</item>
/// <item>the grid size (cols × rows) and who may change it (<see cref="PtySizePolicy"/>);</item>
/// <item>the line discipline (<see cref="PtyFlags"/>: <c>ONLCR</c> on output, <c>ISIG</c> on input);</item>
/// <item>the <b>carrier</b>: how many program descriptors have it open. When that falls to 0 the PTY
/// hangs up: waiting input is discarded and input stops being accepted until a program opens it again;</item>
/// <item>the poll edges (<see cref="PtyPoll"/>) and the PTY-level private modes (<see cref="PtyModeScanner"/>).</item>
/// </list>
/// </summary>
/// <remarks>
/// Two sides with different threads. The <b>slave</b> members (<c>Slave*</c>) are called by kFS
/// services on the solver's dispatch threads, several vehicles in parallel; the <b>master</b>
/// members (<c>Master*</c>, <see cref="DrainOutput"/>, <see cref="SetViews"/>, <see cref="TakeHangup"/>)
/// by the screens' session on the main thread. One lock guards the rings, counters and flags; the
/// mode scanner is touched by the master side only. Nothing allocates per call after construction.
/// </remarks>
public sealed class GamePty
{
    /// <summary>Capacity of the stdin ring.</summary>
    public const int StdinCapacity = 4096;

    /// <summary>Capacity of the stdout ring.</summary>
    public const int StdoutCapacity = 65536;

    /// <summary>Smallest grid side.</summary>
    public const int MinCols = 8, MinRows = 2;

    /// <summary>Largest grid side.</summary>
    public const int MaxCols = 400, MaxRows = 200;

    private readonly object _gate = new();
    private readonly ByteRing _stdin = new(StdinCapacity);
    private readonly ByteRing _stdout = new(StdoutCapacity);
    private readonly byte[] _scratch = new byte[16384];
    private readonly Func<long> _clock;
    private readonly PtyModeScanner _modes = new();

    private string _name;
    private int _cols, _rows, _sizeVersion;
    private PtySizePolicy _policy;
    private PtyFlags _flags = PtyFlags.Onlcr;
    private int _openCount;
    private uint _edges;
    private bool _deleted, _hangupPending, _focused;
    private int _views, _focusedViews;
    private int _lastInputView = -1;
    private long _lastSlaveMs;
    private long _bytesOut, _bytesIn, _droppedIn, _droppedOut, _hangups;

    internal GamePty(int id, int cols, int rows, string? name, PtySizePolicy policy, Func<long> clock)
    {
        Id = id;
        _cols = ClampCols(cols);
        _rows = ClampRows(rows);
        _name = string.IsNullOrWhiteSpace(name) ? $"PTY[{id}]" : name.Trim();
        _policy = policy;
        _clock = clock;
        _lastSlaveMs = clock();
    }

    /// <summary>The PTY's number (1..<see cref="PtyRegistry.MaxId"/>).</summary>
    public int Id { get; }

    /// <summary>The display name (default <c>PTY[n]</c>).</summary>
    public string Name
    {
        get => Volatile.Read(ref _name);
        set => Volatile.Write(ref _name, string.IsNullOrWhiteSpace(value) ? $"PTY[{Id}]" : value.Trim());
    }

    /// <summary>Grid columns.</summary>
    public int Cols { get { lock (_gate) return _cols; } }

    /// <summary>Grid rows.</summary>
    public int Rows { get { lock (_gate) return _rows; } }

    /// <summary>Changes whenever the size changes (so the master side knows to resize its emulator).</summary>
    public int SizeVersion { get { lock (_gate) return _sizeVersion; } }

    /// <summary>Who may change the size.</summary>
    public PtySizePolicy Policy
    {
        get { lock (_gate) return _policy; }
        set { lock (_gate) _policy = value; }
    }

    /// <summary>The line-discipline flags.</summary>
    public PtyFlags Flags { get { lock (_gate) return _flags; } }

    /// <summary>Program descriptors open on this PTY (the carrier is up while it is above 0).</summary>
    public int OpenCount { get { lock (_gate) return _openCount; } }

    /// <summary>True while a program has the PTY open.</summary>
    public bool HasCarrier { get { lock (_gate) return _openCount > 0 && !_deleted; } }

    /// <summary>True once the PTY was removed from its registry.</summary>
    public bool IsDeleted { get { lock (_gate) return _deleted; } }

    /// <summary>Screens attached (as the master side last reported).</summary>
    public int Views { get { lock (_gate) return _views; } }

    /// <summary>Attached screens that have input focus (0 or 1: focus is game-wide).</summary>
    public int FocusedViews { get { lock (_gate) return _focusedViews; } }

    /// <summary>Bytes waiting on stdin.</summary>
    public int InputAvailable { get { lock (_gate) return _stdin.Count; } }

    /// <summary>Free room on stdout.</summary>
    public int OutputFree { get { lock (_gate) return _stdout.Free; } }

    /// <summary>Counters for <c>purr pty info</c>: bytes the program wrote and read, input and output bytes dropped, hangups.</summary>
    public (long Out, long In, long DroppedIn, long DroppedOut, long Hangups) Counters
    {
        get { lock (_gate) return (_bytesOut, _bytesIn, _droppedIn, _droppedOut, _hangups); }
    }

    /// <summary>Milliseconds (on the registry's clock) since a program last called a service on this PTY.</summary>
    public long SlaveIdleMs
    {
        get { lock (_gate) return Math.Max(0, _clock() - _lastSlaveMs); }
    }

    /// <summary>The private modes the program set (master side only).</summary>
    public PtyModeScanner Modes => _modes;

    // ------------------------------------------------------------------ slave side (any thread)

    /// <summary>Opens one descriptor: raises the carrier. False when the PTY was deleted.</summary>
    public bool SlaveOpen()
    {
        lock (_gate)
        {
            if (_deleted) return false;
            _openCount++;
            _lastSlaveMs = _clock();
            return true;
        }
    }

    /// <summary>Closes one descriptor; the last close hangs up (discards waiting input).</summary>
    public void SlaveClose()
    {
        lock (_gate)
        {
            if (_openCount == 0) return;
            if (--_openCount == 0) HangUpLocked();
        }
    }

    /// <summary>Marks program activity now (any service call on the PTY).</summary>
    public void Touch()
    {
        lock (_gate) _lastSlaveMs = _clock();
    }

    /// <summary>
    /// Queues program output. Returns the bytes taken (a short write when stdout is full; the rest
    /// is the program's to retry), or <c>-</c><see cref="PtyError.Io"/> when the PTY was deleted.
    /// </summary>
    public int SlaveWrite(ReadOnlySpan<byte> data)
    {
        lock (_gate)
        {
            if (_deleted) return -(int)PtyError.Io;
            _lastSlaveMs = _clock();
            int n = _stdout.Write(data);
            _bytesOut += n;
            _droppedOut += data.Length - n;
            return n;
        }
    }

    /// <summary>Takes waiting input; returns the bytes copied (0: nothing waiting), or <c>-</c><see cref="PtyError.Io"/>.</summary>
    public int SlaveRead(Span<byte> destination)
    {
        lock (_gate)
        {
            if (_deleted) return -(int)PtyError.Io;
            _lastSlaveMs = _clock();
            int n = _stdin.Read(destination);
            _bytesIn += n;
            return n;
        }
    }

    /// <summary>The poll bits; the edge bits returned are cleared.</summary>
    public uint SlavePoll()
    {
        lock (_gate)
        {
            _lastSlaveMs = _clock();
            if (_deleted) return PtyPoll.Hup;
            uint bits = _edges;
            _edges = 0;
            if (_stdin.Count > 0) bits |= PtyPoll.In;
            if (_stdout.Free > 0) bits |= PtyPoll.Out;
            return bits;
        }
    }

    /// <summary>Sets the line-discipline flags (only bits in <see cref="PtyFlags.All"/>).</summary>
    public int SlaveSetFlags(uint flags)
    {
        lock (_gate)
        {
            if (_deleted) return -(int)PtyError.Io;
            if ((flags & ~(uint)PtyFlags.All) != 0) return -(int)PtyError.Invalid;
            _flags = (PtyFlags)flags;
            return 0;
        }
    }

    /// <summary>Sets the grid size from the program: only with <see cref="PtySizePolicy.Program"/>, inside the size limits.</summary>
    public int SlaveSetSize(int cols, int rows)
    {
        lock (_gate)
        {
            if (_deleted) return -(int)PtyError.Io;
            if (_policy != PtySizePolicy.Program) return -(int)PtyError.Invalid;
            if (cols < MinCols || cols > MaxCols || rows < MinRows || rows > MaxRows) return -(int)PtyError.Invalid;
            SetSizeLocked(cols, rows);
            return 0;
        }
    }

    // ------------------------------------------------------------------ master side (main thread)

    /// <summary>
    /// Takes program output for the emulator with the output line discipline applied (<c>ONLCR</c>)
    /// and the private modes noted. <paramref name="destination"/> must hold at least 2 bytes; at most
    /// half of it is filled with raw bytes, so <c>\n</c> → <c>\r\n</c> always fits. Returns the bytes written.
    /// </summary>
    public int DrainOutput(Span<byte> destination)
    {
        int raw;
        PtyFlags flags;
        lock (_gate)
        {
            raw = _stdout.Read(_scratch.AsSpan(0, Math.Min(_scratch.Length, destination.Length / 2)));
            flags = _flags;
        }
        if (raw == 0) return 0;
        ReadOnlySpan<byte> src = _scratch.AsSpan(0, raw);
        _modes.Scan(src);
        if ((flags & PtyFlags.Onlcr) == 0)
        {
            src.CopyTo(destination);
            return raw;
        }
        int w = 0;
        foreach (byte b in src)
        {
            if (b == (byte)'\n') destination[w++] = (byte)'\r';
            destination[w++] = b;
        }
        return w;
    }

    /// <summary>True when stdout holds bytes the master has not drained.</summary>
    public bool HasOutput { get { lock (_gate) return _stdout.Count > 0; } }

    /// <summary>
    /// Input from a screen (keys, mouse reports, paste), as one burst: all of it reaches stdin or
    /// none (a half-delivered escape sequence would be worse than a dropped one). With
    /// <see cref="PtyFlags.Isig"/>, Ctrl+C raises <see cref="PtyPoll.Int"/> instead of arriving. With
    /// <c>?7700</c> set, a burst from a different screen than the last one is prefixed with
    /// <c>ESC _ purr;view=N ESC \</c>. Without a carrier input is discarded, as a hung-up tty
    /// discards it. Returns the bytes queued.
    /// </summary>
    public int MasterInput(ReadOnlySpan<byte> data, int viewTag)
    {
        if (data.IsEmpty) return 0;
        lock (_gate)
        {
            if (_deleted || _openCount == 0)
            {
                _droppedIn += data.Length;
                return 0;
            }
            bool isig = (_flags & PtyFlags.Isig) != 0;
            int interrupts = 0;
            if (isig)
            {
                foreach (byte b in data) if (b == 0x03) interrupts++;
            }
            Span<byte> prefix = stackalloc byte[40];
            int prefixLength = 0;
            if (_modes.Views && viewTag != _lastInputView)
            {
                Utf8.TryWrite(prefix, $"\u001b_purr;view={viewTag}\u001b\\", out prefixLength);
            }
            int payload = data.Length - interrupts;
            if (prefixLength + payload > _stdin.Free)
            {
                _droppedIn += data.Length;
                return 0;
            }
            if (interrupts > 0) _edges |= PtyPoll.Int;
            if (payload == 0) return 0;
            if (prefixLength > 0)
            {
                _stdin.Write(prefix[..prefixLength]);
                _lastInputView = viewTag;
            }
            if (interrupts == 0)
            {
                _stdin.Write(data);
            }
            else
            {
                int start = 0;
                for (int i = 0; i <= data.Length; i++)
                {
                    if (i == data.Length || data[i] == 0x03)
                    {
                        if (i > start) _stdin.Write(data[start..i]);
                        start = i + 1;
                    }
                }
            }
            return prefixLength + payload;
        }
    }

    /// <summary>Terminal replies (DSR, DA…) from the emulator: stdin, untagged, no <c>ISIG</c>; dropped without a carrier.</summary>
    public int MasterReply(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty) return 0;
        lock (_gate)
        {
            if (_deleted || _openCount == 0 || !_stdin.TryWriteAll(data))
            {
                _droppedIn += data.Length;
                return 0;
            }
            return data.Length;
        }
    }

    /// <summary>
    /// The master side's view count and how many of them hold focus. A change raises
    /// <see cref="PtyPoll.View"/>; focus arriving or leaving sends <c>ESC [ I</c> / <c>ESC [ O</c>
    /// when the program set <c>?1004</c>.
    /// </summary>
    public void SetViews(int views, int focusedViews)
    {
        lock (_gate)
        {
            if (views == _views && focusedViews == _focusedViews) return;
            _views = views;
            _focusedViews = focusedViews;
            _edges |= PtyPoll.View;
            bool focused = focusedViews > 0;
            if (focused == _focused) return;
            _focused = focused;
            if (_modes.Focus && _openCount > 0 && !_deleted) _stdin.TryWriteAll(focused ? "\u001b[I"u8 : "\u001b[O"u8);
        }
    }

    /// <summary>Sets the size from the host (the player); allowed with either policy.</summary>
    public void MasterSetSize(int cols, int rows)
    {
        lock (_gate)
        {
            if (_deleted) return;
            SetSizeLocked(ClampCols(cols), ClampRows(rows));
        }
    }

    /// <summary>
    /// When the program just enabled <c>?2048</c> (an emulator that implements the mode reports
    /// later resizes itself): sends the in-band size report
    /// <c>ESC [ 48 ; rows ; cols ; height px ; width px t</c> if the program has <c>?2048</c> set.
    /// </summary>
    public void MasterReportSize(int widthPixels = 0, int heightPixels = 0)
    {
        _modes.ResizeJustEnabled = false;
        if (!_modes.Resize) return;
        lock (_gate)
        {
            if (_deleted || _openCount == 0) return;
            Span<byte> report = stackalloc byte[40];
            Utf8.TryWrite(report, $"\u001b[48;{_rows};{_cols};{heightPixels};{widthPixels}t", out int n);
            _stdin.TryWriteAll(report[..n]);
        }
    }

    /// <summary>
    /// True once after each hangup (the last descriptor closed, or the PTY was deleted), so the
    /// master can turn off the input reports the program had enabled in its emulator. Also forgets
    /// the PTY-level modes.
    /// </summary>
    public bool TakeHangup()
    {
        lock (_gate)
        {
            if (!_hangupPending) return false;
            _hangupPending = false;
        }
        _modes.Reset();
        return true;
    }

    /// <summary>Removes the PTY: every slave call now fails with <see cref="PtyError.Io"/> and polls <see cref="PtyPoll.Hup"/>.</summary>
    internal void MarkDeleted()
    {
        lock (_gate)
        {
            if (_deleted) return;
            _deleted = true;
            HangUpLocked();
        }
    }

    private void HangUpLocked()
    {
        _stdin.Clear();
        _lastInputView = -1;
        _hangupPending = true;
        _hangups++;
    }

    private void SetSizeLocked(int cols, int rows)
    {
        if (cols == _cols && rows == _rows) return;
        _cols = cols;
        _rows = rows;
        _sizeVersion++;
        _edges |= PtyPoll.Winch;
    }

    private static int ClampCols(int cols) => Math.Clamp(cols, MinCols, MaxCols);

    private static int ClampRows(int rows) => Math.Clamp(rows, MinRows, MaxRows);
}
