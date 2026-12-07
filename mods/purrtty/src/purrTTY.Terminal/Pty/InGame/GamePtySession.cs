using Microsoft.Extensions.Logging;
using purrTTY.Core.Terminal;
using purrTTY.Pty;
using PurrTTY.Terminal.Sessions;
using TerminalKit.Model;

namespace PurrTTY.Terminal.Pty.InGame;

/// <summary>
/// The master side of one in-game PTY: its <b>single</b> terminal emulator (a
/// <see cref="TerminalSession"/> over a libghostty surface and a <see cref="GamePtyProcessManager"/>)
/// and the screens viewing it. Screens are views, like tmux clients on one pane: none owns the
/// emulator, none resizes it, all draw the same <see cref="Frame"/>, which is built once per game
/// frame by <see cref="Tick"/> however many screens are attached — so a terminal reply (a cursor
/// position report, device attributes) reaches the program once, not once per screen.
/// </summary>
/// <remarks>
/// <para><see cref="Tick"/>, once per frame: follow the PTY's size (the emulator and the mouse
/// geometry use the canonical cell size <see cref="CellWidth"/> x <see cref="CellHeight"/>, so every
/// view maps a click to the same cell); after a hangup, turn off the input reports the program had
/// enabled (mouse, focus, kitty keyboard, bracketed paste) while keeping the picture; drain stdout
/// through the line discipline into the emulator; build the frame with replies routed to stdin;
/// send the in-band size report when the program enables it (the emulator reports resizes itself); publish the view count and focus to the PTY.</para>
/// <para>Input: a view encodes keys and mouse against <see cref="Surface"/> and sends the bytes with
/// <see cref="SendInput"/> (or through <see cref="Session"/> inside <see cref="BeginInput"/>), naming
/// its view tag. Main thread only.</para>
/// </remarks>
public sealed class GamePtySession : IDisposable
{
    /// <summary>The cell size, in pixels, the emulator and every view's mouse mapping use.</summary>
    public const int CellWidth = 10, CellHeight = 20;

    /// <summary>How long a program may go without a PTY call before its views show "stalled".</summary>
    public static long StallMilliseconds { get; set; } = 3000;

    /// <summary>
    /// Fed to the emulator after a hangup: every input-report mode a program can turn on, off
    /// again (mouse 1000/1002/1003/1006/1016, focus 1004, in-band resize 2048, bracketed paste
    /// 2004, kitty keyboard flags), so clicks and keys stop being encoded for a program that is gone.
    /// </summary>
    private static readonly byte[] InputReportsOff =
        "\u001b[?1000l\u001b[?1002l\u001b[?1003l\u001b[?1006l\u001b[?1016l\u001b[?1004l\u001b[?2048l\u001b[?2004l\u001b[=0;1u"u8.ToArray();

    private readonly GamePtyProcessManager _process;
    private readonly byte[] _drain = new byte[32768];
    private readonly List<object> _views = new();
    private object? _focusedView;
    private int _sizeVersion;
    private int _hangups;
    private bool _disposed;

    /// <summary>A session for <paramref name="pty"/> over <paramref name="surface"/> (which it owns from now on).</summary>
    public GamePtySession(GamePty pty, ITerminalSurface surface, ILogger? logger = null)
    {
        Pty = pty ?? throw new ArgumentNullException(nameof(pty));
        ArgumentNullException.ThrowIfNull(surface);
        _process = new GamePtyProcessManager(pty);
        _sizeVersion = pty.SizeVersion;
        surface.Resize(pty.Cols, pty.Rows, CellWidth, CellHeight);
        surface.SetMouseGeometry(pty.Cols * CellWidth, pty.Rows * CellHeight, CellWidth, CellHeight);
        Session = new TerminalSession(Guid.NewGuid(), pty.Name, surface, _process, logger);
        // No process to start: the manager completes synchronously.
        Session.InitializeAsync(new ProcessLaunchOptions()).GetAwaiter().GetResult();
        Frame = surface.BuildFrame();
    }

