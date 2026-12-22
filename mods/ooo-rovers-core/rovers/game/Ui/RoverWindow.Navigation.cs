using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.Ui;

namespace MeowSci.OutOfOptions.Rovers;

internal static partial class RoverWindow
{
    private const string Id = "ooo-rovers-core-rovers", EditorId = "ooo-rovers-core-editor", Signature = "OOO-OAR";
    internal const string StopId = "ooo-rovers-core-stop-all", ResetHudId = "ooo-rovers-core-reset-hud", NavId = "ooo-rovers-core-list";
    internal const string PickerId = "ooo-rovers-core-section", TuningId = "ooo-rovers-core-nav-5", RoversId = "ooo-rovers-core-nav-1";

    internal enum Page { Build, Drive, Motors, Status, World, Physics, VisualEffects, Sound, Misc }

    private static readonly string[] PageNames = ["Build", "Drive", "Motors", "Status", "World", "Physics tuning", "Visual effects", "Sound", "Misc"];
    private static readonly string[] RailLabels = ["BUILD", "DRIVE", "MOTORS", "STATUS", "WORLD", "PHYSICS TUNING", "VISUAL EFFECTS", "SOUND", "MISC"];
    private static readonly string[] BodyIds = ["ooo-rovers-core-build", "ooo-rovers-core-drive", "ooo-rovers-core-motors", "ooo-rovers-core-status", "ooo-rovers-core-world", "ooo-rovers-core-physics", "ooo-rovers-core-effects", "ooo-rovers-core-sound", "ooo-rovers-core-misc"];
    private static readonly string[] RailIds = [RoversId, "ooo-rovers-core-nav-0", "ooo-rovers-core-nav-2", "ooo-rovers-core-nav-3", "ooo-rovers-core-nav-4", TuningId, "ooo-rovers-core-nav-7", "ooo-rovers-core-nav-8", "ooo-rovers-core-nav-6"];
    private static Page _page = Page.Build;
    private static bool _visible, _focusWindow, _wasEditor, _drawn, _showRail = true, _toggleRail, _awaitDrive;
    private static float2 _size, _position;
    private static float2 _editorWork, _flightWork, _editorPosition, _editorSize, _flightPosition, _flightSize;
    private static float _editorEm, _flightEm, _editorRight, _flightRight;
    private static WeakReference<VehicleEditor>? _workflowEditor;
    private static (float Before, float After)? _lastToggle;
    private static int _signatureBlanks = -1;
    private static string _signature = Signature;

    internal static string Selected => PageNames[(int)_page];
    internal static bool RailVisible { get; private set; }
    internal static float Width => _size.X;
    internal static float2 Size => _size;
    internal static float2 Position => _position - ImGui.GetMainViewport().Pos;
    internal static float PageWidth { get; private set; }
    internal static IReadOnlyList<string> Sections => PageNames;

    public static bool Visible
    {
        get => _visible;
        set
        {
            if (value && !_visible)
            {
                Select(ContextPage());
                _focusWindow = true;
            }
            _visible = value;
        }
    }

    internal static bool ShowTuning
    {
        get => _page == Page.Physics;
        set { if (value) Select(Page.Physics); else if (ShowTuning) Select(ContextPage()); }
    }

    public static void Toggle() => Visible = !Visible;

    internal static void OpenSetup() => Open(ContextPage());

    internal static void Open(Page page)
    {
        Visible = true;
        Select(page);
        _focusWindow = true;
    }

    internal static void ToggleTuning()
    {
        if (Visible && ShowTuning) Select(ContextPage());
        else Open(Page.Physics);
    }

    internal static bool Select(string page)
    {
        for (int i = 0; i < PageNames.Length; i++)
            if (PageNames[i].Equals(page, StringComparison.OrdinalIgnoreCase))
            {
                Select((Page)i);
                return true;
            }
        return false;
    }

    private static void Select(Page page)
    {
        _page = page;
        _awaitDrive = false;
    }

    internal static string SectionId(int index) => RailIds[index];
    internal static string PickerChoiceId(int index) => BodyIds[index] + "-choice";

    private static Page ContextPage() => ShownRover() == null ? Page.Build : Page.Drive;

