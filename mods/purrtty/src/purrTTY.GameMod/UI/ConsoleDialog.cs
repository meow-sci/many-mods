using Brutal.ImGuiApi;
using KSA;
using MeowSci.Ui;
using float2 = Brutal.Numerics.float2;

namespace purrTTY.GameMod.UI;

/// <summary>
///     The shell of one purrTTY dialog in the game's console style (<see cref="ConsoleStyle"/> window, title strip with
///     an <c>MSC-P..</c> signature, scrolling body, footer): first-use size and place, focus on open, optional tabs, a
///     height fitted to the open tab (<see cref="ConsoleWindowFit"/>), and the centre of each control drawn last frame
///     for the harness (<c>purrtty.dialogs</c>). Use:
///     <code>
///     if (!_dialog.Begin()) return;
///     try { ...rows... } finally { _dialog.EndBody(); }
///     _dialog.Footer(status, warn);
///     _dialog.End();
///     </code>
///     <see cref="End"/> must follow a true <see cref="Begin"/> even when the body throws. Game thread only.
/// </summary>
internal sealed class ConsoleDialog
{
    private static readonly List<ConsoleDialog> Registry = new();

    private readonly string _windowId;
    private readonly string _title;
    private readonly string _signature;
    private readonly float _widthEm;
    private readonly float _heightEm;
    private readonly float2 _place;
    private readonly ConsoleWindowFit _fit;
    private readonly Dictionary<string, float2> _points = new(StringComparer.Ordinal);
    private string[] _tabs = [];
    private bool _focus;
    private bool _open;
    private int _fittedTab = -1;

    /// <param name="key">The dialog's name in <c>purrtty.dialogs</c> (theme, layouts, inworld, screen, config1...).</param>
    /// <param name="windowId">The console window id (the ImGui name becomes <c>##windowId</c>).</param>
    /// <param name="title">The title strip text, in capitals.</param>
    /// <param name="signature">The <c>MSC-XXX</c> signature left of the title.</param>
    /// <param name="widthEm">First-use width in font heights.</param>
    /// <param name="heightEm">First-use height in font heights (the fit replaces it once measured).</param>
    /// <param name="placeX">First-use left edge as a fraction of the game window's width.</param>
    /// <param name="placeY">First-use top edge as a fraction of its height.</param>
    /// <param name="minHeightEm">The shortest the window fits to, in ems.</param>
    public ConsoleDialog(string key, string windowId, string title, string signature, float widthEm, float heightEm,
        float placeX, float placeY, float minHeightEm = 16f)
    {
        _fit = new ConsoleWindowFit { MinHeightEm = minHeightEm };
        Key = key;
        _windowId = windowId;
        _title = title;
        _signature = signature;
        _widthEm = widthEm;
        _heightEm = heightEm;
        _place = new float2(placeX, placeY);
        lock (Registry)
        {
            Registry.Add(this);
        }
    }

    /// <summary>The dialog's name in <c>purrtty.dialogs</c>.</summary>
    public string Key { get; }

    /// <summary>Whether the dialog shows.</summary>
    public bool Visible { get; set; }

    /// <summary>The open tab (0 when the dialog has none).</summary>
    public int Tab { get; set; }

    /// <summary>The tab names, in capitals; empty for a dialog without tabs.</summary>
    public IReadOnlyList<string> Tabs => _tabs;

    /// <summary>A short line for the title strip after the title (a terminal's name), or null.</summary>
    public string? ContextTag { get; set; }

    /// <summary>Whether the window was drawn last frame.</summary>
    public bool Drawn { get; private set; }

    /// <summary>Shows the dialog, brings it to the front and fits it again.</summary>
    public void Open(int? tab = null)
    {
        Visible = true;
        _focus = true;
        if (tab is { } t)
        {
            Tab = Math.Clamp(t, 0, Math.Max(0, _tabs.Length - 1));
        }

        _fittedTab = -1;
    }

    /// <summary>Hides the dialog.</summary>
    public void Close() => Visible = false;

    /// <summary>Asks for the height to be fitted again on the next frame (content that grew or shrank a lot).</summary>
    public void Refit() => _fittedTab = -1;