    /// <summary>The PTY.</summary>
    public GamePty Pty { get; }

    /// <summary>The PTY's terminal session (emulator + adapter). Views use it with the shared input encoders.</summary>
    public TerminalSession Session { get; }

    /// <summary>The PTY's one emulator.</summary>
    public ITerminalSurface Surface => Session.Surface;

    /// <summary>The frame of the last <see cref="Tick"/>, the same for every view.</summary>
    public TerminalFrame Frame { get; private set; }

    /// <summary>True while a program has the PTY open.</summary>
    public bool HasProgram => Pty.HasCarrier;

    /// <summary>True when a program has it open but has made no PTY call for <see cref="StallMilliseconds"/>.</summary>
    public bool IsStalled => Pty.HasCarrier && Pty.SlaveIdleMs > StallMilliseconds;

    /// <summary>The badge views draw over the picture, or null: "no program" without a carrier, "stalled" for a silent program.</summary>
    public string? Badge => Pty.IsDeleted ? "PTY deleted" : !Pty.HasCarrier ? "no program" : IsStalled ? "stalled" : null;

    /// <summary>Hangups seen so far (each turned the input reports off).</summary>
    public int Hangups => _hangups;

    /// <summary>The views attached now.</summary>
    public int ViewCount => _views.Count;

    /// <summary>The attached view holding focus, or null.</summary>
    public object? FocusedView => _focusedView;

    /// <summary>Attaches a view (any object identifying it); idempotent.</summary>
    public void Attach(object view)
    {
        if (!_views.Contains(view)) _views.Add(view);
    }

    /// <summary>Detaches a view; detaching the last view is not a hangup.</summary>
    public void Detach(object view)
    {
        _views.Remove(view);
        if (ReferenceEquals(_focusedView, view)) _focusedView = null;
    }

    /// <summary>A view reports whether it holds the (game-wide) input focus.</summary>
    public void SetFocus(object view, bool focused)
    {
        if (focused)
        {
            if (_views.Contains(view)) _focusedView = view;
        }
        else if (ReferenceEquals(_focusedView, view))
        {
            _focusedView = null;
        }
    }

    /// <summary>Sends input bytes a view encoded (keys, mouse, paste) to the program, tagged with <paramref name="viewTag"/>.</summary>
    public void SendInput(ReadOnlySpan<byte> data, int viewTag)
    {
        if (_disposed) return;
        _process.CurrentViewTag = viewTag;
        Session.SendInput(data);
    }

    /// <summary>
    /// Attributes input sent through <see cref="Session"/> (the shared keyboard encoder writes
    /// there) to <paramref name="viewTag"/> until the scope is disposed.
    /// </summary>
    public InputScope BeginInput(int viewTag)
    {
        _process.CurrentViewTag = viewTag;
        return new InputScope(this);
    }

    /// <summary>One frame of the PTY; see the class remarks.</summary>
    public void Tick()
    {
        if (_disposed) return;
        int version = Pty.SizeVersion;
        if (version != _sizeVersion)
        {
            _sizeVersion = version;
            int cols = Pty.Cols, rows = Pty.Rows;
            // The emulator answers mode 2048 itself on a resize: that report is a reply, not a key.
            _process.ReplyMode = true;
            try
            {
                Surface.Resize(cols, rows, CellWidth, CellHeight);
            }
            finally
            {
                _process.ReplyMode = false;
            }
            Surface.SetMouseGeometry(cols * CellWidth, rows * CellHeight, CellWidth, CellHeight);
            Session.UpdateTerminalDimensions(cols, rows);
        }

        if (Pty.TakeHangup())
        {
            _hangups++;
            Surface.Write(InputReportsOff);
        }

        // Everything the program wrote since the last frame (a full 64 KiB ring is 4 passes).
        for (int pass = 0; pass < 8; pass++)
        {
            int n = Pty.DrainOutput(_drain);
            if (n == 0) break;
            _process.Deliver(_drain.AsMemory(0, n));
        }

        _process.ReplyMode = true;
        try
        {
            Frame = Surface.BuildFrame();
        }
        finally
        {
            _process.ReplyMode = false;
        }

        // The emulator reports resizes (above) but not the moment the program turns mode 2048 on.
        if (Pty.Modes.ResizeJustEnabled) Pty.MasterReportSize(Pty.Cols * CellWidth, Pty.Rows * CellHeight);
        Pty.SetViews(_views.Count, _focusedView is null ? 0 : 1);
    }

