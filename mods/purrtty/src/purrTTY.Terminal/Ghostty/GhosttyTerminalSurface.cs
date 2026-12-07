using Ghostty.Vt.Enums;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using PurrTTY.Terminal.Input;
using TerminalKit.Model;
using GhosttyTypes = Ghostty.Vt.Types;
using VtFrameReader = Ghostty.Vt.RenderFrameReader;
using VtKeyEncoder = Ghostty.Vt.KeyEncoder;
using VtKeyEvent = Ghostty.Vt.KeyEvent;
using VtMouseEncoder = Ghostty.Vt.MouseEncoder;
using VtMouseEvent = Ghostty.Vt.MouseEvent;
using VtRawCell = Ghostty.Vt.RawCell;
using VtRawCellLayout = Ghostty.Vt.RawCellLayout;
using VtRenderState = Ghostty.Vt.RenderState;
using VtTerminal = Ghostty.Vt.Terminal;

namespace PurrTTY.Terminal.Ghostty;

/// <summary>
/// Per-<see cref="GhosttyTerminalSurface.BuildFrame"/> diagnostics for the
/// debug perf HUD. Values are best-effort and engine-specific.
/// </summary>
public struct SurfaceFrameStats
{
    /// <summary>Milliseconds spent feeding PTY bytes (OSC tee + engine VT write).</summary>
    public double WriteMs;

    /// <summary>Milliseconds spent in the engine render-state update.</summary>
    public double UpdateMs;

    /// <summary>Milliseconds spent rebuilding the frame cells + cursor/scrollbar.</summary>
    public double PopulateMs;

    /// <summary>PTY bytes consumed this tick.</summary>
    public int BytesConsumed;

    /// <summary>0 = clean/skipped, 1 = partial row refresh, 2 = full rebuild.</summary>
    public int DirtyState;

    /// <summary>True when the frame was withheld by DEC 2026 synchronized output.</summary>
    public bool SyncPaused;

    /// <summary>
    /// Running total of inbox-overflow events since the surface was created.
    /// Each event causes a CAN+ST to be injected at the drop boundary, which
    /// can abort in-flight APC sequences. Non-zero means kitty graphics may break.
    /// </summary>
    public int InboxDropTotal;

    /// <summary>Whether the frame generation advanced this tick.</summary>
    public bool ContentChanged;

    /// <summary>
    /// Count of APC kitty sequence starts (\\x1b_G) found in the VTWrite input this tick,
    /// or -1 when <see cref="GhosttyTerminalSurface.DiagnoseKittyProtocol"/> is disabled.
    /// Zero starts in a large write means ConPTY may be stripping the APC wrapper before
    /// the data reaches purrTTY.
    /// </summary>
    public int KittyApcStarts;

    // --- Kitty diagnostic fields (all only valid when KittyApcStarts >= 0) ---

    /// <summary>Whether <c>KittyPlacementCursor.Reset()</c> returned true (kitty storage exists in the engine).</summary>
    public bool KittyStorageExists;

    /// <summary>Total placements iterated before filtering (includes virtual + off-screen).</summary>
    public int KittyTotalPlacements;

    /// <summary>
    /// Hex of first 32 bytes immediately after the first \\x1b_G in this tick's input,
    /// or null if no APC was found. Shows whether an APC body follows the header.
    /// </summary>
    public string? KittyApcSample;
}

/// <summary>
/// The libghostty-vt-backed <see cref="ITerminalSurface"/>. Wraps a single
/// engine <c>Terminal</c> + <c>RenderState</c> and turns its state into a
/// renderer-neutral <see cref="TerminalFrame"/>. Owns key/mouse encoders, the
/// OSC sidecar, theme push, and selection.
///
/// Single-threaded native model: <see cref="Write"/> only enqueues bytes under a
/// lock; the engine is mutated exclusively on the tick thread inside
/// <see cref="BuildFrame"/>. All other members must be called on the tick thread.
/// </summary>
public sealed class GhosttyTerminalSurface : ITerminalSurface
{
    private readonly object _sync = new();
    private readonly ILogger _logger;

    private readonly VtTerminal _terminal;
    private readonly VtRenderState _renderState;
    private readonly VtKeyEncoder _keyEncoder;
    private readonly VtMouseEncoder _mouseEncoder;
    private readonly VtMouseEvent _mouseEvent;
    private readonly OscSidecar _osc = new();

    // PTY input is buffered here and applied on the tick. Two buffers are
    // swapped to keep the lock hold time to a pointer swap.
    private byte[] _inbox = new byte[4096];
    private byte[] _scratch = new byte[4096];
    private int _inboxLen;

    // Safety net: the inbox never grows past this. The PTY pumps never sleep
    // (by design) and the inbox only drains on the tick, so a session that is
    // not being ticked (hidden terminal, inactive tab) would otherwise grow
    // without bound under chatty output. The frontend now ticks every session,
    // and a pump thread that fills the inbox now WAITS for the drain
    // (backpressure, see Write) — so hitting the drop path means the tick has
    // stalled past the wait budget; drop is the last resort, not the regulator.
    // Sized to hold >=3 full gatOS screen-stream frame units at their largest
    // (~7 MB at 1440x900 raw), so the lossless park — not the byte-severing
    // drop — stays the steady mechanism across GC hitches (perf plan P5).
    internal const int MaxInboxBytes = 24 * 1024 * 1024;

    // The kitty-graphics image storage budget handed to the native engine at
    // construction. libghostty-vt defaults to 10 MB — about one frame of a large
    // kitty video stream (the gatOS screen stream reaches ~5.2 MB per 1440x900 raw
    // frame), which would make every re-transmit evict whatever else is stored.
    // 256 MiB keeps the fixed-id video pattern a plain in-place replace (gatOS
    // PERF_IMPROVEMENT_PLAN.md P0.2, R2/R3).
    internal const ulong KittyImageStorageLimitBytes = 256UL * 1024 * 1024;

    // How long a pump thread will wait for the tick to drain a full inbox before
    // falling back to the drop+CAN/ST path. Hidden windows drain at ~4 Hz
    // (gotcha 18), so the budget covers two hidden-drain cycles; a wait this
    // long also throttles the producer end to end (SSH window → guest PTY →
    // the gatOS 9p stream, which drops whole frames at the source) — which is
    // exactly the lossless behavior a kitty video stream needs: a mid-stream
    // byte drop severs an APC start and prints the remaining base64 into cells.
    private static readonly TimeSpan WriteBackpressureBudget = TimeSpan.FromMilliseconds(500);

    // The thread that runs BuildFrame (the drain). A Write from this thread must
    // never wait on the drain — it would self-deadlock until the timeout (a
    // custom shell, e.g. the game console, may emit output on the tick thread).
    private int _tickThreadId;

    // Drain up to this many bytes from the inbox per BuildFrame. Large enough that
    // kitty-graphics workloads (terminal-doom at ~55 MB/s, the gatOS screen stream)
    // never starve at sub-60fps game rates — the old 1 MB cap overflowed the inbox
    // and injected DropResetSeq mid-APC, landing base64 in cells as text — but no
    // longer the whole (now 24 MiB) inbox: one tick parsing 24 MiB through the
    // native per-byte APC path would stall the render thread for tens of ms. The
    // catch-up branch in BuildFrame carries any remainder to the next tick while
    // the backpressure park keeps producers lossless.
    internal const int MaxBytesPerTick = 8 * 1024 * 1024;

    // Set when Write had to discard bytes at the inbox tail. The next bytes
    // that are accepted are preceded by CAN + ST, which aborts any escape
    // sequence and terminates any OSC/DCS string left open at the drop
    // boundary (both are no-ops in the parser's ground state), so the engine's
    // parser cannot desync across the gap.
    private bool _inboxDroppedTail;
    private static readonly byte[] DropResetSeq = { 0x18, 0x1B, (byte)'\\' };

    // Running count of inbox-overflow events (transition into dropped state).
    // Surfaced in the perf HUD as "drop:N"; any value above 0 means APC sequences
    // were interrupted by a CAN+ST injection and kitty graphics likely broke.
    private int _inboxDropCount;