    public static void Draw()
    {
        PickerScrollMax = null;
        if (!Visible) return;
        bool editor = Program.EditorFlag;
        bool changedScene = _drawn && editor != _wasEditor;
        if (changedScene)
        {
            if (!editor && !_focusWindow && _page == Page.Build && _workflowEditor != null
                && _workflowEditor.TryGetTarget(out VehicleEditor? previous) && previous.LaunchNewVehicle)
            {
                // The native launch finished a player-started OutOfOptions build. The driving HUD is now the entry point.
                _workflowEditor = null;
                _wasEditor = false;
                Visible = false;
                return;
            }
            if (!editor) _workflowEditor = null;
            if (!_focusWindow)
            {
                Select(ContextPage());
                _awaitDrive = !editor && _page == Page.Build;
            }
            _focusWindow = true;
            _lastToggle = null;
            _toggleRail = false;
        }
        if (_awaitDrive && ShownRover() != null) Select(Page.Drive);
        _wasEditor = editor;
        _drawn = true;
        ConsoleStyle.EnsureInitialized();
        float em = ImGui.GetFontSize(), pad = ConsoleStyle.ContentPaddingPx;
        float rail = ConsoleWidgets.NavRailWidth(RailLabels) + ImGui.GetStyle().ScrollbarSize;
        float span = rail + 2 * pad;
        var work = ImGui.GetMainViewport().WorkSize;
        var initial = ConsoleUi.InitialSize(28f, 30f);
        var condition = ImGuiCond.FirstUseEver;
        if (!editor && _showRail) initial.X = MathF.Min(work.X, initial.X + span);
        if (editor)
        {
            float scale = ImGuiHelper.InterfaceScale;
            float right = MathF.Min(work.X * .22f, MathF.Max(10f * em, 250f * scale));
            float top = ImGui.GetFrameHeight() + ImGui.GetStyle().FramePadding.Y + VehicleEditor.GetCameraToolbarHeight() + 30f * scale;
            float bottom = work.Y - 270f * scale;
            bool resized = _editorWork.X > 0 && (_editorWork != work || _editorEm != em);
            bool defaultAnchor = MathF.Abs(_editorPosition.X + _editorSize.X - (_editorWork.X - _editorRight)) < 2f;
            if (resized && (defaultAnchor || _editorEm != em || _editorPosition.X + _editorSize.X > work.X - right
                || _editorPosition.Y + _editorSize.Y > bottom || _editorPosition.Y < top))
                condition = ImGuiCond.Always;
            _editorWork = work;
            _editorEm = em;
            _editorRight = right;
            initial.X = MathF.Min(MathF.Min(25f * em, work.X * .27f), work.X - right - 2f * pad);
            initial.Y = MathF.Min(31f * em, MathF.Max(10f * em, bottom - top));
            ImGui.SetNextWindowPos(ImGui.GetMainViewport().WorkPos + new float2(work.X - right, top), condition, new float2(1f, 0f));
        }
        else
        {
            float right = MathF.Min(work.X * .15f, 12.5f * em);
            float top = MathF.Max(.075f * work.Y, 4.5f * em);
            initial.X = MathF.Min(initial.X, work.X * .4f);
            initial.Y = MathF.Min(initial.Y, MathF.Max(10f * em, work.Y * .75f - top - pad));
            bool resized = _flightWork.X > 0 && (_flightWork != work || _flightEm != em);
            bool defaultAnchor = MathF.Abs(_flightPosition.X + _flightSize.X - (_flightWork.X - _flightRight)) < 2f;
            if (resized && (defaultAnchor || _flightEm != em || _flightPosition.X + _flightSize.X > work.X - right
                || _flightPosition.Y + _flightSize.Y > work.Y * .75f)) condition = ImGuiCond.Always;
            _flightWork = work;
            _flightEm = em;
            _flightRight = right;
            ImGui.SetNextWindowPos(ImGui.GetMainViewport().WorkPos + new float2(work.X - right, top), condition, new float2(1f, 0f));
        }
        if (condition == ImGuiCond.Always)
        {
            _lastToggle = null;
            _toggleRail = false;
        }

        if (_toggleRail && _size.X > 0)
        {
            _toggleRail = false;
            _showRail = !RailVisible;
            float target = _lastToggle is { } last && MathF.Abs(last.After - _size.X) < 1.5f ? last.Before
                : _showRail ? MathF.Max(_size.X + span, 23f * em + span + 3f * pad)
                : MathF.Max(_size.X - span, MathF.Min(_size.X, 24f * em));
            _lastToggle = (_size.X, target);
            initial = new float2(target, _size.Y);
            condition = ImGuiCond.Always;
            ImGui.SetNextWindowPos(_position + new float2(_size.X, 0f), ImGuiCond.Always, new float2(1f, 0f));
        }
        if (_focusWindow)
        {
            ImGui.SetNextWindowFocus();
            _focusWindow = false;
        }

        bool open = true;
        if (!ConsoleStyle.BeginWindow(editor ? EditorId : Id, "Out of Alignment Rovers", WindowSignature(), ref open, initial,
                ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse, condition))
        {
            if (!open) Visible = false;
            return;
        }
        try
        {
            _size = ImGui.GetWindowSize();
            _position = ImGui.GetWindowPos();
            if (editor) (_editorPosition, _editorSize) = (_position - ImGui.GetMainViewport().WorkPos, _size);
            else (_flightPosition, _flightSize) = (_position - ImGui.GetMainViewport().WorkPos, _size);
            if (condition == ImGuiCond.Always && _lastToggle is { } toggle) _lastToggle = (toggle.Before, _size.X);
            var layout = ConsoleStyle.CurrentLayout;
            RailVisible = _showRail && layout.BodySize.X - 2f * pad - span >= 23f * em;
            if (ListButton()) _toggleRail = true;

            ConsoleStyle.PushWidgetStyle();
            try { DrawBody(layout.BodyPos + new float2(pad), layout.BodySize - new float2(2 * pad), rail, span, pad); }
            finally { ConsoleStyle.EndBody(); ConsoleStyle.PopWidgetStyle(); }

            ConsoleStyle.BeginFooter();
            try
            {
                ConsoleStyle.FooterStatus(Message.Length > 0 ? Message : (RoverSystem.Registry == null ? "Rovers are not running." : Selected), pending: false);
            }
            finally { ConsoleStyle.EndFooter(); }
        }
        finally { ConsoleStyle.EndWindow(); }
        if (!open) Visible = false;
    }

