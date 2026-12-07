using System.Runtime.CompilerServices;
using KSA.Kfs.Host;
using KSA.Kfs.Vm;
using KSA.Kfs.Vm.Image;
using purrTTY.Kfs.Catalog;
using purrTTY.Pty;

namespace purrTTY.Kfs.Runtime;

/// <summary>
/// Which PTY is a computer's <b>controlling</b> PTY: the one its descriptors 0, 1 and 2 (stdin,
/// stdout, stderr) mean. The player binds it — <c>purr kfs tty n</c> for the controlled vehicle,
/// or the purrTTY kFS menu — by vehicle (so it outlives reloads of the program and of the
/// computer), and tests bind a computer directly. Any thread.
/// </summary>
public static class KfsTty
{
    private static readonly object Gate = new();
    private static readonly Dictionary<string, int> ByVehicle = new(StringComparer.Ordinal);
    private static readonly ConditionalWeakTable<VehicleComputer, StrongBox<int>> ByComputer = new();
    private static int _version;

    /// <summary>Changes whenever a binding changes; descriptor tables re-resolve their standard descriptors then.</summary>
    public static int Version => Volatile.Read(ref _version);

    /// <summary>Binds the vehicle named <paramref name="vehicleKey"/> (the game's <c>Vehicle.Id</c>) to <c>PTY[pty]</c>; 0 unbinds.</summary>
    public static void BindVehicle(string vehicleKey, int pty)
    {
        ArgumentNullException.ThrowIfNull(vehicleKey);
        lock (Gate)
        {
            if (pty <= 0) ByVehicle.Remove(vehicleKey);
            else ByVehicle[vehicleKey] = pty;
            _version++;
        }
    }

    /// <summary>Binds <paramref name="computer"/> itself to <c>PTY[pty]</c> (wins over its vehicle's binding); 0 unbinds.</summary>
    public static void BindComputer(VehicleComputer computer, int pty)
    {
        ArgumentNullException.ThrowIfNull(computer);
        lock (Gate)
        {
            ByComputer.AddOrUpdate(computer, new StrongBox<int>(Math.Max(0, pty)));
            _version++;
        }
    }

    /// <summary>The PTY number bound to the vehicle named <paramref name="vehicleKey"/>, or 0.</summary>
    public static int ForVehicle(string? vehicleKey)
    {
        if (vehicleKey is null) return 0;
        lock (Gate) return ByVehicle.TryGetValue(vehicleKey, out int pty) ? pty : 0;
    }

    /// <summary>The controlling PTY number of <paramref name="computer"/>, or 0: its own binding, else its vehicle's.</summary>
    public static int For(VehicleComputer computer)
    {
        lock (Gate)
        {
            if (ByComputer.TryGetValue(computer, out StrongBox<int>? box) && box.Value > 0) return box.Value;
        }
        return ForVehicle(VehicleKeyOf?.Invoke(computer));
    }

    /// <summary>Every vehicle binding (for <c>purr pty ls</c>).</summary>
    public static IReadOnlyList<(string Vehicle, int Pty)> VehicleBindings
    {
        get { lock (Gate) return ByVehicle.Select(kv => (kv.Key, kv.Value)).OrderBy(x => x.Key, StringComparer.Ordinal).ToList(); }
    }

    /// <summary>Resolves a computer to its vehicle's key (the game: the pump's host source); any thread.</summary>
    internal static Func<VehicleComputer, string?>? VehicleKeyOf { get; set; }

    /// <summary>Tests: forgets every binding.</summary>
    internal static void Clear()
    {
        lock (Gate)
        {
            ByVehicle.Clear();
            ByComputer.Clear();
            _version++;
        }
    }
}

/// <summary>
/// One computer's PTY descriptors for the current run: 0..2 are the controlling PTY (opened
/// together on first use, one carrier reference), 3..10 what <c>x_pty_open</c> returned. Every
/// descriptor closes when the run ends — a new run, a stop, a halt, a fault, the host going away —
/// noticed by the next call or the main thread's <see cref="PtyServices.Sweep"/>, whichever comes
/// first. Thread-safe (calls of one computer come from one dispatch at a time, the sweep from the
/// main thread).
/// </summary>
internal sealed class KfsFdTable
{
    /// <summary>Descriptors <c>x_pty_open</c> can hand out (3 .. 3 + this − 1).</summary>
    public const int MaxOpen = 8;