    // Engine replies (DA/DSR/...) collected during VTWrite, flushed after.
    private readonly List<byte> _replies = new(256);

    // Device Attributes reply (DA1 = CSI c, DA2 = CSI > c, DA3 = CSI = c).
    // Constant for the surface's lifetime, so one shared instance answers every
    // query. Answering Primary DA matters beyond conformance: it is the *sentinel*
    // that terminal graphics-capability probes depend on. The canonical kitty
    // graphics detection (chafa --probe, the kitty query_terminal kitten,
    // viuer/yazi) sends a kitty query (…a=q…) immediately followed by CSI c, then
    // reads until the DA reply arrives — treating a kitty "OK" seen before it as
    // "kitty graphics supported". The engine already emits that OK (via
    // OnWritePty), but without a DA reply the probe blocks until its timeout and
    // falls back to no-graphics. We quack as a VT220 with ANSI color + clipboard
    // (OSC 52), matching Ghostty's own reply, and DELIBERATELY omit sixel
    // (feature 4): purrtty cannot render sixel yet, so advertising it would make
    // probers pick a protocol we can't honor.
    private static readonly GhosttyTypes.DeviceAttributes DeviceAttributesReply = new()
    {
        ConformanceLevel = 62, // Level 2 conformance (VT220)
        Features = [22, 52],   // 22 = ANSI color, 52 = clipboard (OSC 52)
        DeviceType = 1,        // DA2 device type: VT220
        FirmwareVersion = 10,  // DA2: mirrors Ghostty's "\x1b[>1;10;0c"
        UnitId = 0,            // DA3 unit id
    };

    private bool _bellPending;
    private bool _titlePending;
    private bool _pendingChange = true; // first frame counts as a change

    // Synchronized output (DEC mode 2026): timestamp of when the pause began,
    // 0 when not paused. Frames are withheld while an app batches a redraw,
    // bounded by SyncOutputTimeout in case it never clears the mode.
    private long _syncOutputSince;

    /// <summary>
    /// How long a DEC 2026 pause may withhold frames before rendering goes
    /// live anyway (a stuck app must not freeze the terminal). Internal-settable
    /// so tests can exercise the timeout branch without a 1 s wait.
    /// </summary>
    internal TimeSpan SyncOutputTimeout { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>Diagnostics from the most recent <see cref="BuildFrame"/> (for the perf HUD).</summary>
    public SurfaceFrameStats LastFrameStats;

    // Interned grapheme strings so steady-state frame rebuilds allocate nothing.
    private readonly GraphemeCache _graphemes = new();

    // One-time cross-check of the managed packed-cell decode against the
    // native accessors (catches a pin bump that changes the bit layout).
    private static int s_cellLayoutChecked;

    private int _cellPxW;
    private int _cellPxH;

    // The cell size the engine last resolved kitty placement pixel sizes against (set by Resize).
    private int _engineCellPxW;
    private int _engineCellPxH;
    private int _surfacePxW;
    private int _surfacePxH;
    private long _generation;

    // Drag-selection anchor: a *tracked* grid ref (engine-owned bookkeeping)
    // so it both survives viewport scrolls and follows page churn. The tracked
    // object is created once and reused via Set() for subsequent drags.
    private global::Ghostty.Vt.TrackedGridRef? _selectionAnchor;
    private bool _selectionRectangle;
    private bool _hasSelectionAnchor;

    private readonly TerminalFrame _frame;
    private bool _disposed;

    // Kitty graphics: the engine parses/stores images + placements inside VTWrite;
    // this reusable cursor only reads them on the tick (gotcha 1). Created lazily on
    // first frame and reset each tick. `_emittedImageContent` maps image id → FNV-1a-64
    // of the last-decoded payload: a hash change (same id, new content) means the app
    // re-transmitted the image (terminal-doom and the gatOS screen stream send a fresh
    // frame to the same id every tick), so we re-decode it. The data LENGTH is not a
    // usable proxy — raw-format video frames all have identical length (and compressed
    // ones collide), which froze the frontend texture on frame 1. `_prevPlacements`
    // drives the change signal so a still image alone doesn't bump the frame generation
    // every tick. The two scratch lists keep the per-tick bookkeeping allocation-free.
    private global::Ghostty.Vt.KittyPlacementCursor? _kittyCursor;
    // Reused staging for non-raw payloads (zlib/png): grown to the largest payload seen,
    // so the slow decode path stops allocating a fresh payload copy per changed frame.
    private byte[] _imagePayloadScratch = [];
    private bool _decodeKittyImages = true;
    private readonly Dictionary<uint, ulong> _emittedImageContent = new();
    private readonly List<uint> _seenImageIds = new(4);
    private readonly List<uint> _staleImageIds = new(4);
    private long _imageVersionCounter;
    private ImagePlacement[] _prevPlacements = [];

    /// <summary>
    /// When true, each VTWrite input is scanned for APC kitty sequence starts (\\x1b_G)
    /// to diagnose whether ConPTY is stripping the APC wrapper before data reaches purrTTY.
    /// The count appears in <see cref="LastFrameStats"/>.KittyApcStarts and the perf HUD.
    /// Large writes with zero starts → ConPTY is likely mangling the APC sequences.
    /// Toggle from Window → "Diagnose kitty APC bytes".
    /// </summary>
    public static bool DiagnoseKittyProtocol { get; set; }

    // Throttle timestamp for kitty diagnostic warning log (once per second).
    private long _kittyDiagWarnTs;
    private long _kittyDiagImgWarnTs;

    // Cached diagnostic state read by DrawPerfHud via LastFrameStats each tick.
    private bool _kittyDiagStorageExists;
    private int _kittyDiagTotalPlacements;
    private string? _kittyDiagApcSample; // updated once per second (string alloc)

    public GhosttyTerminalSurface(int cols, int rows, ILogger? logger = null, nuint? maxScrollback = null)
    {
        if (cols <= 0) throw new ArgumentOutOfRangeException(nameof(cols));
        if (rows <= 0) throw new ArgumentOutOfRangeException(nameof(rows));

        _logger = logger ?? NullLogger.Instance;
        EnsurePngDecoder(_logger);

        _terminal = new VtTerminal(cols, rows, opts =>
        {
            if (maxScrollback is { } mb)
            {
                opts.MaxScrollback = mb;
            }

            opts.OnWritePty = span => _replies.AddRange(span);
            opts.OnBell = () => _bellPending = true;
            opts.OnTitleChanged = () => _titlePending = true;
            opts.OnDeviceAttributes = () => DeviceAttributesReply;
            // XTWINOPS size reports (CSI 14t / 16t / 18t) and in-band resize reports. Programs that
            // lay out pixels (kitty graphics: kittybrowser, image viewers) ask for the cell size this
            // way when the PTY's winsize carries no pixels; unanswered, they guess and every image
            // they size in pixels lands at the wrong scale. No answer until a cell size is known.
            opts.OnSize = SizeReport;
        });
        _terminal.KittyImageStorageLimit = KittyImageStorageLimitBytes;

        _renderState = new VtRenderState();
        _keyEncoder = new VtKeyEncoder();
        _mouseEncoder = new VtMouseEncoder();
        _mouseEvent = new VtMouseEvent();

        _osc.IconNameChanged += name => IconNameChanged?.Invoke(name);
        _osc.ClipboardRequested += req => ClipboardRequested?.Invoke(req);

        _frame = new TerminalFrame(cols, rows);

        if (Interlocked.Exchange(ref s_cellLayoutChecked, 1) == 0)
        {
            try
            {
                if (!VtRawCellLayout.Validate(out var layoutError))
                {
                    _logger.LogError(
                        "libghostty-vt packed-cell layout mismatch — cell rendering will be wrong until the managed decode is updated: {Error}",
                        layoutError);
                }
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "libghostty-vt cell layout self-check failed to run");
            }
        }
    }

    private static int s_pngDecoderInstalled;