    private static void DrawBody(float2 origin, float2 size, float rail, float span, float pad)
    {
        float pageHeight = MathF.Max(1f, size.Y);
        if (RailVisible)
        {
            ConsoleStyle.BeginBody("ooo-rovers-core-rail", origin, new float2(rail, pageHeight));
            float itemHeight = ConsoleWidgets.NavRailItemHeight();
            if (ConsoleTrace.Enabled)
            {
                var min = ImGui.GetCursorScreenPos();
                for (int i = 0; i < RailIds.Length; i++)
                    ConsoleTrace.Record(RailIds[i], min + new float2(0f, i * itemHeight), min + new float2(rail * .85f, (i + 1) * itemHeight));
            }
            int active = (int)_page;
            if (ConsoleWidgets.NavRail("ooo-rovers-core-sections", RailLabels, ref active, [], pageHeight, out _)) Select((Page)active);
            ImGui.Dummy(new float2(0f, RailLabels.Length * itemHeight));
            ConsoleStyle.EndBody();
            origin.X += span;
            size.X -= span;
        }
        else
        {
            float pickerHeight = ConsoleStyle.FrameHeightPx + ImGui.GetStyle().ItemSpacing.Y;
            ConsoleStyle.BeginBody("ooo-rovers-core-section-picker", origin, new float2(size.X, pickerHeight), ImGuiWindowFlags.NoScrollbar);
            DrawSectionPicker();
            ConsoleStyle.EndBody();
            origin.Y += pickerHeight + pad;
            pageHeight = MathF.Max(1f, pageHeight - pickerHeight - pad);
        }

        PageWidth = size.X;
        ConsoleStyle.BeginBody(BodyIds[(int)_page], origin, new float2(size.X, pageHeight));
        switch (_page)
        {
            case Page.Drive: DrawDrive(); break;
            case Page.Build: DrawBuild(); break;
            case Page.Motors: DrawMotors(); break;
            case Page.Status: DrawStatus(); break;
            case Page.World: DrawWorld(); break;
            case Page.Physics: RoverTuningWindow.DrawBody(); break;
            case Page.VisualEffects: DrawVisualEffects(); break;
            case Page.Sound: DrawSound(); break;
            case Page.Misc: DrawMisc(); break;
        }
        ConsoleUi.Gap();
        ConsoleStyle.EndBody();

    }

