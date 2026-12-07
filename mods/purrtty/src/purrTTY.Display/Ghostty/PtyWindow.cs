using Brutal.ImGuiApi;
using Brutal.Numerics;
using purrTTY.Display.Configuration;
using purrTTY.Display.Diagnostics;
using purrTTY.Display.Rendering;
using purrTTY.Display.Theming;
using PurrTTY.Terminal.Input;
using PurrTTY.Terminal.Pty.InGame;
using TerminalKit.Text.Fonts;
using TerminalKit.Text.Grid;

namespace purrTTY.Display.Ghostty;

/// <summary>
/// A 2D ImGui window viewing an in-game PTY: one of the PTY's views, like an in-world panel. It
/// draws the PTY's shared frame at the font's natural size, centred in the window (the window can
/// be any size: the PTY's size is the PTY's, so a larger window letterboxes and a smaller one
/// crops), draws the "no program" / "stalled" badge, and while focused sends keys and clicks to the
/// program tagged with its view tag. Clicks map to cells with the font's cell size and are reported
/// at the PTY's canonical cell size, so every view reports the same cell.
/// </summary>
/// <remarks>
/// The open windows are kept here (<see cref="RenderAll"/> once per ImGui frame from the mod's GUI
/// pass); <see cref="IsAnyFocused"/> joins the game-key gate. Main thread only.
/// </remarks>
public sealed class PtyWindow : IDisposable
{
    private static readonly List<PtyWindow> s_windows = new();
    private static bool s_anyFocused;

    private readonly TerminalWindowSettings _settings;
    private readonly string _title;
    private readonly int[] _pressSent = new int[3];
    private TerminalGridView? _grid;
    private GamePtySession? _pty;
    private FontSetOptions? _fontOptions;
    private float _fontScale;
    private float _cellWidth = 8f, _cellHeight = 16f;
    private int _mouseCol = -1, _mouseRow = -1;
    private bool _open = true;
    private bool _focusRequested = true;
    private bool _sized;
    private bool _disposed;

    private PtyWindow(int ptyId, int viewTag, TerminalWindowSettings settings)
    {
        PtyId = ptyId;
        ViewTag = viewTag;
        _settings = settings;
        _title = $"PTY[{ptyId}]###purrtty_pty_window_{ptyId}";
    }

    /// <summary>True while a PTY window holds the keyboard (part of the game-key gate).</summary>
    public static bool IsAnyFocused => s_anyFocused;

    /// <summary>The open PTY windows.</summary>
    public static IReadOnlyList<PtyWindow> Windows => s_windows;

    /// <summary>The PTY this window views.</summary>
    public int PtyId { get; }

    /// <summary>The view tag its input carries.</summary>
    public int ViewTag { get; }

    /// <summary>True while it holds ImGui focus.</summary>
    public bool HasFocus { get; private set; }

    /// <summary>Where the grid was drawn in the last frame (ImGui screen units).</summary>
    public float2 GridOrigin { get; private set; }

    /// <summary>The cell size the grid is drawn at (ImGui units).</summary>
    public float2 CellSize => new(_cellWidth, _cellHeight);

    /// <summary>Gives the window focus from the next frame (as clicking it does).</summary>
    public void RequestFocus() => _focusRequested = true;

    /// <summary>
    /// Opens a window on <c>PTY[<paramref name="ptyId"/>]</c>, or brings the open one forward.
    /// The theme is the configured one.
    /// </summary>
    public static PtyWindow Open(int ptyId, int viewTag, ThemeConfiguration config, ThemeCatalog catalog)
    {
        foreach (PtyWindow window in s_windows)
        {
            if (window.PtyId == ptyId)
            {
                window._focusRequested = true;
                return window;
            }
        }

        var created = new PtyWindow(ptyId, viewTag, InWorldTerminalRenderer.BuildSettings(config, catalog));
        s_windows.Add(created);
        return created;
    }

    /// <summary>Closes the window on <c>PTY[<paramref name="ptyId"/>]</c>; false when there is none.</summary>
    public static bool Close(int ptyId)
    {
        for (int i = 0; i < s_windows.Count; i++)
        {
            if (s_windows[i].PtyId == ptyId)
            {
                s_windows[i].Dispose();
                s_windows.RemoveAt(i);
                return true;
            }
        }

        return false;
    }

    /// <summary>Draws every open PTY window (inside the ImGui frame) and drops closed ones.</summary>
    public static void RenderAll()
    {
        bool any = false;
        for (int i = s_windows.Count - 1; i >= 0; i--)
        {
            PtyWindow window = s_windows[i];
            try
            {
                window.Render();
            }
            catch (Exception e)
            {
                purrTTY.Logging.ModLog.Log.Error($"purrTTY: PTY[{window.PtyId}] window failed, closing it ({e.Message})");
                window._open = false;
            }

            if (!window._open)
            {
                window.Dispose();
                s_windows.RemoveAt(i);
                continue;
            }

            any |= window.HasFocus;
        }

        s_anyFocused = any;
    }