    /// <summary>
    /// libghostty-vt decodes nothing itself: until a PNG decoder is installed (process-wide, before
    /// any terminal is in use), every kitty image sent as PNG (<c>f=100</c>) is rejected and never
    /// stored. Programs that send PNG frames (kittybrowser's pages, many image viewers) then draw
    /// nothing, and their later placements of those images answer ENOENT.
    /// </summary>
    private static void EnsurePngDecoder(ILogger logger)
    {
        if (Interlocked.Exchange(ref s_pngDecoderInstalled, 1) != 0)
        {
            return;
        }

        try
        {
            global::Ghostty.Vt.GhosttySys.SetPngDecoder(KittyImageDecoder.DecodePngForEngine);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "Could not install the kitty graphics PNG decoder; PNG images will not display");
        }
    }

    private (ushort Rows, ushort Cols, uint CellWidth, uint CellHeight)? SizeReport()
    {
        if (_engineCellPxW <= 0 || _engineCellPxH <= 0)
        {
            return null;
        }

        return ((ushort)_terminal.Rows, (ushort)_terminal.Cols, (uint)_engineCellPxW, (uint)_engineCellPxH);
    }

    /// <summary>Test seam: the engine terminal, for asserting native-side configuration.</summary>
    internal VtTerminal EngineTerminal => _terminal;

    /// <inheritdoc/>
    public bool DecodeKittyImages
    {
        get => _decodeKittyImages;
        set
        {
            // Re-enabling must force a placement scan on the next tick: image content that
            // arrived while decoding was off never updated _emittedImageContent, so the scan
            // re-hashes, mismatches, and decodes — without waiting for new bytes.
            if (value && !_decodeKittyImages)
            {
                _pendingChange = true;
            }

            _decodeKittyImages = value;
        }
    }

    /// <inheritdoc/>
    public void ResendImages()
    {
        ThrowIfDisposed();
        _emittedImageContent.Clear();
        _pendingChange = true;
    }

    public int Cols => _terminal.Cols;
    public int Rows => _terminal.Rows;
    public TerminalFrame CurrentFrame => _frame;
    public bool IsBracketedPasteEnabled => _terminal.ModeGet(TerminalMode.BracketedPaste);
    public bool IsMouseTrackingEnabled => _terminal.MouseTracking;

    public KittyKeyboardFlags KittyKeyboardFlags
    {
        get
        {
            ThrowIfDisposed();
            return (KittyKeyboardFlags)_terminal.KittyKeyboardFlags;
        }
    }

    public event Action<byte[]>? PtyReply;
    public event Action? Bell;
    public event Action<string>? TitleChanged;
    public event Action<string>? IconNameChanged;
    public event Action<ClipboardRequest>? ClipboardRequested;
    public event Action? FrameChanged;

    // ---- IN: data + viewport ----

    public void Write(ReadOnlySpan<byte> data)
    {
        if (data.IsEmpty || _disposed)
        {
            return;
        }

        bool dropped = false;
        lock (_sync)
        {
            // Backpressure: when the inbox is full, wait for the tick to drain it
            // instead of shearing the byte stream (a mid-stream drop severs APC
            // starts and prints kitty base64 into cells). Only pump threads wait —
            // never the tick thread itself — and a write that could never fit
            // (larger than the whole inbox) skips straight to the drop path.
            if (Environment.CurrentManagedThreadId != Volatile.Read(ref _tickThreadId)
                && data.Length + DropResetSeq.Length <= MaxInboxBytes)
            {
                long waitStart = 0;
                while (!_disposed
                       && (long)_inboxLen + (_inboxDroppedTail ? DropResetSeq.Length : 0) + data.Length
                           > MaxInboxBytes)
                {
                    waitStart = waitStart == 0 ? System.Diagnostics.Stopwatch.GetTimestamp() : waitStart;
                    var remaining = WriteBackpressureBudget
                                    - System.Diagnostics.Stopwatch.GetElapsedTime(waitStart);
                    if (remaining <= TimeSpan.Zero || !Monitor.Wait(_sync, remaining))
                    {
                        break; // budget exhausted (or spurious timeout) — fall through to drop
                    }
                }

                if (_disposed)
                {
                    return;
                }
            }

            int prefix = _inboxDroppedTail ? DropResetSeq.Length : 0;
            long required = (long)_inboxLen + prefix + data.Length;
            if (required > MaxInboxBytes)
            {
                dropped = !_inboxDroppedTail;
                if (dropped) _inboxDropCount++;
                _inboxDroppedTail = true;
            }
            else
            {
                EnsureInboxCapacity((int)required);
                if (_inboxDroppedTail)
                {
                    DropResetSeq.CopyTo(_inbox.AsSpan(_inboxLen));
                    _inboxLen += DropResetSeq.Length;
                    _inboxDroppedTail = false;
                }

                data.CopyTo(_inbox.AsSpan(_inboxLen));
                _inboxLen += data.Length;
            }
        }

        if (dropped)
        {
            // Logged on the transition into the dropped state only, so a
            // firehose of writes cannot flood the log.
            _logger.LogWarning(
                "Terminal inbox exceeded {Cap} bytes while not being drained; discarding PTY output until the backlog is consumed",
                MaxInboxBytes);
        }
    }

    public void Resize(int cols, int rows, int cellPixelWidth = 0, int cellPixelHeight = 0)
    {
        ThrowIfDisposed();
        if (cols <= 0 || rows <= 0)
        {
            return;
        }

        if (cellPixelWidth > 0) _cellPxW = cellPixelWidth;
        if (cellPixelHeight > 0) _cellPxH = cellPixelHeight;

        _terminal.Resize(cols, rows, _cellPxW, _cellPxH);
        _engineCellPxW = _cellPxW;
        _engineCellPxH = _cellPxH;
        _frame.Resize(cols, rows);
        _pendingChange = true;
    }

    public void ScrollBy(int deltaRows)
    {
        ThrowIfDisposed();
        _terminal.ScrollViewportBy(deltaRows);
        _pendingChange = true;
    }

    public void ScrollToTop()
    {
        ThrowIfDisposed();
        _terminal.ScrollViewportToTop();
        _pendingChange = true;
    }

    public void ScrollToBottom()
    {
        ThrowIfDisposed();
        _terminal.ScrollViewportToBottom();
        _pendingChange = true;
    }

    // ---- IN: selection ----

    public void SelectCells(GridPoint anchor, GridPoint head, bool rectangle = false)
    {
        ThrowIfDisposed();
        var a = _terminal.GetGridRef(GhosttyTypes.Point.Viewport(anchor.Col, anchor.Row));
        var h = _terminal.GetGridRef(GhosttyTypes.Point.Viewport(head.Col, head.Row));
        _terminal.SetSelection(a, h, rectangle);
        _pendingChange = true;
    }

    public void BeginSelectCells(GridPoint anchor, bool rectangle = false)
    {
        ThrowIfDisposed();
        // Pin the anchor to content with a tracked grid ref, not to a viewport
        // row, so it stays put when the viewport scrolls mid-drag. An untracked
        // GridRef is only valid until the next mutating engine call — PTY bytes
        // are fed between begin and extend, and scrollback pruning or reflow can
        // free the page an untracked anchor points into (dangling native node).
        var point = GhosttyTypes.Point.Viewport(anchor.Col, anchor.Row);
        if (_selectionAnchor is { } tracked)
        {
            _hasSelectionAnchor = tracked.Set(point);
        }
        else
        {
            _selectionAnchor = _terminal.TrackGridRef(point);
            _hasSelectionAnchor = _selectionAnchor is not null;
        }

        _selectionRectangle = rectangle;
    }

    public void ExtendSelectCells(GridPoint head)
    {
        ThrowIfDisposed();
        if (!_hasSelectionAnchor || _selectionAnchor is not { } anchor)
        {
            return;
        }

        // The anchored content can be discarded mid-drag (e.g. scrollback
        // pruning under heavy output). End the drag gracefully instead of
        // handing the engine a stale reference.
        if (!anchor.TrySnapshot(out var anchorRef))
        {
            _hasSelectionAnchor = false;
            return;
        }

        var h = _terminal.GetGridRef(GhosttyTypes.Point.Viewport(head.Col, head.Row));
        _terminal.SetSelection(anchorRef, h, _selectionRectangle);
        _pendingChange = true;
    }

    public void SelectWord(GridPoint point)
    {
        ThrowIfDisposed();
        _terminal.SelectWord(_terminal.GetGridRef(GhosttyTypes.Point.Viewport(point.Col, point.Row)));
        _pendingChange = true;
    }

    public void SelectLine(GridPoint point)
    {
        ThrowIfDisposed();
        _terminal.SelectLine(_terminal.GetGridRef(GhosttyTypes.Point.Viewport(point.Col, point.Row)));
        _pendingChange = true;
    }

    public void SelectAll()
    {
        ThrowIfDisposed();
        _terminal.SelectAll();
        _pendingChange = true;
    }

    public void ClearSelection()
    {
        ThrowIfDisposed();
        _terminal.ClearSelection();
        _hasSelectionAnchor = false;
        _pendingChange = true;
    }

    public bool HasSelection
    {
        get
        {
            ThrowIfDisposed();
            return _terminal.HasSelection;
        }
    }

    public string? GetSelectionText()
    {
        ThrowIfDisposed();
        return _terminal.GetSelectionText();
    }

    // ---- IN: theme + cursor ----

    public void SetTheme(TerminalTheme theme)
    {
        ThrowIfDisposed();
        ArgumentNullException.ThrowIfNull(theme);

        var palette = new GhosttyTypes.ColorRgb[256];
        for (int i = 0; i < 256; i++)
        {
            var c = theme.Palette[i];
            palette[i] = new GhosttyTypes.ColorRgb { R = c.R, G = c.G, B = c.B };
        }

        _terminal.SetColorPalette(palette);
        _terminal.SetForegroundColor(ToColorRgb(theme.DefaultForeground));
        _terminal.SetBackgroundColor(ToColorRgb(theme.DefaultBackground));
        _terminal.SetCursorColor(ToColorRgb(theme.Cursor));
        _pendingChange = true;
    }

    public void SetCursorStyle(CursorShape shape, bool blink)
    {
        ThrowIfDisposed();
        _terminal.SetDefaultCursorStyle(ToVisualStyle(shape));
        _terminal.SetDefaultCursorBlink(blink);
        _pendingChange = true;
    }

    // ---- IN: input encoding ----

    public int EncodeKey(in TerminalKeyEvent keyEvent, Span<byte> output)
    {
        ThrowIfDisposed();

        try
        {
            return EncodeKeyOnce(keyEvent, output);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Key encode failed for {Key}", keyEvent.Key);
            return 0;
        }
    }

    // Use a fresh native event per call: the engine distinguishes "no text"
    // (named keys → encode from Key) from "empty text", and a reused event
    // cannot reliably clear previously-set UTF-8. Key presses are infrequent.
    private int EncodeKeyOnce(in TerminalKeyEvent keyEvent, Span<byte> output)
    {
        _keyEncoder.ConfigureFromTerminal(_terminal);
        using var ev = new VtKeyEvent
        {
            Key = (int)keyEvent.Key,
            Action = (int)keyEvent.Action,
            Modifiers = (ushort)keyEvent.Modifiers,
        };
        if (!string.IsNullOrEmpty(keyEvent.Text))
        {
            ev.Text = keyEvent.Text;

            // Shift is what turned 'w' into "W", so it is consumed by the text,
            // as Ghostty's own apprt reports it. Alt is never consumed (Option is
            // Alt on macOS), and Ctrl never produces text.
            ev.ConsumedModifiers = (ushort)(keyEvent.Modifiers & KeyModifiers.Shift);
        }

        // The kitty keyboard protocol encoder builds the CSI…u sequence for
        // letters/digits/punctuation from the unshifted codepoint and, unlike
        // the legacy encoder, has no key.codepoint() fallback — so without this
        // every Ctrl/Alt+<letter> encodes to zero bytes while an app (e.g.
        // atuin) has the protocol enabled, silently dropping the chord. It is
        // set with Text too, as Ghostty does: with neither, a typed key under
        // "report all keys as escape codes" (terminal-doom) falls back to plain
        // text and its release has nothing to pair with.
        uint cp = UnshiftedCodepoint(keyEvent.Key);
        if (cp != 0)
        {
            ev.UnshiftedCodepoint = cp;
        }

        var bytes = _keyEncoder.Encode(ev);
        int n = Math.Min(bytes.Length, output.Length);
        bytes[..n].CopyTo(output);
        return n;
    }

    // Maps a physical key to its shift-unapplied codepoint, mirroring
    // libghostty's own Key.codepoint() table (input/key.zig). Returns 0 for
    // keys with no printable codepoint (named/functional keys — the kitty
    // encoder handles those from its predefined table instead). TerminalKey
    // values are the GhosttyKey enum values, and the letter/digit ranges are
    // contiguous, so the ranges below stay in lockstep with that enum.
    private static uint UnshiftedCodepoint(TerminalKey key) => key switch
    {
        >= TerminalKey.A and <= TerminalKey.Z => (uint)('a' + (key - TerminalKey.A)),
        >= TerminalKey.Digit0 and <= TerminalKey.Digit9 => (uint)('0' + (key - TerminalKey.Digit0)),
        TerminalKey.Space => ' ',
        TerminalKey.Semicolon => ';',
        TerminalKey.Quote => '\'',
        TerminalKey.Comma => ',',
        TerminalKey.Backquote => '`',
        TerminalKey.Period => '.',
        TerminalKey.Slash => '/',
        TerminalKey.Minus => '-',
        TerminalKey.Equal => '=',
        TerminalKey.BracketLeft => '[',
        TerminalKey.BracketRight => ']',
        TerminalKey.Backslash => '\\',
        _ => 0u,
    };

    public int EncodeMouse(in TerminalMouseEvent mouseEvent, Span<byte> output)
    {
        ThrowIfDisposed();
        if (!_terminal.MouseTracking)
        {
            return 0;
        }

        // The whole encode (configure + event setters + encode) is guarded,
        // mirroring EncodeKey: a native failure in any step degrades to "no
        // bytes", never an exception on the input path.
        try
        {
            return EncodeMouseOnce(mouseEvent, output);
        }
        catch (Exception ex)
        {
            _logger.LogDebug(ex, "Mouse encode failed");
            return 0;
        }
    }

    private int EncodeMouseOnce(in TerminalMouseEvent mouseEvent, Span<byte> output)
    {
        _mouseEncoder.ConfigureFromTerminal(_terminal);
        if (_surfacePxW > 0 && _surfacePxH > 0 && _cellPxW > 0 && _cellPxH > 0)
        {
            _mouseEncoder.SetSize(_surfacePxW, _surfacePxH, _cellPxW, _cellPxH);
        }

        _mouseEvent.Action = (int)mouseEvent.Action;
        _mouseEvent.Button = ToNativeButton(mouseEvent.Button);
        _mouseEvent.Modifiers = (int)mouseEvent.Modifiers;
        _mouseEvent.X = mouseEvent.X;
        _mouseEvent.Y = mouseEvent.Y;

        var bytes = _mouseEncoder.Encode(_mouseEvent);
        int n = Math.Min(bytes.Length, output.Length);
        bytes[..n].CopyTo(output);
        return n;
    }

    public void SetMouseGeometry(int surfacePixelWidth, int surfacePixelHeight, int cellPixelWidth, int cellPixelHeight)
    {
        ThrowIfDisposed();
        _surfacePxW = surfacePixelWidth;
        _surfacePxH = surfacePixelHeight;
        if (cellPixelWidth > 0) _cellPxW = cellPixelWidth;
        if (cellPixelHeight > 0) _cellPxH = cellPixelHeight;
    }

    public byte[] EncodePaste(ReadOnlySpan<byte> text)
    {
        ThrowIfDisposed();
        return global::Ghostty.Vt.Paste.Encode(text, IsBracketedPasteEnabled);
    }

    // ---- OUT: frame ----

    public TerminalFrame BuildFrame()
    {
        ThrowIfDisposed();
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();

        // Writers from this thread must never wait on the drain (see Write).
        Volatile.Write(ref _tickThreadId, Environment.CurrentManagedThreadId);

        int inputLen;
        int inboxDropSnap;
        lock (_sync)
        {
            inboxDropSnap = _inboxDropCount;
            if (_inboxLen <= MaxBytesPerTick)
            {
                inputLen = _inboxLen;
                if (inputLen > 0)
                {
                    (_inbox, _scratch) = (_scratch, _inbox);
                    _inboxLen = 0;
                }
            }
            else
            {
                // Backlog catch-up: feed at most MaxBytesPerTick this tick so a
                // large buffered burst cannot stall the render thread for one
                // giant VTWrite; the rest is consumed on subsequent ticks.
                // NOTE: with MaxBytesPerTick == MaxInboxBytes this branch is
                // unreachable — _inboxLen can never exceed MaxInboxBytes.
                inputLen = MaxBytesPerTick;
                if (_scratch.Length < inputLen)
                {
                    _scratch = new byte[inputLen];
                }

                Array.Copy(_inbox, 0, _scratch, 0, inputLen);
                Array.Copy(_inbox, inputLen, _inbox, 0, _inboxLen - inputLen);
                _inboxLen -= inputLen;
            }

            if (inputLen > 0)
            {
                // Space was freed: release any pump threads parked in Write's
                // backpressure wait.
                Monitor.PulseAll(_sync);
            }
        }

        int kittyApcStarts = -1;
        if (inputLen > 0)
        {
            var span = _scratch.AsSpan(0, inputLen);
            _osc.Feed(span);

            if (DiagnoseKittyProtocol)
            {
                var (apcCount, firstOffset) = ScanForApc(span);
                kittyApcStarts = apcCount;

                // Throttle to once per second for the logger (NullLogger-safe) and
                // to amortize the string allocation for the HUD sample.
                var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(_kittyDiagWarnTs);
                if (_kittyDiagWarnTs == 0 || elapsed.TotalSeconds >= 1.0)
                {
                    _kittyDiagWarnTs = System.Diagnostics.Stopwatch.GetTimestamp();

                    if (apcCount == 0 && inputLen >= 4096)
                    {
                        // No APC starts in a large write: ConPTY may be stripping the header.
                        int n = Math.Min(64, inputLen);
                        string hex = Convert.ToHexString(span[..n]);
                        _kittyDiagApcSample = $"(none) {hex}";
                        _logger.LogWarning(
                            "kitty diag: 0 APC starts in {Bytes}B — ConPTY may strip \\x1b_G. First {N}B: {Hex}",
                            inputLen, n, hex);
                    }
                    else if (apcCount > 0 && firstOffset >= 0)
                    {
                        // APC header present. Sample the bytes right after \x1b_G to see
                        // whether data follows or the sequence ends immediately with ST.
                        int afterHeader = firstOffset + 3; // skip ESC _ G
                        int n = Math.Min(32, span.Length - afterHeader);
                        string hex = n > 0 ? Convert.ToHexString(span[afterHeader..(afterHeader + n)]) : "";
                        _kittyDiagApcSample = hex;
                        _logger.LogWarning(
                            "kitty diag: {Count} APC starts in {Bytes}B; first at +{Offset}, next {N}B: {Hex}",
                            apcCount, inputLen, firstOffset, n, hex);
                    }
                }
            }

            _terminal.VTWrite(span);
            // No _pendingChange here: the engine's dirty tracking decides
            // whether the bytes changed anything visible.
        }

        long t1 = System.Diagnostics.Stopwatch.GetTimestamp();

        if (_replies.Count > 0)
        {
            var reply = _replies.ToArray();
            _replies.Clear();
            PtyReply?.Invoke(reply);
        }

        if (_bellPending)
        {
            _bellPending = false;
            Bell?.Invoke();
        }

        if (_titlePending)
        {
            _titlePending = false;
            TitleChanged?.Invoke(_terminal.Title ?? string.Empty);
        }

        // Synchronized output (DEC 2026): while an app is batching a redraw,
        // keep showing the last complete frame instead of a partial one (this
        // is what eliminates mid-frame tearing for apps that use it). Bounded
        // by a timeout so a stuck mode cannot freeze the terminal.
        if (_terminal.ModeGet(TerminalMode.SynchronizedOutput))
        {
            if (_syncOutputSince == 0)
            {
                _syncOutputSince = System.Diagnostics.Stopwatch.GetTimestamp();
            }

            if (System.Diagnostics.Stopwatch.GetElapsedTime(_syncOutputSince) < SyncOutputTimeout)
            {
                LastFrameStats = new SurfaceFrameStats
                {
                    WriteMs = ElapsedMs(t0, t1),
                    BytesConsumed = inputLen,
                    SyncPaused = true,
                    InboxDropTotal = inboxDropSnap,
                    KittyApcStarts = kittyApcStarts,
                    KittyStorageExists = _kittyDiagStorageExists,
                    KittyTotalPlacements = _kittyDiagTotalPlacements,
                    KittyApcSample = _kittyDiagApcSample,
                };
                return _frame;
            }
            // Overdue: render live until the app finally clears the mode.
        }
        else
        {
            _syncOutputSince = 0;
        }

        _renderState.Update(_terminal);
        long t2 = System.Diagnostics.Stopwatch.GetTimestamp();

        // Placements can only move (and image bytes only change) when the engine mutated:
        // bytes were fed this tick, or an out-of-band mutation (resize / viewport scroll /
        // decode-gate flip) set _pendingChange. A quiet tick skips the whole placement +
        // payload-hash scan — the previous steady-state cost of one visible video placement
        // was a full ~frame-size FNV hash every tick (perf plan P5).
        bool engineMutated = inputLen > 0 || _pendingChange;
        bool changed = PopulateFrame(_pendingChange);
        _pendingChange = false;
        changed |= RefreshCursorAndScrollbar();
        changed |= PopulateImages(engineMutated);
        long t3 = System.Diagnostics.Stopwatch.GetTimestamp();

        if (changed)
        {
            _frame.Generation = ++_generation;
            FrameChanged?.Invoke();
        }

        LastFrameStats = new SurfaceFrameStats
        {
            WriteMs = ElapsedMs(t0, t1),
            UpdateMs = ElapsedMs(t1, t2),
            PopulateMs = ElapsedMs(t2, t3),
            BytesConsumed = inputLen,
            DirtyState = _lastDirtyState,
            ContentChanged = changed,
            InboxDropTotal = inboxDropSnap,
            KittyApcStarts = kittyApcStarts,
            KittyStorageExists = _kittyDiagStorageExists,
            KittyTotalPlacements = _kittyDiagTotalPlacements,
            KittyApcSample = _kittyDiagApcSample,
        };

        return _frame;
    }

    private static double ElapsedMs(long from, long to)
        => System.Diagnostics.Stopwatch.GetElapsedTime(from, to).TotalMilliseconds;

    // Scans for APC kitty sequence starts (ESC _ G = 0x1B 0x5F 0x47).
    // Returns (count, offset of first start, or -1 if none).
    private static (int Count, int FirstOffset) ScanForApc(ReadOnlySpan<byte> span)
    {
        int count = 0;
        int first = -1;
        for (int i = 0; i < span.Length - 2; i++)
        {
            if (span[i] == 0x1B && span[i + 1] == '_' && span[i + 2] == 'G')
            {
                if (first < 0) first = i;
                count++;
            }
        }
        return (count, first);
    }

    private int _lastDirtyState; // 0 = skipped/clean, 1 = partial, 2 = full

    // Grapheme clusters longer than this (in UTF-8 bytes) take a rare
    // heap-allocating slow path; everything realistic fits.
    private const int GraphemeScratchBytes = 256;

    /// <summary>
    /// Rebuilds the frame's cell content from the render state, honoring the
    /// engine's dirty tracking: a clean state is skipped entirely, a partial
    /// state only refreshes dirty rows (clean rows keep their cells from the
    /// previous tick — the engine guarantees row indices are stable unless the
    /// update was Full), and a full state rebuilds everything including colors.
    /// Consumed dirty flags are cleared (the engine never clears them itself).
    /// Returns whether any cell content changed.
    /// </summary>
    private bool PopulateFrame(bool force)
    {
        int cols = _terminal.Cols;
        int rows = _terminal.Rows;
        if (_frame.Cols != cols || _frame.Rows != rows)
        {
            _frame.Resize(cols, rows);
            force = true;
        }

        var dirty = _renderState.Dirty;
        if (!force && dirty == RenderStateDirty.False)
        {
            _lastDirtyState = 0;
            return false;
        }

        bool full = force || dirty == RenderStateDirty.Full;
        _lastDirtyState = full ? 2 : 1;
        if (full)
        {
            // Palette / default-color changes always mark the terminal dirty,
            // which yields a Full state — so colors only need re-reading here.
            RefreshColors();
        }

        var defFg = _frame.Colors.DefaultForeground;
        var defBg = _frame.Colors.DefaultBackground;

        Span<byte> utf8Scratch = stackalloc byte[GraphemeScratchBytes];
        var reader = _renderState.CreateFrameReader();
        try
        {
            int rowIdx = 0;
            while (rowIdx < rows && reader.NextRow())
            {
                bool rowDirty = reader.RowDirty;
                if (rowDirty)
                {
                    reader.ClearRowDirty();
                }

                if (!full && !rowDirty)
                {
                    rowIdx++;
                    continue;
                }

                var dstRow = _frame.RowData[rowIdx];
                dstRow.Version = FrameRow.NewVersion();
                dstRow.WrapContinuation = reader.RowWrapContinuation;
                if (reader.RowSelection is { } sel)
                {
                    dstRow.SelectionStart = sel.StartX;
                    dstRow.SelectionEnd = sel.EndX;
                }
                else
                {
                    dstRow.SelectionStart = -1;
                    dstRow.SelectionEnd = -1;
                }

                bool hasDecorations = false;
                reader.BindRowCells();
                int colIdx = 0;
                while (colIdx < cols && reader.NextCell())
                {
                    FillCell(ref dstRow.Cells[colIdx], reader.Cell, ref reader, utf8Scratch, defFg, defBg, ref hasDecorations);
                    colIdx++;
                }

                for (int c = colIdx; c < cols; c++)
                {
                    ClearCell(ref dstRow.Cells[c], defFg, defBg);
                }

                dstRow.HasDecorations = hasDecorations;
                rowIdx++;
            }

            for (; rowIdx < rows; rowIdx++)
            {
                var dstRow = _frame.RowData[rowIdx];
                dstRow.Version = FrameRow.NewVersion();
                dstRow.SelectionStart = -1;
                dstRow.SelectionEnd = -1;
                dstRow.WrapContinuation = false;
                dstRow.HasDecorations = false;
                for (int c = 0; c < cols; c++)
                {
                    ClearCell(ref dstRow.Cells[c], defFg, defBg);
                }
            }
        }
        finally
        {
            reader.Dispose();
        }

        _renderState.ClearDirty();
        return true;
    }

    private void RefreshColors()
    {
        // This runs on every full rebuild — every tick while output scrolls —
        // so it reads through the allocation-free binding path (the convenience
        // RenderState.Colors getter allocates a fresh palette array per call).
        Span<GhosttyTypes.ColorRgb> palette = stackalloc GhosttyTypes.ColorRgb[256];
        _renderState.ReadColors(palette, out var background, out var foreground, out var cursor, out bool cursorHasValue);

        for (int i = 0; i < 256; i++)
        {
            _frame.Colors.Palette[i] = ToRgba(palette[i]);
        }

        var defFg = ToRgba(foreground);
        var defBg = ToRgba(background);
        _frame.Colors.DefaultForeground = defFg;
        _frame.Colors.DefaultBackground = defBg;
        _frame.Colors.Cursor = cursorHasValue ? ToRgba(cursor) : defFg;
    }

    /// <summary>
    /// Refreshes cursor and scrollbar state every tick (they are cheap and not
    /// covered by row dirty tracking) and reports whether either changed.
    /// </summary>
    private bool RefreshCursorAndScrollbar()
    {
        bool inViewport = _renderState.CursorViewportHasValue;
        var cursor = new CursorState
        {
            X = inViewport ? _renderState.CursorViewportX : 0,
            Y = inViewport ? _renderState.CursorViewportY : 0,
            Visible = _renderState.CursorVisible && inViewport,
            Shape = ToCursorShape(_renderState.CursorStyle),
            Blinking = _renderState.CursorBlinking,
        };

        bool changed =
            cursor.X != _frame.Cursor.X
            || cursor.Y != _frame.Cursor.Y
            || cursor.Visible != _frame.Cursor.Visible
            || cursor.Shape != _frame.Cursor.Shape
            || cursor.Blinking != _frame.Cursor.Blinking;
        _frame.Cursor = cursor;

        var native = _terminal.Scrollbar;
        var scrollbar = new ScrollbarState
        {
            Offset = native.Offset,
            ViewportHeight = native.ViewportHeight,
            ScrollbackHeight = native.ScrollbackHeight,
        };

        changed |= scrollbar.Offset != _frame.Scrollbar.Offset
            || scrollbar.ViewportHeight != _frame.Scrollbar.ViewportHeight
            || scrollbar.ScrollbackHeight != _frame.Scrollbar.ScrollbackHeight;
        _frame.Scrollbar = scrollbar;

        return changed;
    }

    /// <summary>
    /// Enumerates the engine's visible kitty-graphics placements into the frame and
    /// decodes any newly-seen image to RGBA for the frontend to upload. The engine
    /// resolves placement geometry against the live viewport, so this already tracks
    /// scroll/resize. Runs on the tick thread; the engine image/storage handles are
    /// transient, so bytes are copied + decoded immediately. Returns whether the
    /// image state changed (new image, or the visible placement set differs) so a
    /// still image alone doesn't bump the frame generation each tick.
    /// </summary>
    private bool PopulateImages(bool engineMutated)
    {
        // Quiet tick: no bytes were fed and nothing moved the viewport, so neither the
        // placement set nor any image payload can have changed — skip the scan (and with it
        // the per-placement full-payload hash, the steady-state tax of a visible video
        // placement). NewImages is a per-tick hand-off; the host consumed last tick's on the
        // tick that produced them.
        if (!engineMutated)
        {
            if (_frame.NewImages.Length > 0)
            {
                _frame.NewImages = [];
            }

            if (_frame.DroppedImageIds.Length > 0)
            {
                _frame.DroppedImageIds = [];
            }

            return false;
        }

        _kittyCursor ??= new global::Ghostty.Vt.KittyPlacementCursor(_terminal);

        List<ImagePlacement>? placements = null;
        List<TerminalImage>? newImages = null;
        int totalSeen = 0; // for diagnostic: all placements (including filtered-out ones)

        _seenImageIds.Clear();
        bool hasStorage = _kittyCursor.Reset();
        if (hasStorage)
        {
            while (_kittyCursor.MoveNext())
            {
                totalSeen++;

                // Skip null (image handle gone), virtual (Unicode-placeholder, Phase 2),
                // and off-screen placements. Virtual placements have no fixed viewport
                // position and need a separate layout pass that is not yet implemented.
                if (_kittyCursor.Current is not { IsVirtual: false, ViewportVisible: true } p)
                {
                    continue;
                }

                placements ??= new List<ImagePlacement>(4);
                var info = _kittyCursor.GetImage(p.ImageId);
                placements.Add(new ImagePlacement
                {
                    ImageId = (int)p.ImageId,
                    Col = p.ViewportCol,
                    Row = p.ViewportRow,
                    WidthCells = (int)p.GridCols,
                    HeightCells = (int)p.GridRows,
                    PixelWidth = (int)p.PixelWidth,
                    PixelHeight = (int)p.PixelHeight,
                    SrcX = (int)p.SourceX,
                    SrcY = (int)p.SourceY,
                    SrcWidth = (int)p.SourceWidth,
                    SrcHeight = (int)p.SourceHeight,
                    Z = p.Z,
                    OffsetX = (int)p.OffsetX,
                    OffsetY = (int)p.OffsetY,
                    CellPixelWidth = _engineCellPxW,
                    CellPixelHeight = _engineCellPxH,
                    ImageWidth = info is { } i0 ? (int)i0.Width : 0,
                    ImageHeight = info is { } i1 ? (int)i1.Height : 0,
                });

                // Re-decode when the image CONTENT changed under the same id (FNV-1a over
                // the engine's stored payload, no copy — see HashImageData). Apps like
                // terminal-doom and the gatOS screen stream delete + re-transmit the same
                // id every frame; without this the texture freezes on frame 1. The payload
                // LENGTH is deliberately not the signal: raw-format video frames all have
                // identical length, and compressed frames collide. A decode failure still
                // records the hash so we don't re-attempt a broken payload every tick.
                if (!_seenImageIds.Contains(p.ImageId))
                {
                    _seenImageIds.Add(p.ImageId);
                }

                // Non-visible surfaces (background tabs) skip the hash + decode entirely:
                // nothing would upload the pixels. _emittedImageContent stays untouched, so
                // re-enabling the gate re-hashes and decodes on the next scan (see the
                // DecodeKittyImages setter, which forces that scan).
                if (_decodeKittyImages)
                {
                    ulong contentHash = _kittyCursor.HashImageData(p.ImageId) ?? 0;
                    bool hadPrevious = _emittedImageContent.TryGetValue(p.ImageId, out ulong prevHash);
                    if (!hadPrevious || prevHash != contentHash)
                    {
                        if (DecodeImage(p.ImageId, contentHash) is { } img)
                        {
                            newImages ??= new List<TerminalImage>(1);
                            newImages.Add(img);
                        }
                        _emittedImageContent[p.ImageId] = contentHash;
                        if (hadPrevious)
                        {
                            _logger.LogDebug("kitty image {Id} re-transmitted (content changed)", p.ImageId);
                        }
                    }
                }
            }
        }

        if (DiagnoseKittyProtocol)
        {
            // Update HUD fields every tick (cheap). Logger path is a bonus if a real
            // logger is wired up; NullLogger swallows it silently.
            _kittyDiagStorageExists = hasStorage;
            _kittyDiagTotalPlacements = totalSeen;

            var elapsed = System.Diagnostics.Stopwatch.GetElapsedTime(_kittyDiagImgWarnTs);
            if (_kittyDiagImgWarnTs == 0 || elapsed.TotalSeconds >= 1.0)
            {
                _kittyDiagImgWarnTs = System.Diagnostics.Stopwatch.GetTimestamp();
                _logger.LogWarning(
                    "kitty diag img: storage={HasStorage} total={Total} visible={Visible} decoded={New}",
                    hasStorage, totalSeen, placements?.Count ?? 0, newImages?.Count ?? 0);
            }
        }

        // Evict content entries whose image no longer has a visible placement, so an id
        // that is deleted and later re-created is always re-decoded (and the map stays
        // bounded across id churn). A scrolled-off image re-decodes on scroll-back — fine.
        // One the engine no longer stores at all was deleted (a=d with an upper-case target,
        // or a reset): report it, so the frontend frees its texture now rather than letting
        // it age out — an app that streams frames under fresh ids would otherwise hold up to
        // the texture budget in dead images.
        List<int>? dropped = null;
        if (_emittedImageContent.Count > _seenImageIds.Count)
        {
            _staleImageIds.Clear();
            foreach (uint id in _emittedImageContent.Keys)
            {
                if (!_seenImageIds.Contains(id))
                {
                    _staleImageIds.Add(id);
                }
            }

            foreach (uint id in _staleImageIds)
            {
                _emittedImageContent.Remove(id);
                if (_kittyCursor.GetImage(id) is null)
                {
                    (dropped ??= new List<int>(1)).Add((int)id);
                }
            }
        }

        var placementsArr = placements is null ? [] : placements.ToArray();
        var newImagesArr = newImages is null ? [] : newImages.ToArray();

        var droppedArr = dropped is null ? [] : dropped.ToArray();

        bool changed = newImagesArr.Length > 0
            || droppedArr.Length > 0
            || !placementsArr.AsSpan().SequenceEqual(_prevPlacements);

        _frame.ImagePlacements = placementsArr;
        _frame.NewImages = newImagesArr;
        _frame.DroppedImageIds = droppedArr;
        _prevPlacements = placementsArr;
        return changed;
    }

    private TerminalImage? DecodeImage(uint imageId, ulong contentHash)
    {
        if (_kittyCursor!.GetImage(imageId) is not { } meta)
        {
            return null;
        }

        var payloadLength = _kittyCursor.GetImageDataLen(imageId);
        if (payloadLength <= 0 || payloadLength > int.MaxValue)
        {
            return null;
        }

        // Fast path — the video case (raw RGBA, no compression): the stored payload IS the
        // pixel block, so read it from the engine straight into the final buffer. One copy,
        // one allocation per changed frame; the previous copy-then-decode path allocated and
        // copied the ~frame-sized payload twice (2 × 5.2 MB LOH at 1440x900 — perf plan P5).
        if (meta is { Format: KittyImageFormat.Rgba, Compression: KittyImageCompression.None })
        {
            long pixels = (long)meta.Width * meta.Height;
            long needed = pixels * 4;
            if (meta.Width <= 0 || meta.Height <= 0 || pixels > KittyImageDecoder.MaxPixels
                || payloadLength < needed)
            {
                return null;
            }

            var rgba = new byte[needed];
            if (_kittyCursor.ReadImageData(imageId, rgba) != rgba.Length)
            {
                return null;
            }

            return new TerminalImage
            {
                ImageId = (int)imageId,
                ContentVersion = ++_imageVersionCounter,
                ContentHash = contentHash,
                Width = (int)meta.Width,
                Height = (int)meta.Height,
                Rgba = rgba,
            };
        }

        // Slow path (zlib / png / packed layouts): stage the payload in the reused scratch
        // (grown to the largest payload seen) and run the decoder over it.
        var length = (int)payloadLength;
        if (_imagePayloadScratch.Length < length)
        {
            _imagePayloadScratch = new byte[Math.Max(length, _imagePayloadScratch.Length * 2)];
        }

        if (_kittyCursor.ReadImageData(imageId, _imagePayloadScratch.AsSpan(0, length)) != length)
        {
            return null;
        }

        var decoded = KittyImageDecoder.Decode(
            meta.Format, meta.Compression, _imagePayloadScratch, length, (int)meta.Width, (int)meta.Height);
        if (decoded is not { } d)
        {
            _logger.LogDebug(
                "kitty image {Id} decode failed (format {Format}, compression {Compression}, {Bytes} bytes)",
                imageId, meta.Format, meta.Compression, length);
            return null;
        }

        return new TerminalImage
        {
            ImageId = (int)imageId,
            ContentVersion = ++_imageVersionCounter,
            ContentHash = contentHash,
            Width = d.Width,
            Height = d.Height,
            Rgba = d.Rgba,
        };
    }

    private void FillCell(
        ref FrameCell dst,
        in VtRawCell cell,
        ref VtFrameReader reader,
        scoped Span<byte> utf8Scratch,
        RgbaColor defFg,
        RgbaColor defBg,
        ref bool hasDecorations)
    {
        string? grapheme = null;
        if (cell.IsGraphemeCluster)
        {
            int len = reader.ReadCellGraphemeUtf8(utf8Scratch);
            if (len > 0)
            {
                grapheme = _graphemes.FromUtf8(utf8Scratch[..len]);
            }
            else if (len < 0)
            {
                grapheme = ReadOversizedGrapheme(ref reader, -len);
            }
        }
        else
        {
            uint cp = cell.Codepoint;
            if (cp != 0)
            {
                grapheme = _graphemes.FromCodepoint(cp);
            }
        }

        var fg = defFg;
        var bg = cell.ContentTag switch
        {
            VtRawCell.TagBgColorPalette => _frame.Colors.Palette[cell.BgPaletteIndex],
            VtRawCell.TagBgColorRgb => ToRgba(cell.BgRgb),
            _ => defBg,
        };

        var flags = CellFlags.None;
        var underline = UnderlineStyle.None;
        RgbaColor? underlineColor = null;

        if (cell.HasStyling)
        {
            var style = reader.CellStyle;
            fg = ResolveStyleColor(style.FgColor, defFg);
            if (!cell.HasBgContent)
            {
                bg = ResolveStyleColor(style.BgColor, defBg);
            }

            if (style.Bold) flags |= CellFlags.Bold;
            if (style.Italic) flags |= CellFlags.Italic;
            if (style.Faint) flags |= CellFlags.Faint;
            if (style.Blink) flags |= CellFlags.Blink;
            if (style.Strikethrough) flags |= CellFlags.Strikethrough;
            if (style.Invisible) flags |= CellFlags.Invisible;
            if (style.Overline) flags |= CellFlags.Overline;

            underline = (UnderlineStyle)Math.Clamp(style.Underline, 0, 5);

            // RGB and palette underline colors resolve here; None falls back to
            // fg at draw time. (Deliberately not ResolveStyleColor: its fg
            // fallback is the pre-inverse-swap fg, which would change how
            // inverse cells draw their underline.)
            underlineColor = style.UnderlineColor.Tag switch
            {
                StyleColorTag.Rgb => ToRgba(style.UnderlineColor.Rgb),
                StyleColorTag.Palette => _frame.Colors.Palette[style.UnderlineColor.PaletteIndex],
                _ => null,
            };

            // Reverse video: the engine reports logical fg/bg plus an inverse
            // flag; resolve it to final draw colors here (the frontend draws
            // Fg/Bg directly). The Inverse flag is still surfaced as metadata.
            if (style.Inverse)
            {
                flags |= CellFlags.Inverse;
                (fg, bg) = (bg, fg);
            }
        }

        dst.Grapheme = grapheme;
        dst.Fg = fg;
        dst.Bg = bg;
        dst.Flags = flags;
        dst.Underline = underline;
        dst.Width = ToCellWidth(cell.Wide);
        dst.UnderlineColor = underlineColor;

        if (underline != UnderlineStyle.None
            || (flags & (CellFlags.Strikethrough | CellFlags.Overline)) != 0)
        {
            hasDecorations = true;
        }
    }

    private string? ReadOversizedGrapheme(ref VtFrameReader reader, int requiredBytes)
    {
        var buffer = new byte[requiredBytes];
        int len = reader.ReadCellGraphemeUtf8(buffer);
        return len > 0 ? _graphemes.FromUtf8(buffer.AsSpan(0, len)) : null;
    }

    private RgbaColor ResolveStyleColor(in GhosttyTypes.StyleColor color, RgbaColor fallback) => color.Tag switch
    {
        StyleColorTag.Rgb => ToRgba(color.Rgb),
        StyleColorTag.Palette => _frame.Colors.Palette[color.PaletteIndex],
        _ => fallback,
    };

    /// <summary>
    /// Interns grapheme strings so the per-tick frame rebuild allocates nothing
    /// once warmed up. Single tick-thread use (like the rest of the surface).
    /// </summary>
    private sealed class GraphemeCache
    {
        // The tables live for the surface lifetime; a stream that churns unique
        // graphemes (binary noise, randomized emoji) would otherwise grow them
        // without bound. On overflow the tables reset and re-warm — steady-state
        // content re-interns within a frame or two.
        private const int MaxEntries = 64 * 1024;

        private readonly string?[] _ascii = new string?[128];
        private readonly Dictionary<uint, string> _codepoints = new();
        private readonly Dictionary<string, string> _clusters = new();
        private readonly Dictionary<string, string>.AlternateLookup<ReadOnlySpan<char>> _clusterLookup;

        public GraphemeCache()
        {
            _clusterLookup = _clusters.GetAlternateLookup<ReadOnlySpan<char>>();
        }

        public string FromCodepoint(uint cp)
        {
            if (cp < 128)
            {
                return _ascii[cp] ??= ((char)cp).ToString();
            }

            if (!_codepoints.TryGetValue(cp, out var s))
            {
                ResetIfFull();
                s = cp <= 0xFFFF ? ((char)cp).ToString() : char.ConvertFromUtf32((int)cp);
                _codepoints[cp] = s;
            }

            return s;
        }

        public string FromUtf8(ReadOnlySpan<byte> utf8)
        {
            // UTF-16 unit count never exceeds the UTF-8 byte count.
            Span<char> chars = utf8.Length <= GraphemeScratchBytes
                ? stackalloc char[utf8.Length]
                : new char[utf8.Length];
            int n = System.Text.Encoding.UTF8.GetChars(utf8, chars);
            var span = chars[..n];

            if (_clusterLookup.TryGetValue(span, out var s))
            {
                return s;
            }

            ResetIfFull();
            s = new string(span);
            _clusters[s] = s;
            return s;
        }

        private void ResetIfFull()
        {
            if (_codepoints.Count + _clusters.Count >= MaxEntries)
            {
                _codepoints.Clear();
                _clusters.Clear();
            }
        }
    }

    private static void ClearCell(ref FrameCell dst, RgbaColor defFg, RgbaColor defBg)
    {
        dst.Grapheme = null;
        dst.Fg = defFg;
        dst.Bg = defBg;
        dst.Flags = CellFlags.None;
        dst.Underline = UnderlineStyle.None;
        dst.Width = CellWidth.Narrow;
        dst.UnderlineColor = null;
    }

    private static RgbaColor ToRgba(GhosttyTypes.ColorRgb c) => new(c.R, c.G, c.B);

    private static GhosttyTypes.ColorRgb ToColorRgb(RgbaColor c) => new() { R = c.R, G = c.G, B = c.B };

    private static CellWidth ToCellWidth(CellWide wide) => wide switch
    {
        CellWide.Wide => CellWidth.Wide,
        CellWide.Narrow => CellWidth.Narrow,
        _ => CellWidth.Spacer, // SpacerTail / SpacerHead
    };

    private static CursorShape ToCursorShape(CursorVisualStyle style) => style switch
    {
        CursorVisualStyle.Bar => CursorShape.Bar,
        CursorVisualStyle.Block => CursorShape.Block,
        CursorVisualStyle.Underline => CursorShape.Underline,
        CursorVisualStyle.BlockHollow => CursorShape.BlockHollow,
        _ => CursorShape.Block,
    };

    private static CursorVisualStyle ToVisualStyle(CursorShape shape) => shape switch
    {
        CursorShape.Bar => CursorVisualStyle.Bar,
        CursorShape.Block => CursorVisualStyle.Block,
        CursorShape.Underline => CursorVisualStyle.Underline,
        CursorShape.BlockHollow => CursorVisualStyle.BlockHollow,
        _ => CursorVisualStyle.Block,
    };

    // Map the renderer-neutral button to libghostty's GhosttyMouseButton enum
    // (UNKNOWN=0, LEFT=1, RIGHT=2, MIDDLE=3, FOUR=4 = scroll-up, FIVE=5 = scroll-down).
    // A negative value clears the button on the native event. NOTE: the neutral
    // ordering differs (Left=0/Middle=1/Right=2), so a straight cast is wrong.
    private static int ToNativeButton(MouseButton button) => button switch
    {
        MouseButton.Left => 1,
        MouseButton.Right => 2,
        MouseButton.Middle => 3,
        MouseButton.ScrollUp => 4,
        MouseButton.ScrollDown => 5,
        _ => -1,
    };

    private void EnsureInboxCapacity(int required)
    {
        if (_inbox.Length >= required)
        {
            return;
        }

        // long arithmetic: int doubling overflows past 1 GB. Capacity is also
        // clamped to the inbox cap, which Write guarantees `required` respects.
        long newSize = _inbox.Length * 2L;
        while (newSize < required)
        {
            newSize *= 2;
        }

        Array.Resize(ref _inbox, (int)Math.Min(newSize, MaxInboxBytes));
    }

    private void ThrowIfDisposed() => ObjectDisposedException.ThrowIf(_disposed, this);

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        // Release any pump thread parked in Write's backpressure wait (it
        // re-checks _disposed and returns without touching the dying surface).
        lock (_sync)
        {
            Monitor.PulseAll(_sync);
        }

        _selectionAnchor?.Dispose();
        _kittyCursor?.Dispose();
        _mouseEvent.Dispose();
        _keyEncoder.Dispose();
        _mouseEncoder.Dispose();
        _renderState.Dispose();
        _terminal.Dispose();
    }
}