    private readonly object _gate = new();
    private readonly WeakReference<VehicleComputer> _computer;
    private readonly GamePty?[] _open = new GamePty?[MaxOpen];
    private readonly bool[] _stdClosed = new bool[3];
    private object? _run;
    private GamePty? _std;
    private int _stdVersion = -1;

    public KfsFdTable(VehicleComputer computer) => _computer = new WeakReference<VehicleComputer>(computer);

    /// <summary>The computer, while it is alive.</summary>
    public VehicleComputer? Computer => _computer.TryGetTarget(out VehicleComputer? c) ? c : null;

    /// <summary>True while any descriptor is open.</summary>
    public bool AnyOpen
    {
        get
        {
            lock (_gate) return _std is not null || _open.Any(p => p is not null);
        }
    }

    /// <summary>Starts a new run's table when the computer's run (its tick grid) changed; closes everything of the old one.</summary>
    public void SyncRun(object? run)
    {
        lock (_gate)
        {
            if (ReferenceEquals(run, _run)) return;
            CloseAllLocked();
            _run = run;
        }
    }

    /// <summary>The run this table belongs to.</summary>
    public object? Run
    {
        get { lock (_gate) return _run; }
    }

    /// <summary>The PTY behind <paramref name="fd"/>, or an error.</summary>
    public GamePty? Resolve(VehicleComputer computer, uint fd, out PtyError error)
    {
        error = 0;
        lock (_gate)
        {
            if (fd < 3)
            {
                if (_stdClosed[fd])
                {
                    error = PtyError.BadFd;
                    return null;
                }
                int version = KfsTty.Version;
                if (version != _stdVersion || _std is null || _std.IsDeleted)
                {
                    GamePty? bound = PtyRegistry.Shared.Find(KfsTty.For(computer));
                    if (!ReferenceEquals(bound, _std))
                    {
                        _std?.SlaveClose();
                        _std = bound is not null && bound.SlaveOpen() ? bound : null;
                    }
                    _stdVersion = version;
                }
                if (_std is null) error = PtyError.NotATty;
                return _std;
            }
            uint slot = fd - 3;
            if (slot >= MaxOpen || _open[slot] is null)
            {
                error = PtyError.BadFd;
                return null;
            }
            return _open[slot];
        }
    }

    /// <summary>Opens <paramref name="pty"/>; returns the descriptor or a negated error.</summary>
    public int Open(GamePty pty)
    {
        lock (_gate)
        {
            for (int i = 0; i < MaxOpen; i++)
            {
                if (_open[i] is not null) continue;
                if (!pty.SlaveOpen()) return -(int)PtyError.Io;
                _open[i] = pty;
                return i + 3;
            }
            return -(int)PtyError.TooManyFiles;
        }
    }

    /// <summary>Closes <paramref name="fd"/>; returns 0 or a negated error.</summary>
    public int Close(uint fd)
    {
        lock (_gate)
        {
            if (fd < 3)
            {
                if (_stdClosed[fd]) return -(int)PtyError.BadFd;
                _stdClosed[fd] = true;
                if (_stdClosed[0] && _stdClosed[1] && _stdClosed[2] && _std is not null)
                {
                    _std.SlaveClose();
                    _std = null;
                }
                return 0;
            }
            uint slot = fd - 3;
            if (slot >= MaxOpen || _open[slot] is not { } pty) return -(int)PtyError.BadFd;
            _open[slot] = null;
            pty.SlaveClose();
            return 0;
        }
    }

    /// <summary>Closes every descriptor (the run ended).</summary>
    public void CloseAll()
    {
        lock (_gate)
        {
            CloseAllLocked();
            _run = null;
        }
    }

    private void CloseAllLocked()
    {
        _std?.SlaveClose();
        _std = null;
        _stdVersion = -1;
        Array.Clear(_stdClosed);
        for (int i = 0; i < MaxOpen; i++)
        {
            _open[i]?.SlaveClose();
            _open[i] = null;
        }
    }
}

