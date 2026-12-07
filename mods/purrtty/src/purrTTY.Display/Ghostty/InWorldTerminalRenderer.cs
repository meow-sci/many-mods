using Brutal.ImGuiApi;
using Brutal.Numerics;
using Brutal.VulkanApi;
using purrTTY.Core.Terminal;
using purrTTY.Display.Configuration;
using purrTTY.Display.Controllers;
using purrTTY.Display.Diagnostics;
using purrTTY.Display.Rendering;
using purrTTY.Display.Theming;
using purrTTY.Logging;
using PurrTTY.Terminal.Input;
using TerminalKit.Brutal;
using TerminalKit.Model;
using TerminalKit.Text.Fonts;
using TerminalKit.Text.Grid;
using PurrTTY.Terminal.Pty.InGame;
using PurrTTY.Terminal.Sessions;
using TerminalTheme = PurrTTY.Terminal.TerminalTheme;

namespace purrTTY.Display.Ghostty;

/// <summary>
/// The content half of an in-world terminal: a <b>dedicated</b> shell session (its own
/// <see cref="SessionManager"/>, ticked here), drawn straight into the game's scene pass as a
/// TerminalKit world grid. There is no off-screen texture and no ImGui pass: glyph outlines are
/// evaluated per pixel on the GPU (hb-gpu), so the panel stays crisp at any distance and angle, and
/// the grid is only re-built for rows that changed.
///
/// <para>
/// The in-world instance owns the placement (its quad's model matrix) and calls
/// <see cref="Tick"/> once per game frame with the record's fixed grid size, then
/// <see cref="RecordDraw"/> from the scene pass. Threading: the single game/render thread.
/// </para>
/// <para>
/// <b>PTY view mode</b> (the constructor taking a PTY number): the panel owns no session; it is one
/// view of an in-game PTY (<see cref="GamePtyHub"/>), drawing the PTY's shared frame at the PTY's
/// size, letterboxed into the panel, and sending keys and clicks to the program with its view tag.
/// Clicks map to cells at the PTY's canonical cell size, so every view reports the same cell. A
/// small badge ("no program", "stalled") is drawn over the top-right corner when the PTY has no
/// live program.
/// </para>
/// </summary>
public sealed class InWorldTerminalRenderer : IDisposable
{
    private readonly TerminalWindowSettings _settings;
    private readonly SessionManager? _sessions;

    // PTY view mode: the PTY's number (0 = own shell), this view's tag, its identity in the PTY's
    // view list and the session it is attached to now (re-resolved each tick: a PTY can be
    // removed and created again).
    private readonly int _ptyId;
    private readonly int _viewTag;
    private readonly object _viewKey = new();
    private GamePtySession? _pty;
    private readonly TerminalGridView? _badge;
    private string? _badgeText;
    private TerminalTheme _engineTheme;
    private RgbaColor _selectionColor;

    // Why the shell could not start, shown on the panel instead of a blank quad. Written from the
    // session-creation pool thread.
    private volatile string? _sessionStartError;

    private readonly TerminalGridView? _grid;
    private FontSetOptions? _fontOptions;
    private string? _fontFamilyKey;
    private float _fontSizeKey;
    private int _cellWidth = 8;
    private int _cellHeight = 16;

    // App-mouse: per-button press gating and last-cell tracking, mirroring TerminalWindow.
    private int _appMouseCol = -1;
    private int _appMouseRow = -1;
    private readonly bool[] _appMousePressSent = new bool[3];

    private readonly ProcessLaunchOptions? _launch;
    private bool _disposed;

    public InWorldTerminalRenderer(
        ThemeConfiguration config, ThemeCatalog catalog,
        ProcessLaunchOptions? launch = null, string? themeName = null)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(catalog);

        _launch = launch;
        _settings = BuildSettings(config, catalog, themeName);
        _engineTheme = _settings.Colors.ToEngineTheme();
        _selectionColor = _settings.Colors.SelectionBackground.WithAlpha(0xAA);
        _grid = TerminalGridView.Create(GridSurface.World);