    /// <summary>
    ///     Draws the shell and opens the body, with the widget style pushed. False when hidden or collapsed off screen
    ///     (then call nothing else this frame).
    /// </summary>
    public bool Begin()
    {
        Drawn = false;
        _points.Clear();
        if (!Visible)
        {
            _fittedTab = -1;
            return false;
        }

        if (_focus)
        {
            _focus = false;
            ImGui.SetNextWindowFocus();
        }

        ConsoleUi.PlaceFirstUse(_place.X, _place.Y, new float2(0f, 0f));
        if (_fittedTab != Tab)
        {
            _fit.Request();
            _fittedTab = Tab;
        }

        var (size, condition) = _fit.Next(ConsoleUi.InitialSize(_widthEm, _heightEm));
        _open = true;
        const ImGuiWindowFlags flags = ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse;
        bool shown = ContextTag is { Length: > 0 } tag
            ? ConsoleStyle.BeginWindow(_windowId, _title, _signature, tag, ref _open, size, flags, condition)
            : ConsoleStyle.BeginWindow(_windowId, _title, _signature, ref _open, size, flags, condition);
        if (!shown)
        {
            if (!_open)
            {
                Visible = false;
            }

            return false; // BeginWindow has already ended the window
        }

        Drawn = true;
        _fit.MeasureWindow();
        var close = ConsoleUi.CloseButton();
        Track("close", close.Min, close.Max);
        ConsoleStyle.BeginBody(_windowId + "-body");
        ConsoleStyle.PushWidgetStyle();
        return true;
    }

    /// <summary>
    ///     A segmented tab strip across the body, followed by two gaps. Sets <see cref="Tab"/> on a click and records
    ///     each segment as <c>tab0</c>, <c>tab1</c>...
    /// </summary>
    public void DrawTabs(string[] names)
    {
        _tabs = names;
        Tab = Math.Clamp(Tab, 0, names.Length - 1);
        var min = ImGui.GetCursorScreenPos();
        float each = ConsoleStyle.ContentAvailWidth() / names.Length;
        int picked = ConsoleWidgets.Segmented(_windowId + "-tabs", names, Tab);
        if (picked >= 0)
        {
            Tab = picked;
        }

        for (int i = 0; i < names.Length; i++)
        {
            Track("tab" + i, min + new float2(each * i, 0f), min + new float2(each * (i + 1), ConsoleStyle.FrameHeightPx));
        }

        ConsoleUi.Gap();
        ConsoleUi.Gap();
    }

    /// <summary>Records the last ConsoleUi control (row control or button) under <paramref name="key"/>.</summary>
    public void TrackLast(string key)
    {
        var (min, max) = ConsoleUi.LastControl;
        Track(key, min, max);
    }

    /// <summary>Records the last ImGui item under <paramref name="key"/>.</summary>
    public void TrackItem(string key) => Track(key, ImGui.GetItemRectMin(), ImGui.GetItemRectMax());

    /// <summary>Records a rectangle in screen pixels under <paramref name="key"/>.</summary>
    public void Track(string key, float2 min, float2 max)
        => _points[key] = (min + max) * 0.5f - ImGui.GetMainViewport().Pos;

    /// <summary>Closes the body: call after the last control (in a <c>finally</c>), before <see cref="Footer"/>.</summary>
    public void EndBody()
    {
        _fit.MeasureBody();
        ConsoleStyle.PopWidgetStyle();
        ConsoleStyle.EndBody();
    }

    /// <summary>The footer line: a warning in amber, otherwise a status, or nothing.</summary>
    public void Footer(string? status, bool warning = false)
    {
        ConsoleStyle.BeginFooter();
        if (!string.IsNullOrEmpty(status))
        {
            if (warning)
            {
                ConsoleStyle.FooterWarning(status);
            }
            else
            {
                ConsoleStyle.FooterStatus(status, pending: false);
            }
        }

        ConsoleStyle.EndFooter();
    }

    /// <summary>Ends the window; hides the dialog when its X was clicked.</summary>
    public void End()
    {
        ConsoleStyle.EndWindow();
        if (!_open)
        {
            Visible = false;
        }
    }

    /// <summary>Every live dialog's state for <c>purrtty.dialogs</c>: visible, drawn, tab, and control points.</summary>
    internal static IReadOnlyList<ConsoleDialog> All()
    {
        lock (Registry)
        {
            return Registry.ToArray();
        }
    }

    /// <summary>Drops a dialog from <see cref="All"/> (its owner was disposed).</summary>
    internal static void Forget(ConsoleDialog dialog)
    {
        lock (Registry)
        {
            Registry.Remove(dialog);
        }
    }

    /// <summary>The control points recorded last frame, in pixels from the game window's top-left.</summary>
    internal IReadOnlyDictionary<string, float2> Points => _points;
}
