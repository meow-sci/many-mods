namespace purrTTY.Pty;

/// <summary>
/// The table of in-game PTYs, keyed by a small number (<c>PTY[1]</c> … <c>PTY[255]</c>). PTYs
/// live here independently of programs and screens: a program opens one by number, screens attach
/// to one by number, and either can come and go. <see cref="Shared"/> is the game's (process-wide)
/// registry; tests make their own.
/// </summary>
/// <remarks>
/// Lookups (<see cref="Find"/>) are lock-free reads of a copy-on-write array, safe on the solver's
/// dispatch threads; creation and removal take a lock and may come from any thread (a program can
/// create a PTY through <c>x_pty_open(n, X_PTY_CREATE)</c>). The master side notices changes by
/// polling <see cref="Version"/> each frame.
/// </remarks>
public sealed class PtyRegistry
{
    /// <summary>The highest PTY number.</summary>
    public const int MaxId = 255;

    /// <summary>The size of a PTY created without one.</summary>
    public const int DefaultCols = 80, DefaultRows = 24;

    private readonly object _gate = new();
    private GamePty?[] _byId = new GamePty?[MaxId + 1];
    private int _version;

    /// <summary>A registry whose activity clock is <paramref name="clock"/> (milliseconds; default: <see cref="Environment.TickCount64"/>).</summary>
    public PtyRegistry(Func<long>? clock = null)
    {
        Clock = clock ?? (() => Environment.TickCount64);
    }

    /// <summary>
    /// The clock <see cref="Shared"/> measures program activity with (milliseconds). The game sets
    /// one that stands still while the game is paused, so a paused program does not look stalled.
    /// </summary>
    public static Func<long> SharedClock { get; set; } = () => Environment.TickCount64;

    /// <summary>The game's registry.</summary>
    public static PtyRegistry Shared { get; } = new(() => SharedClock());

    /// <summary>This registry's activity clock.</summary>
    public Func<long> Clock { get; }

    /// <summary>Changes whenever a PTY is created or removed.</summary>
    public int Version => Volatile.Read(ref _version);

    /// <summary>The PTY numbered <paramref name="id"/>, or null. Any thread, lock-free.</summary>
    public GamePty? Find(int id) => (uint)id <= MaxId ? Volatile.Read(ref _byId)[id] : null;

    /// <summary>Every PTY, by number.</summary>
    public IReadOnlyList<GamePty> All
    {
        get
        {
            var all = new List<GamePty>();
            foreach (GamePty? pty in Volatile.Read(ref _byId))
            {
                if (pty is not null) all.Add(pty);
            }
            return all;
        }
    }

    /// <summary>
    /// Creates <c>PTY[id]</c>. Throws <see cref="ArgumentOutOfRangeException"/> for an id outside
    /// 1..<see cref="MaxId"/> and <see cref="InvalidOperationException"/> when it exists.
    /// </summary>
    public GamePty Create(int id, int cols = DefaultCols, int rows = DefaultRows, string? name = null,
        PtySizePolicy policy = PtySizePolicy.Fixed)
    {
        if (id < 1 || id > MaxId) throw new ArgumentOutOfRangeException(nameof(id), id, $"a PTY number is 1..{MaxId}");
        lock (_gate)
        {
            if (_byId[id] is not null) throw new InvalidOperationException($"PTY[{id}] exists");
            return AddLocked(new GamePty(id, cols, rows, name, policy, Clock));
        }
    }

    /// <summary>The PTY numbered <paramref name="id"/>, created with the defaults when it does not exist; null for a bad id.</summary>
    public GamePty? GetOrCreate(int id)
    {
        if (id < 1 || id > MaxId) return null;
        lock (_gate)
        {
            return _byId[id] ?? AddLocked(new GamePty(id, DefaultCols, DefaultRows, null, PtySizePolicy.Fixed, Clock));
        }
    }

    /// <summary>Removes <c>PTY[id]</c>: its programs' calls fail from now on and its screens let go. False when there is none.</summary>
    public bool Remove(int id)
    {
        GamePty? removed;
        lock (_gate)
        {
            removed = Find(id);
            if (removed is null) return false;
            var next = (GamePty?[])_byId.Clone();
            next[id] = null;
            Volatile.Write(ref _byId, next);
            Interlocked.Increment(ref _version);
        }
        removed.MarkDeleted();
        return true;
    }

    /// <summary>Removes every PTY.</summary>
    public void Clear()
    {
        foreach (GamePty pty in All) Remove(pty.Id);
    }

    private GamePty AddLocked(GamePty pty)
    {
        var next = (GamePty?[])_byId.Clone();
        next[pty.Id] = pty;
        Volatile.Write(ref _byId, next);
        Interlocked.Increment(ref _version);
        return pty;
    }
}