/// <summary>
/// The <c>x_pty_*</c> services (docs/kfs/host/in-game-ptys.md), answered inside <c>SYSCALL</c>
/// through the <c>IssueResult</c> postfix: every call takes effect at once and returns its one
/// result cell. Buffers are read and written straight in the program's RAM with
/// <c>KvmMachine.ReadRam</c> / <c>WriteRam</c> after a bounds check against the image's VM region
/// (a bad buffer returns <c>-X_EFAULT</c>; nothing traps, nothing throws). The requests the VM
/// queues for these calls are claimed and ignored after the tick.
/// </summary>
public static class PtyServices
{
    /// <summary>The most bytes one <c>x_pty_write</c> / <c>x_pty_read</c> moves (a service's cost is fixed).</summary>
    public const int MaxTransfer = 1024;

    private const uint RamFloor = 0x10;   // the null guard ends here

    private static readonly ConditionalWeakTable<VehicleComputer, KfsFdTable> Tables = new();
    private static readonly object LiveGate = new();
    private static readonly List<KfsFdTable> Live = new();

    [ThreadStatic] private static byte[]? _buffer;

    /// <summary>The result cell of PTY service <paramref name="id"/> for <paramref name="computer"/>. Never throws.</summary>
    public static uint Answer(VehicleComputer computer, ushort id, ReadOnlySpan<uint> a)
    {
        try
        {
            KfsFdTable table = TableOf(computer);
            table.SyncRun(computer.Grid);
            return id switch
            {
                Svc.PtyOpen => Open(table, Arg(a, 0), Arg(a, 1)),
                Svc.PtyClose => (uint)table.Close(Arg(a, 0)),
                Svc.PtyWrite => Write(computer, table, Arg(a, 0), Arg(a, 1), Arg(a, 2)),
                Svc.PtyRead => Read(computer, table, Arg(a, 0), Arg(a, 1), Arg(a, 2)),
                Svc.PtyPoll => table.Resolve(computer, Arg(a, 0), out _)?.SlavePoll() ?? 0u,
                Svc.PtyGeti => Geti(computer, table, Arg(a, 0), (PtyProp)Arg(a, 1)),
                Svc.PtySeti => Seti(computer, table, Arg(a, 0), (PtyProp)Arg(a, 1), Arg(a, 2)),
                _ => 0u,
            };
        }
        catch (Exception e)
        {
            KfsLog.Once("pty service", e);
            return Error(PtyError.Io);
        }
    }

    /// <summary>
    /// Main thread, once per frame: closes the descriptors of every computer whose run is over
    /// (stopped, faulted, halted, restarted without a PTY call yet, or gone), so its PTYs hang up
    /// even when the program never calls again.
    /// </summary>
    public static void Sweep()
    {
        // In place, under the list's lock: no copy, so a frame allocates nothing (the lock order
        // is this gate, then a PTY's own lock, as everywhere else).
        lock (LiveGate)
        {
            for (int i = Live.Count - 1; i >= 0; i--)
            {
                KfsFdTable table = Live[i];
                VehicleComputer? computer = table.Computer;
                bool over = computer is null
                    || computer.Grid is null
                    || !ReferenceEquals(computer.Grid, table.Run)
                    || computer.State == ComputerState.Halted
                    || !PartsRegistry.TryGet(computer, out _);
                if (over && table.AnyOpen) table.CloseAll();
                if (computer is null) Live.RemoveAt(i);
            }
        }
    }

    /// <summary>Closes every descriptor of every computer (extension uninstall).</summary>
    public static void CloseAll()
    {
        KfsFdTable[] live;
        lock (LiveGate)
        {
            live = Live.ToArray();
            Live.Clear();
        }
        foreach (KfsFdTable table in live) table.CloseAll();
    }

    /// <summary>True when <paramref name="computer"/> has any PTY descriptor open.</summary>
    public static bool HasOpenDescriptors(VehicleComputer computer) =>
        Tables.TryGetValue(computer, out KfsFdTable? table) && table.AnyOpen;

    private static KfsFdTable TableOf(VehicleComputer computer)
    {
        if (Tables.TryGetValue(computer, out KfsFdTable? table)) return table;
        lock (LiveGate)
        {
            table = Tables.GetValue(computer, c => new KfsFdTable(c));
            if (!Live.Contains(table)) Live.Add(table);
            return table;
        }
    }