    private static void DrawSectionPicker()
    {
        ConsoleWidgets.BeginRow("Section");
        bool open = ConsoleWidgets.BeginComboControl(PickerId, Selected, pending: false);
        if (ConsoleTrace.Enabled) ConsoleTrace.Record(PickerId, ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
        if (open)
        {
            for (int i = 0; i < PageNames.Length; i++)
            {
                if (ImGui.Selectable(PageNames[i], i == (int)_page)) Select((Page)i);
                if (ConsoleTrace.Enabled) ConsoleTrace.Record(PickerChoiceId(i), ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            }
            ConsoleWidgets.EndComboControl();
        }
        ConsoleWidgets.EndRow();
    }

    private static void DrawMisc()
    {
        ConsoleUi.Section("Misc", first: true);
        if (ConsoleUi.Button("Stop All Rovers", ConsoleUi.FullWidth, id: StopId, tip: "Clear the set speed of every rover"))
        {
            RoverSystem.StopAllRovers();
            Message = "All rover set speeds cleared.";
        }
        ConsoleUi.Hint("Clear the speed setting for every rover.");
        ConsoleUi.Gap();
        if (ConsoleUi.Button("Reset HUD Position", ConsoleUi.FullWidth, id: ResetHudId, tip: "Restore the driving and telemetry HUDs' default positions"))
        {
            RoverSystem.ResetHudPlace();
            Message = "Rover HUD position reset.";
        }
        ConsoleUi.Hint("Move the driving and telemetry HUDs back to their default positions.");
    }

    private static string WindowSignature()
    {
        ConsoleStyle.PushSignatureFont();
        float blank = ImGui.CalcTextSize(" "u8).X;
        ConsoleStyle.PopFont();
        int blanks = blank > 0 ? (int)MathF.Ceiling((ConsoleStyle.CloseButtonSizePx + ConsoleStyle.TitlebarSignatureGapPx) / blank) : 0;
        if (blanks != _signatureBlanks) (_signatureBlanks, _signature) = (blanks, new string(' ', blanks) + Signature);
        return _signature;
    }

    private static bool ListButton()
    {
        var layout = ConsoleStyle.CurrentLayout;
        float side = ConsoleStyle.CloseButtonSizePx, line = ConsoleStyle.WindowBorderThicknessPx;
        var min = layout.TitlebarPos + new float2(ConsoleStyle.TitlebarHorizontalPaddingPx, (layout.TitlebarSize.Y - side) * .5f);
        var max = min + new float2(side);
        ImGui.SetCursorScreenPos(min);
        bool clicked = ImGui.InvisibleButton("##ooo-rovers-core-list"u8, new float2(side));
        bool hovered = ImGui.IsItemHovered();
        if (ConsoleTrace.Enabled) ConsoleTrace.Record(NavId, min, max);
        ConsoleWidgets.ItemTooltip(RailVisible ? "Hide sections" : "Show sections");
        var draw = ImGui.GetWindowDrawList();
        uint ink = ConsoleStyle.ApplyAlpha(hovered ? ConsoleStyle.TextPrimaryU32 : ConsoleStyle.TextMutedU32);
        draw.AddRect(min, max, ConsoleStyle.ApplyAlpha(hovered ? ConsoleStyle.TextMutedU32 : ConsoleStyle.FrameU32),
            ConsoleStyle.FrameRoundingPx, ImDrawFlags.None, line);
        var columnMin = min + new float2(side * .22f, side * .26f);
        var columnMax = min + new float2(side * .42f, side * .74f);
        if (RailVisible) draw.AddRectFilled(columnMin, columnMax, ink);
        else draw.AddRect(columnMin, columnMax, ink, 0f, ImDrawFlags.None, line);
        for (int i = 0; i < 3; i++)
        {
            float y = MathF.Round(min.Y + side * (.3f + .2f * i)) + .5f;
            draw.AddLine(new float2(min.X + side * .55f, y), new float2(min.X + side * .8f, y), ink, line);
        }
        return clicked;
    }
}