        // A dedicated session manager with one shell. Pass the controller's already-loaded
        // ThemeConfiguration so the default launch options (grid dims, prompt env) match the rest of
        // the mod; the per-instance shell override (if any) is supplied to CreateSessionAsync.
        _sessions = GhosttySessionManagerFactory.CreateSessionManager(config);
        // Pre-publication hook: theme/cursor are pushed before the session becomes visible to the
        // tick thread, so the native calls can never race BuildFrame (sessions are created on pool
        // threads).
        _sessions.SessionConfigurator = WireSession;

        StartDefaultSession();
    }

    /// <summary>A panel viewing in-game <c>PTY[<paramref name="ptyId"/>]</c> (see the class remarks).</summary>
    public InWorldTerminalRenderer(
        ThemeConfiguration config, ThemeCatalog catalog, int ptyId, int viewTag, string? themeName = null)
    {
        ArgumentNullException.ThrowIfNull(config);
        ArgumentNullException.ThrowIfNull(catalog);
        ArgumentOutOfRangeException.ThrowIfLessThan(ptyId, 1);

        _ptyId = ptyId;
        _viewTag = viewTag;
        _settings = BuildSettings(config, catalog, themeName);
        _engineTheme = _settings.Colors.ToEngineTheme();
        _selectionColor = _settings.Colors.SelectionBackground.WithAlpha(0xAA);
        _grid = TerminalGridView.Create(GridSurface.World);
        _badge = TerminalGridView.Create(GridSurface.World);
    }

    /// <summary>The PTY this panel views, or 0 for a panel with its own shell.</summary>
    public int PtyId => _ptyId;

    /// <summary>The PTY session this panel is a view of now (PTY view mode), or null.</summary>
    public GamePtySession? PtySession => _pty;

    /// <summary>The dedicated shell session (null until it has started).</summary>
    public TerminalSession? ActiveSession => _sessions is null ? _pty?.Session : _sessions.ActiveSession;

    /// <summary>
    /// True once the shell was launched with <c>CloseOnExit</c>, its process exited and
    /// the session was closed. The in-world manager retires the instance (normal
    /// deferred GPU teardown) when it sees this. Main thread.
    /// </summary>
    public bool SessionEnded { get; private set; }

    /// <summary>
    ///     Whether the in-world terminal currently has input focus. Drives the cursor style (solid
    ///     block when focused, steady hollow box when not). Set by the in-world manager each frame.
    /// </summary>
    public bool HasFocus { get; set; }

    /// <summary>The grid's size in its own pixels (cells times the cell size); 0 before the first tick.</summary>
    public float GridPixelWidth => _grid?.Geometry.Width ?? 0f;

    /// <summary>The grid's height in its own pixels.</summary>
    public float GridPixelHeight => _grid?.Geometry.Height ?? 0f;

    /// <summary>How the grid sits on the panel (kept proportions, centred), as of the last <see cref="Tick"/>.</summary>
    public PanelFit Fit { get; private set; } = PanelFit.Full;

    /// <summary>
    ///     Per game frame: resizes the session to <paramref name="cols"/> x <paramref name="rows"/>,
    ///     ticks its surface (drains the PTY inbox, gotcha 18) and re-builds the rows that changed.
    ///     Before the shell has started (or when it failed) the grid shows that status instead.
    /// </summary>
    /// <param name="cols">Grid columns (fixed: never derived from the panel or the camera).</param>
    /// <param name="rows">Grid rows.</param>
    /// <param name="panelWidth">The panel's width (metres); with <paramref name="panelHeight"/> it decides the <see cref="Fit"/>.</param>
    /// <param name="panelHeight">The panel's height (metres).</param>
    public void Tick(int cols, int rows, float panelWidth, float panelHeight)
    {
        if (_disposed || SessionEnded)
        {
            return;
        }

        if (_sessions is null)
        {
            TickPtyView(panelWidth, panelHeight);
            return;
        }

        // A CloseOnExit shell whose process exited is closed here. The instance is then retired by
        // the in-world manager through its normal deferred-teardown path; until then nothing
        // re-renders, so the quad keeps the last texture.
        var closed = _sessions.CloseExitedSessions();
        if (SessionExitPolicy.ShouldRetireHost(closed.Count, _sessions.SessionCount))
        {
            SessionEnded = true;
            return;
        }

        cols = Math.Max(1, cols);
        rows = Math.Max(1, rows);
        var options = UpdateFontMetrics();
        var fit = PanelFit.Compute(cols * _cellWidth, rows * _cellHeight, panelWidth, panelHeight);
        Fit = fit;
        var style = new GridStyle
        {
            // The fill covers the bars beside a letterboxed grid too.
            FillPaddingX = fit.PaddingX,
            FillPaddingY = fit.PaddingY,
            ForegroundOpacity = _settings.ForegroundOpacity,
            BackgroundOpacity = _settings.CellBackgroundOpacity,
            FillBackground = true,
            FillOpacity = _settings.BackgroundOpacity,
            SelectionColor = _selectionColor,
            CursorBlinkOn = true,
            Focused = HasFocus,
            LinearCorrect = true,
        };

        var session = _sessions.ActiveSession;
        if (session == null)
        {
            // Still starting (CreateSessionAsync runs on a pool thread) or failed.
            string message = _sessionStartError is { } err
                ? $"Failed to start shell session: {err}"
                : "Starting shell session...";
            using var status = GameProfiler.Cpu(CpuRow.Text);
            _grid?.BuildStatus(message, cols, rows, _settings.Colors.Foreground, _settings.Colors.Background, options, style);
            return;
        }

        if (cols != session.Surface.Cols || rows != session.Surface.Rows)
        {
            // Never throws for an exited process (the PTY part is then a no-op), so a resize no
            // longer retires a dead in-world terminal via MarkFailed.
            session.Resize(cols, rows, _cellWidth, _cellHeight);
            _sessions.UpdateLastKnownTerminalDimensions(cols, rows);
        }

        // The engine's mouse encoder divides pixels by these integer cell metrics; the synthesized
        // positions in ProcessMouse use the same ones.
        session.Surface.SetMouseGeometry(cols * _cellWidth, rows * _cellHeight, _cellWidth, _cellHeight);

        // Kitty images are drawn in the world too (mipmapped textures, so they stay clean at any distance).
        session.Surface.DecodeKittyImages = true;
        TerminalFrame frame;
        using (GameProfiler.Cpu(CpuRow.Vt))
        {
            frame = session.Surface.BuildFrame();
        }

        using var text = GameProfiler.Cpu(CpuRow.Text);
        _grid?.Build(session.Surface, frame, options, style);
    }

    private GridStyle Style(in PanelFit fit) => new()
    {
        // The fill covers the bars beside a letterboxed grid too.
        FillPaddingX = fit.PaddingX,
        FillPaddingY = fit.PaddingY,
        ForegroundOpacity = _settings.ForegroundOpacity,
        BackgroundOpacity = _settings.CellBackgroundOpacity,
        FillBackground = true,
        FillOpacity = _settings.BackgroundOpacity,
        SelectionColor = _selectionColor,
        CursorBlinkOn = true,
        Focused = HasFocus,
        LinearCorrect = true,
    };

    // PTY view mode: follow the PTY (attach to its session, detach from a removed one), publish
    // this view's focus, and build the shared frame at the PTY's size plus the badge.
    private void TickPtyView(float panelWidth, float panelHeight)
    {
        var options = UpdateFontMetrics();
        var session = GamePtyHub.Shared?.Get(_ptyId);
        if (!ReferenceEquals(session, _pty))
        {
            _pty?.Detach(_viewKey);
            _pty = session;
            _pty?.Attach(_viewKey);
            Array.Clear(_appMousePressSent);
        }

        if (session is null)
        {
            const int cols = 40, rows = 4;
            var statusFit = PanelFit.Compute(cols * _cellWidth, rows * _cellHeight, panelWidth, panelHeight);
            Fit = statusFit;
            _grid?.BuildStatus($"PTY[{_ptyId}] does not exist. Create it with: purr pty new {_ptyId}",
                cols, rows, _settings.Colors.Foreground, _settings.Colors.Background, options, Style(statusFit));
            _badgeText = null;
            return;
        }

        session.SetFocus(_viewKey, HasFocus);
        session.Surface.DecodeKittyImages = true;
        var frame = session.Frame;
        var fit = PanelFit.Compute(frame.Cols * _cellWidth, frame.Rows * _cellHeight, panelWidth, panelHeight);
        Fit = fit;
        using (GameProfiler.Cpu(CpuRow.Text))
        {
            _grid?.Build(session.Surface, frame, options, Style(fit));
        }

        _badgeText = session.Badge;
        if (_badgeText is { } badge && _badge is { } badgeGrid)
        {
            // Inverse colours so the badge reads over any picture; one row, a column of margin each side.
            badgeGrid.BuildStatus(badge, badge.Length + 2, 1, _settings.Colors.Background, _settings.Colors.Foreground,
                options, Style(PanelFit.Full) with { FillOpacity = 1f, Focused = false }, marginRows: 0);
        }
    }

    /// <summary>
    ///     Records the grid into the scene pass (inside its rendering scope, viewport and scissor
    ///     set). <paramref name="gridToClip"/> maps grid pixels (top-left origin, y down) to clip space.
    /// </summary>
    public bool RecordDraw(CommandBuffer commandBuffer, in GridDrawTarget target, in float4x4 gridToClip, float brightness)
    {
        if (_disposed || _grid == null || !_grid.RecordWorld(commandBuffer, target, gridToClip, brightness))
        {
            return false;
        }

        // The PTY badge over the grid's top-right corner (grids do not write depth, so it lands on
        // top of the coplanar picture).
        if (_badgeText != null && _badge != null && _badge.Geometry.Width > 0f)
        {
            float x = Math.Max(0f, _grid.Geometry.Width - _badge.Geometry.Width);
            float4x4 badgeToClip = float4x4.CreateTranslation(new float3(x, 0f, 0f)) * gridToClip;
            _badge.RecordWorld(commandBuffer, target, badgeToClip, brightness);
        }

        return true;
    }

    private FontSetOptions UpdateFontMetrics()
    {
        if (_fontOptions != null && _fontFamilyKey == _settings.FontFamily && _fontSizeKey == _settings.FontSize)
        {
            return _fontOptions;
        }

        // The world grid's pixel size only sets the layout's proportions (cell size, line widths):
        // outlines scale continuously, so the configured font size is used as is.
        var options = TerminalText.Options(_settings.FontFamily, _settings.FontSize);
        (_cellWidth, _cellHeight) = TerminalGridView.CellSize(options);
        _fontOptions = options;
        _fontFamilyKey = _settings.FontFamily;
        _fontSizeKey = _settings.FontSize;
        return options;
    }

    private void StartDefaultSession()
    {
        // Launch the configured default shell. Mirrors the controller's
        // fire-and-forget start on a pool thread, recording any failure so the
        // texture can show it instead of staying blank.
        _ = Task.Run(async () =>
        {
            try
            {
                await _sessions!.CreateSessionAsync(null, _launch);
            }
            catch (Exception ex)
            {
                _sessionStartError = ex.Message;
                ModLog.Log.Debug($"InWorldTerminalRenderer: failed to start session: {ex.Message}");
            }
        });
    }

    private void WireSession(TerminalSession session)
    {
        session.Surface.SetTheme(_engineTheme);
        session.Surface.SetCursorStyle(_settings.CursorStyle, _settings.CursorBlink);
    }

    /// <summary>
    ///     Re-applies a complete theme bundle (colors + font + opacity + cursor) to
    ///     this live in-world terminal: rebuilds the engine palette and pushes it to
    ///     the session. The grid keeps its cols x rows (the instance's TrySetGridSize
    ///     changes those); a font change only changes the glyphs' proportions. Tick thread.
    /// </summary>
    public void ApplyTheme(ThemeDefinition theme)
    {
        if (_disposed)
        {
            return;
        }

        _settings.ThemeName = theme.Name;
        _settings.Colors = theme.Colors.Clone();
        _settings.ApplyThemeOverrides(theme);
        _engineTheme = _settings.Colors.ToEngineTheme();
        _selectionColor = _settings.Colors.SelectionBackground.WithAlpha(0xAA);

        // A PTY panel themes the PTY's shared screen: every view of it follows.
        var session = ActiveSession;
        session?.Surface.SetTheme(_engineTheme);
        session?.Surface.SetCursorStyle(_settings.CursorStyle, _settings.CursorBlink);
    }

    /// <summary>Live in-world background opacity (0..1) — drives the quad's see-through.</summary>
    public float BackgroundOpacity => _settings.BackgroundOpacity;

    /// <summary>Live in-world foreground (text) opacity (0..1).</summary>
    public float ForegroundOpacity => _settings.ForegroundOpacity;

    /// <summary>Live in-world cell-background opacity (0..1).</summary>
    public float CellBackgroundOpacity => _settings.CellBackgroundOpacity;

    /// <summary>
    ///     Sets the three live opacities (each clamped 0..1): the panel fill, text and cell
    ///     backgrounds. The next tick reflects them. Session-only (not persisted). Tick thread.
    /// </summary>
    public void SetOpacities(float background, float foreground, float cellBackground)
    {
        if (_disposed)
        {
            return;
        }

        _settings.BackgroundOpacity = Math.Clamp(background, 0f, 1f);
        _settings.ForegroundOpacity = Math.Clamp(foreground, 0f, 1f);
        _settings.CellBackgroundOpacity = Math.Clamp(cellBackground, 0f, 1f);
    }

    /// <summary>
    ///     The cell size in grid pixels an in-world terminal with <paramref name="themeName"/> will use
    ///     (the font comes from the configuration or a saved theme). Rasterizes nothing.
    /// </summary>
    public static (int Width, int Height) CellSizeFor(ThemeConfiguration config, ThemeCatalog catalog, string? themeName)
    {
        var settings = BuildSettings(config, catalog, themeName);
        return TerminalGridView.CellSize(TerminalText.Options(settings.FontFamily, settings.FontSize));
    }

    /// <summary>
    ///     The display settings (theme colours, font, opacities, cursor) a terminal configured with
    ///     <paramref name="themeName"/> uses: the named theme, else the selected one, else the default,
    ///     with a saved theme's display overrides applied.
    /// </summary>
    public static TerminalWindowSettings BuildSettings(ThemeConfiguration config, ThemeCatalog catalog, string? themeName = null)
    {
        var theme = catalog.Find(themeName) ?? catalog.Find(config.SelectedThemeName) ?? catalog.Default;
        var settings = new TerminalWindowSettings
        {
            ThemeName = theme.Name,
            Colors = theme.Colors.Clone(),
            FontFamily = config.FontFamily ?? "Hack",
            FontSize = Math.Clamp(config.FontSize ?? 32f, LayoutConstants.MIN_FONT_SIZE, LayoutConstants.MAX_FONT_SIZE),
            BackgroundOpacity = Math.Clamp(config.BackgroundOpacity, 0f, 1f),
            ForegroundOpacity = Math.Clamp(config.ForegroundOpacity, 0f, 1f),
            CellBackgroundOpacity = Math.Clamp(config.CellBackgroundOpacity, 0f, 1f),
            CursorStyle = config.CursorStyle,
            CursorBlink = config.CursorBlink,
        };

        // A user-saved theme may carry display settings (font/opacity/cursor) that
        // override the loose defaults; bundled themes are colors-only.
        settings.ApplyThemeOverrides(theme);
        return settings;
    }

    /// <summary>
    ///     Maps an in-world quad hit (texture UV, or null when the cursor is off the
    ///     quad) to a terminal cell and forwards app-mouse events (press / release /
    ///     drag-motion / wheel) to the dedicated shell — so in-world TUIs (vim,
    ///     htop, ...) respond to clicks. No-op unless the app requested mouse
    ///     tracking. Mirrors <see cref="TerminalWindow"/>'s app-mouse gating. Call on
    ///     the main thread (the in-world manager calls it from <c>OnAfterGui</c>).
    /// </summary>
    public void ProcessMouse(float2? hitUv, ImGuiIOPtr io)
    {
        if (_disposed)
        {
            return;
        }

        var session = ActiveSession;
        // Only when the app requests mouse tracking; otherwise clicks just focus.
        if (session == null || !session.Surface.IsMouseTrackingEnabled)
        {
            return;
        }

        int cols = session.Surface.Cols;
        int rows = session.Surface.Rows;
        if (cols <= 0 || rows <= 0)
        {
            return;
        }

        // A PTY's emulator maps pixels to cells at the canonical cell size, the same for every view.
        int cellW = _pty != null ? GamePtySession.CellWidth : _cellWidth;
        int cellH = _pty != null ? GamePtySession.CellHeight : _cellHeight;

        bool over = hitUv.HasValue;
        int col = _appMouseCol < 0 ? 0 : _appMouseCol;
        int row = _appMouseRow < 0 ? 0 : _appMouseRow;
        if (hitUv is { } uvHit)
        {
            // The panel UV maps into the (letterboxed) grid; on a bar the pointer is not over a cell.
            if (Fit.TryPanelToGrid(uvHit.X, uvHit.Y, out float gridU, out float gridV))
            {
                col = Math.Clamp((int)(gridU * cols), 0, cols - 1);
                row = Math.Clamp((int)(gridV * rows), 0, rows - 1);
            }
            else
            {
                over = false;
            }
        }

        bool cellChanged = col != _appMouseCol || row != _appMouseRow;
        _appMouseCol = col;
        _appMouseRow = row;

        var mods = TerminalInputEncoder.ReadModifiers(io);
        // Synthesize the cell-center in INTEGER metrics so the engine's integer
        // pixel→cell division recovers the same cell (gotcha 11).
        var pos = new float2(col * cellW + cellW * 0.5f, row * cellH + cellH * 0.5f);

        // Press is gated on being over the quad; release fires ungated (but only
        // when the matching press was forwarded), mirroring TerminalWindow.
        if (over && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
        {
            _appMousePressSent[(int)MouseButton.Left] = true;
            EncodeMouseAndSend(MouseAction.Press, MouseButton.Left, mods, pos);
        }
        else if (_appMousePressSent[(int)MouseButton.Left] && ImGui.IsMouseReleased(ImGuiMouseButton.Left))
        {
            _appMousePressSent[(int)MouseButton.Left] = false;
            EncodeMouseAndSend(MouseAction.Release, MouseButton.Left, mods, pos);
        }
        else if (over && ImGui.IsMouseClicked(ImGuiMouseButton.Right))
        {
            _appMousePressSent[(int)MouseButton.Right] = true;
            EncodeMouseAndSend(MouseAction.Press, MouseButton.Right, mods, pos);
        }
        else if (_appMousePressSent[(int)MouseButton.Right] && ImGui.IsMouseReleased(ImGuiMouseButton.Right))
        {
            _appMousePressSent[(int)MouseButton.Right] = false;
            EncodeMouseAndSend(MouseAction.Release, MouseButton.Right, mods, pos);
        }
        else if (over && ImGui.IsMouseClicked(ImGuiMouseButton.Middle))
        {
            _appMousePressSent[(int)MouseButton.Middle] = true;
            EncodeMouseAndSend(MouseAction.Press, MouseButton.Middle, mods, pos);
        }
        else if (_appMousePressSent[(int)MouseButton.Middle] && ImGui.IsMouseReleased(ImGuiMouseButton.Middle))
        {
            _appMousePressSent[(int)MouseButton.Middle] = false;
            EncodeMouseAndSend(MouseAction.Release, MouseButton.Middle, mods, pos);
        }
        else if (cellChanged)
        {
            // Drag / hover motion: the engine's encoder is mode-aware, so just offer
            // each cell crossing (a held button = drag, over-quad = any-event hover).
            var held = HeldMouseButton();
            if (held != MouseButton.None || over)
            {
                EncodeMouseAndSend(MouseAction.Motion, held, mods, pos);
            }
        }

        // Wheel reports as scroll-button presses, one per notch.
        if (over && io.MouseWheel != 0f)
        {
            var button = io.MouseWheel > 0f ? MouseButton.ScrollUp : MouseButton.ScrollDown;
            int notches = Math.Clamp((int)Math.Round(Math.Abs(io.MouseWheel)), 1, 10);
            for (int i = 0; i < notches; i++)
            {
                EncodeMouseAndSend(MouseAction.Press, button, mods, pos);
            }
        }
    }

    private static MouseButton HeldMouseButton()
    {
        if (ImGui.IsMouseDown(ImGuiMouseButton.Left)) return MouseButton.Left;
        if (ImGui.IsMouseDown(ImGuiMouseButton.Middle)) return MouseButton.Middle;
        if (ImGui.IsMouseDown(ImGuiMouseButton.Right)) return MouseButton.Right;
        return MouseButton.None;
    }

    private void EncodeMouseAndSend(MouseAction action, MouseButton button, KeyModifiers mods, float2 pos)
    {
        var session = ActiveSession;
        if (session == null)
        {
            return;
        }

        var ev = new TerminalMouseEvent
        {
            Action = action,
            Button = button,
            Modifiers = mods,
            X = pos.X,
            Y = pos.Y,
        };
        Span<byte> buf = stackalloc byte[64];
        int n = session.Surface.EncodeMouse(ev, buf);
        if (n <= 0)
        {
            return;
        }

        if (_pty != null)
        {
            _pty.SendInput(buf[..n], _viewTag);
        }
        else
        {
            session.SendInput(buf[..n]);
        }
    }

    /// <summary>
    ///     Sends this frame's keys to the panel's session (its shell, or the PTY with this view's
    ///     tag). The in-world manager calls it for the focused panel. Main thread.
    /// </summary>
    public void ProcessKeyboard(ImGuiIOPtr io)
    {
        if (_disposed || ActiveSession is not { } session)
        {
            return;
        }

        if (_pty is { } pty)
        {
            using var scope = pty.BeginInput(_viewTag);
            TerminalInputEncoder.ProcessKeyboard(session, io);
            return;
        }

        TerminalInputEncoder.ProcessKeyboard(session, io);
    }

    public void Dispose() => Dispose(freeGpu: true);

    /// <summary>
    ///     Disposes the renderer. The grid's GPU buffers are retired to the shared renderer, which
    ///     frees them once no frame uses them (never with <paramref name="freeGpu"/> false: game
    ///     shutdown, where the device is already gone). The shell session (device-free) is closed
    ///     either way.
    /// </summary>
    public void Dispose(bool freeGpu)
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        if (freeGpu)
        {
            _grid?.Dispose();
            _badge?.Dispose();
        }

        // A PTY view only lets go: the PTY and its screen are the hub's.
        _pty?.Detach(_viewKey);
        _pty = null;

        // Disposes the session manager: closes the shell + its native surface.
        // Must run on the tick thread (the in-world manager disposes on Unload).
        _sessions?.Dispose();
    }
}