    private static uint Open(KfsFdTable table, uint pty, uint flags)
    {
        if (pty is 0 or > PtyRegistry.MaxId || (flags & ~(uint)PtyOpenFlag.Create) != 0) return Error(PtyError.Invalid);
        GamePty? target = (flags & (uint)PtyOpenFlag.Create) != 0
            ? PtyRegistry.Shared.GetOrCreate((int)pty)
            : PtyRegistry.Shared.Find((int)pty);
        return target is null ? Error(PtyError.NoEntry) : (uint)table.Open(target);
    }

    private static uint Write(VehicleComputer computer, KfsFdTable table, uint fd, uint ptr, uint len)
    {
        GamePty? pty = table.Resolve(computer, fd, out PtyError error);
        if (pty is null) return Error(error);
        int n = (int)Math.Min(len, MaxTransfer);
        if (n == 0)
        {
            pty.Touch();
            return 0;
        }
        if (!InRam(computer, ptr, n)) return Error(PtyError.Fault);
        Span<byte> bytes = Buffer().AsSpan(0, n);
        computer.Machine.ReadRam((int)ptr, bytes);
        int taken = pty.SlaveWrite(bytes);
        return (uint)taken;
    }

    private static uint Read(VehicleComputer computer, KfsFdTable table, uint fd, uint ptr, uint cap)
    {
        GamePty? pty = table.Resolve(computer, fd, out PtyError error);
        if (pty is null) return Error(error);
        int n = (int)Math.Min(cap, MaxTransfer);
        if (n == 0)
        {
            pty.Touch();
            return 0;
        }
        if (!InRam(computer, ptr, n)) return Error(PtyError.Fault);
        Span<byte> bytes = Buffer().AsSpan(0, n);
        int got = pty.SlaveRead(bytes);
        if (got > 0) computer.Machine.WriteRam((int)ptr, bytes[..got]);
        return (uint)got;
    }

    private static uint Geti(VehicleComputer computer, KfsFdTable table, uint fd, PtyProp prop)
    {
        GamePty? pty = table.Resolve(computer, fd, out _);
        if (pty is null) return 0;
        pty.Touch();
        return prop switch
        {
            PtyProp.Id => (uint)pty.Id,
            PtyProp.Cols => (uint)pty.Cols,
            PtyProp.Rows => (uint)pty.Rows,
            PtyProp.Views => (uint)pty.Views,
            PtyProp.Focused => pty.FocusedViews > 0 ? 1u : 0u,
            PtyProp.InAvail => (uint)pty.InputAvailable,
            PtyProp.OutFree => (uint)pty.OutputFree,
            PtyProp.Flags => (uint)pty.Flags,
            PtyProp.Size => ((uint)pty.Cols << 16) | (uint)pty.Rows,
            _ => 0u,
        };
    }

    private static uint Seti(VehicleComputer computer, KfsFdTable table, uint fd, PtyProp prop, uint value)
    {
        GamePty? pty = table.Resolve(computer, fd, out PtyError error);
        if (pty is null) return Error(error);
        int r = prop switch
        {
            PtyProp.Flags => pty.SlaveSetFlags(value),
            PtyProp.Size => pty.SlaveSetSize((int)(value >> 16), (int)(value & 0xFFFF)),
            _ => -(int)PtyError.Invalid,
        };
        return (uint)r;
    }

    /// <summary>
    /// True when <c>[ptr, ptr + len)</c> lies inside the program's RAM: above the null guard and
    /// below the VM region (the operand and return stacks), computed in 64 bits.
    /// </summary>
    internal static bool InRam(VehicleComputer computer, uint ptr, int len)
    {
        KvmImage? image = computer.Machine.Image;
        if (image is null) return false;
        ulong end = (ulong)ptr + (ulong)len;
        return ptr >= RamFloor && end <= image.VmRegionBase;
    }

    private static byte[] Buffer() => _buffer ??= new byte[MaxTransfer];

    private static uint Error(PtyError error) => unchecked((uint)-(int)error);

    private static uint Arg(ReadOnlySpan<uint> args, int i) => (uint)i < (uint)args.Length ? args[i] : 0u;
}