    /// <summary>Closes the emulator (main thread). The PTY itself is the registry's.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _views.Clear();
        _focusedView = null;
        Session.Dispose();
    }

    /// <summary>Ends a <see cref="BeginInput"/> attribution.</summary>
    public readonly struct InputScope(GamePtySession session) : IDisposable
    {
        /// <inheritdoc/>
        public void Dispose() => session._process.CurrentViewTag = 0;
    }
}

/// <summary>
/// The master sides of every PTY in a <see cref="PtyRegistry"/>: one <see cref="GamePtySession"/>
/// per PTY, created when the PTY appears (by a console command or a program's
/// <c>X_PTY_CREATE</c>) and disposed when it is removed. <see cref="Tick"/> once per game frame,
/// before views draw. Main thread only.
/// </summary>
public sealed class GamePtyHub : IDisposable
{
    private readonly PtyRegistry _registry;
    private readonly Func<GamePty, ITerminalSurface> _surfaces;
    private readonly ILogger? _logger;
    private readonly SortedDictionary<int, GamePtySession> _sessions = new();
    private int _version = -1;
    private bool _disposed;

    /// <summary>A hub over <paramref name="registry"/> making each PTY's emulator with <paramref name="surfaces"/>.</summary>
    public GamePtyHub(PtyRegistry registry, Func<GamePty, ITerminalSurface> surfaces, ILogger? logger = null)
    {
        _registry = registry ?? throw new ArgumentNullException(nameof(registry));
        _surfaces = surfaces ?? throw new ArgumentNullException(nameof(surfaces));
        _logger = logger;
    }

    /// <summary>The game's hub (set by the mod at start).</summary>
    public static GamePtyHub? Shared { get; set; }

    /// <summary>Called for each new session (the mod applies its theme).</summary>
    public Action<GamePtySession>? SessionCreated { get; set; }

    /// <summary>The registry.</summary>
    public PtyRegistry Registry => _registry;

    /// <summary>The live sessions, by PTY number.</summary>
    public IReadOnlyCollection<GamePtySession> Sessions => _sessions.Values;

    /// <summary>The session of <c>PTY[id]</c>, creating it if the PTY exists; null when it does not.</summary>
    public GamePtySession? Get(int id)
    {
        if (_disposed) return null;
        Sync();
        return _sessions.TryGetValue(id, out GamePtySession? session) ? session : null;
    }

    /// <summary>Follows the registry and ticks every session.</summary>
    public void Tick()
    {
        if (_disposed) return;
        Sync();
        foreach (GamePtySession session in _sessions.Values)
        {
            try
            {
                session.Tick();
            }
            catch (Exception e)
            {
                _logger?.LogError(e, "PTY[{Id}] tick failed", session.Pty.Id);
            }
        }
    }

    private void Sync()
    {
        int version = _registry.Version;
        if (version == _version) return;
        _version = version;
        var live = _registry.All;
        foreach (int id in _sessions.Keys.ToArray())
        {
            GamePtySession session = _sessions[id];
            if (live.Any(p => ReferenceEquals(p, session.Pty))) continue;
            _sessions.Remove(id);
            session.Dispose();
        }
        foreach (GamePty pty in live)
        {
            if (_sessions.ContainsKey(pty.Id)) continue;
            var session = new GamePtySession(pty, _surfaces(pty), _logger);
            _sessions[pty.Id] = session;
            SessionCreated?.Invoke(session);
        }
    }

    /// <summary>Disposes every session.</summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        foreach (GamePtySession session in _sessions.Values) session.Dispose();
        _sessions.Clear();
    }
}