    /// <summary>Closes every PTY window (unload). <paramref name="freeGpu"/> false at game shutdown.</summary>
    public static void CloseAll(bool freeGpu = true)
    {
        foreach (PtyWindow window in s_windows) window.Dispose(freeGpu);
        s_windows.Clear();
        s_anyFocused = false;
    }

    private void Render()
    {
        GamePtySession? session = GamePtyHub.Shared?.Get(PtyId);
        if (!ReferenceEquals(session, _pty))
        {
            _pty?.Detach(this);
            _pty = session;
            _pty?.Attach(this);
            Array.Clear(_pressSent);
        }

        FontSetOptions options = UpdateFontMetrics();
        if (!_sized && session is not null)
        {
            // First open: big enough for the PTY at the font's size (plus the title bar).
            var style = ImGui.GetStyle();
            float width = session.Frame.Cols * _cellWidth + style.WindowPadding.X * 2f;
            float height = session.Frame.Rows * _cellHeight + style.WindowPadding.Y * 2f + ImGui.GetFrameHeight();
            ImGui.SetNextWindowSize(new float2(width, height), ImGuiCond.FirstUseEver);
            _sized = true;
        }

        if (_focusRequested)
        {
            _focusRequested = false;
            ImGui.SetNextWindowFocus();
        }

        bool visible = ImGui.Begin(_title, ref _open, ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        try
        {
            HasFocus = visible && ImGui.IsWindowFocused();
            float scale = ImGui.GetWindowViewport().FramebufferScale.X;
            if (scale > 0f)
            {
                _fontScale = scale;
            }

            if (visible)
            {
                DrawContent(session, options);
            }
        }
        finally
        {
            ImGui.End();
        }

        if (!visible || !_open)
        {
            HasFocus = false;
        }

        session?.SetFocus(this, HasFocus);
    }

    private void DrawContent(GamePtySession? session, FontSetOptions options)
    {
        float2 canvas = ImGui.GetCursorScreenPos();
        float2 avail = ImGui.GetContentRegionAvail();
        if (avail.X < 1f || avail.Y < 1f)
        {
            return;
        }

        var drawList = ImGui.GetWindowDrawList();
        drawList.AddRectFilled(canvas, canvas + avail, ImColors.ToU32(_settings.Colors.Background));

        if (session is null)
        {
            drawList.AddText(canvas + new float2(8f, 8f), ImColors.ToU32(_settings.Colors.Foreground),
                $"PTY[{PtyId}] does not exist. Create it with: purr pty new {PtyId}");
            return;
        }

        var frame = session.Frame;
        float gridWidth = frame.Cols * _cellWidth, gridHeight = frame.Rows * _cellHeight;
        var origin = new float2(
            canvas.X + MathF.Floor(Math.Max(0f, (avail.X - gridWidth) * 0.5f)),
            canvas.Y + MathF.Floor(Math.Max(0f, (avail.Y - gridHeight) * 0.5f)));
        GridOrigin = origin;

        _grid ??= TerminalGridView.Create(GridSurface.Screen);
        if (_grid != null)
        {
            var style = new GridStyle
            {
                ForegroundOpacity = _settings.ForegroundOpacity,
                BackgroundOpacity = _settings.CellBackgroundOpacity,
                SelectionColor = _settings.Colors.SelectionBackground.WithAlpha(0xAA),
                CursorBlinkOn = true,
                Focused = HasFocus,
            };
            session.Surface.DecodeKittyImages = true;
            using (GameProfiler.Cpu(CpuRow.Text))
            {
                _grid.Build(session.Surface, frame, options, style);
            }

            _grid.AddToDrawList(drawList, origin);
        }

        if (session.Badge is { } badge)
        {
            // Over the grid's top-right corner, inverse colours.
            float2 size = ImGui.CalcTextSize(badge) + new float2(12f, 4f);
            float right = Math.Min(origin.X + gridWidth, canvas.X + avail.X);
            var p0 = new float2(right - size.X, origin.Y);
            drawList.AddRectFilled(p0, p0 + size, ImColors.ToU32(_settings.Colors.Foreground));
            drawList.AddText(p0 + new float2(6f, 2f), ImColors.ToU32(_settings.Colors.Background), badge);
        }

        // Claims the mouse so clicking the grid does not drag the window.
        ImGui.SetCursorScreenPos(canvas);
        ImGui.InvisibleButton("##pty_grid", avail);
        bool hovered = ImGui.IsItemHovered();

        if (!HasFocus)
        {
            // ImGui focuses a clicked window only at the end of the frame. The click that focuses the
            // window reaches the program too, as a click on an in-world panel does.
            bool clicked = hovered && (ImGui.IsMouseClicked(ImGuiMouseButton.Left)
                || ImGui.IsMouseClicked(ImGuiMouseButton.Right) || ImGui.IsMouseClicked(ImGuiMouseButton.Middle));
            if (!clicked)
            {
                return;
            }

            HasFocus = true;
        }

        var io = ImGui.GetIO();
        using (session.BeginInput(ViewTag))
        {
            TerminalInputEncoder.ProcessKeyboard(session.Session, io);
        }

        if (session.Surface.IsMouseTrackingEnabled)
        {
            ForwardMouse(session, io, origin, frame.Cols, frame.Rows, hovered);
        }
    }

    // App mouse: the cell under the pointer, reported at the PTY's canonical cell size. A press needs
    // the pointer over the grid; its release is sent wherever the pointer is (and only then).
    private void ForwardMouse(GamePtySession session, ImGuiIOPtr io, float2 origin, int cols, int rows, bool hovered)
    {
        float2 local = ImGui.GetMousePos() - origin;
        bool over = hovered && local.X >= 0f && local.Y >= 0f && local.X < cols * _cellWidth && local.Y < rows * _cellHeight;
        int col = Math.Clamp((int)(local.X / _cellWidth), 0, cols - 1);
        int row = Math.Clamp((int)(local.Y / _cellHeight), 0, rows - 1);
        bool moved = col != _mouseCol || row != _mouseRow;
        _mouseCol = col;
        _mouseRow = row;

        var mods = TerminalInputEncoder.ReadModifiers(io);
        var pos = new float2(
            col * GamePtySession.CellWidth + GamePtySession.CellWidth * 0.5f,
            row * GamePtySession.CellHeight + GamePtySession.CellHeight * 0.5f);

        bool sent = false;
        sent |= Button(session, ImGuiMouseButton.Left, MouseButton.Left, 0, over, mods, pos);
        if (!sent) sent |= Button(session, ImGuiMouseButton.Right, MouseButton.Right, 1, over, mods, pos);
        if (!sent) sent |= Button(session, ImGuiMouseButton.Middle, MouseButton.Middle, 2, over, mods, pos);
        if (!sent && moved)
        {
            MouseButton held = ImGui.IsMouseDown(ImGuiMouseButton.Left) ? MouseButton.Left
                : ImGui.IsMouseDown(ImGuiMouseButton.Middle) ? MouseButton.Middle
                : ImGui.IsMouseDown(ImGuiMouseButton.Right) ? MouseButton.Right
                : MouseButton.None;
            if (held != MouseButton.None || over)
            {
                Send(session, MouseAction.Motion, held, mods, pos);
            }
        }

        if (over && io.MouseWheel != 0f)
        {
            var button = io.MouseWheel > 0f ? MouseButton.ScrollUp : MouseButton.ScrollDown;
            int notches = Math.Clamp((int)Math.Round(Math.Abs(io.MouseWheel)), 1, 10);
            for (int i = 0; i < notches; i++) Send(session, MouseAction.Press, button, mods, pos);
        }
    }

    private bool Button(GamePtySession session, ImGuiMouseButton imgui, MouseButton button, int slot, bool over,
        KeyModifiers mods, float2 pos)
    {
        if (over && ImGui.IsMouseClicked(imgui))
        {
            _pressSent[slot] = 1;
            Send(session, MouseAction.Press, button, mods, pos);
            return true;
        }

        if (_pressSent[slot] != 0 && ImGui.IsMouseReleased(imgui))
        {
            _pressSent[slot] = 0;
            Send(session, MouseAction.Release, button, mods, pos);
            return true;
        }

        return false;
    }

    private void Send(GamePtySession session, MouseAction action, MouseButton button, KeyModifiers mods, float2 pos)
    {
        var ev = new TerminalMouseEvent { Action = action, Button = button, Modifiers = mods, X = pos.X, Y = pos.Y };
        Span<byte> buffer = stackalloc byte[64];
        int n = session.Surface.EncodeMouse(ev, buffer);
        if (n > 0)
        {
            session.SendInput(buffer[..n], ViewTag);
        }
    }

    private FontSetOptions UpdateFontMetrics()
    {
        float scale = _fontScale > 0f ? _fontScale : ImGui.GetIO().DisplayFramebufferScale.X;
        if (!(scale > 0f))
        {
            scale = 1f;
        }

        if (_fontOptions is { } cached && cached.PixelSize == _settings.FontSize * scale)
        {
            return cached;
        }

        var options = TerminalText.Options(_settings.FontFamily, _settings.FontSize * scale);
        var (width, height) = TerminalGridView.CellSize(options);
        _cellWidth = width / scale;
        _cellHeight = height / scale;
        _fontOptions = options;
        return options;
    }

    /// <inheritdoc/>
    public void Dispose() => Dispose(freeGpu: true);

    private void Dispose(bool freeGpu)
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _pty?.Detach(this);
        _pty = null;
        HasFocus = false;
        if (freeGpu)
        {
            _grid?.Dispose();
        }

        _grid = null;
    }
}
