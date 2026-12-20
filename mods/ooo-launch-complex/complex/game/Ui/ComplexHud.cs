using Brutal.ImGuiApi;
using Brutal.ImGuiApi.Internal;
using Brutal.Numerics;
using KSA;
using MeowSci.Ui;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Ui;

/// <summary>A draggable launcher and a site map that grows above a compact set of controls.</summary>
internal static partial class ComplexHud
{
    // Same glass, readouts, active switches and move/resize grips as the rover instruments.
    private static readonly ImColor8 Glass = new(0, 0, 0, 158), Track = new(228, 236, 244, 62),
        Idle = new(255, 255, 255, 24), Active = new(255, 196, 65, 44), Ink = new(250, 252, 255, 255),
        Muted = new(203, 215, 225, 255), Mint = new(99, 233, 209, 255), Gold = new(255, 210, 90, 255),
        Dim = new(186, 200, 212, 155), Bad = new(255, 148, 124, 255);

    internal static bool Visible { get; private set; } = true;
    internal static bool Expanded { get; private set; }
    internal static float Scale { get; private set; } = 1;
    internal static string? Message { get; private set; }
    internal static bool MessageIsError { get; private set; }
    private static long _messageAt;
    private static float2? _launcher, _panel;
    private static float2 _pressAt, _originalSize;
    private const float QuickSwitchUnits = 15.5f, MapHeaderUnits = 2.65f, MaxActionScale = 1.2f;
    private static readonly float2 PanelUnits = new(18, 26.95f + MapHeaderUnits), MapUnits = new(17.1f, 12.5f),
        FullWindowUnits = new(PanelUnits.X + QuickSwitchUnits, PanelUnits.Y);
    private static bool _dragged, _resized;
    private static ImGuiID? _quickSwitchColumnId;

    // The harness clicks the actual controls. All positions in pixels from the main viewport's top left.
    internal static long Drawn { get; private set; }
    internal static bool LauncherHovered, LauncherActive;
    internal static float2 LauncherCentre, LauncherSize, Corner, Size, DragCentre, ResizeGrip, SettingsCentre, DishCentre;
    internal static float2 MapSize, ActionButtonSize;
    internal static float QuickSwitchWidth;
    internal static float2? QuickSwitchToggleCentre;
    internal static float2? QuickSwitchContextCentre;
    internal static string? QuickSwitchContextTarget;
    internal static float ActionEm;
    internal static float2 SpawnCentre, TeleportCentre, ViewsCentre, RoverCentre, RocketCentre, VabCentre, PadCentre, StopCentre, OccupantCentre;
    private static readonly Dictionary<string, float2> Markers = [], Rovers = [], Rockets = [], Places = [], Actors = [];
    private static readonly Dictionary<string, float2> Filters = [];
    private static readonly Dictionary<string, int> FilterCounts = [];
    private static readonly Dictionary<int, float2> Cameras = [];
    internal static IReadOnlyDictionary<string, float2> MarkerCentres => Markers;
    internal static IReadOnlyDictionary<string, float2> RoverMarkerCentres => Rovers;
    internal static IReadOnlyDictionary<string, float2> RocketMarkerCentres => Rockets;
    internal static IReadOnlyDictionary<string, float2> SpawnChoices => Places;
    internal static IReadOnlyDictionary<string, float2> SpawnActors => Actors;
    internal static IReadOnlyDictionary<string, float2> FilterCentres => Filters;
    internal static IReadOnlyDictionary<string, int> MapFilterCounts => FilterCounts;
    internal static IReadOnlyDictionary<int, float2> ViewChoices => Cameras;
    internal static ImGuiWindowPtr CameraPicker { get; private set; }

    internal static void Toggle() => Show(true, !Expanded);

    internal static void Show(bool visible, bool expanded)
    {
        Visible = visible;
        Expanded = visible && expanded;
        if (!Expanded) _guideOpen = false;
    }

    internal static void Reset()
    {
        Show(true, false);
        _panel = _launcher = null;
        _preferences = null;
        _guideOpen = false;
        _quickSwitchColumnId = null;
        _pending = null;
        _sampledRail = null;
        Scale = 1;
        Message = null;
        MessageIsError = false;
        Markers.Clear();
        Rovers.Clear();
        Rockets.Clear();
        Places.Clear();
        Actors.Clear();
        Filters.Clear();
        FilterCounts.Clear();
        Cameras.Clear();
        _showKittens = _showRovers = _showCarts = _showRockets = true;
        ResetBuildUi();
    }

    // A click is consumed once at the input join. A load can replace the roster without changing the solar system.
    private enum Command { Switch, SwitchRover, SwitchRocket, ControlPlatform, Spawn, Teleport, Vab, Pad, Stop }
    private static (Command Action, string Id, string? Actor, KittenRosterData Roster)? _pending;

    private static void Request(Command action, string id = "", string? actor = null) => _pending = (action, id, actor, Universe.KittenRoster);

    internal static void ApplyPending(LaunchComplexSystem system)
    {
        if (_pending is not { } click) return;
        _pending = null;
        if (!ReferenceEquals(click.Roster, Universe.KittenRoster)) return;
        try
        {
            string message;
            bool success;
            switch (click.Action)
            {
                case Command.Switch: success = ComplexActions.TrySwitch(system, click.Id, out message); break;
                case Command.SwitchRover: success = ComplexActions.TrySwitchRover(system, click.Id, out message); break;
                case Command.SwitchRocket: success = ComplexActions.TrySwitchSpacecraft(system, click.Id, out message); break;
                case Command.ControlPlatform: success = ComplexActions.TryControlPlatform(system, click.Id, out message); break;
                case Command.Spawn: success = ComplexActions.TrySpawn(system, click.Id, click.Actor!, out message); break;
                case Command.Teleport: success = ComplexActions.TryTeleport(system, click.Id, click.Actor!, out message); break;
                case Command.Stop:
                    message = ComplexPanels.Roll(system, 2);
                    success = !ComplexPanels.MessageIsError;
                    break;
                default: success = ComplexActions.TryRoll(system, click.Action == Command.Pad, out message); break;
            }
            Message = message;
            MessageIsError = !success;
        }
        catch (Exception ex)
        {
            Message = ex.Message;
            MessageIsError = true;
        }
        _messageAt = Environment.TickCount64;
    }

    internal static void Draw(LaunchComplexSystem system, Action<float> drawQuickSwitch, Func<Vehicle, bool> addQuickSwitch)
    {
        CameraPicker = default;
        Markers.Clear();
        Rovers.Clear();
        Rockets.Clear();
        Places.Clear();
        Actors.Clear();
        Filters.Clear();
        FilterCounts.Clear();
        Cameras.Clear();
        QuickSwitchContextCentre = null;
        QuickSwitchContextTarget = null;
        QuickSwitchToggleCentre = null;
        QuickSwitchWidth = 0;
        ClearBuildTrace();
        ClearMapHoverTrace();
        InfoCentre = GuideCloseCentre = GuideResetCentre = ResetHudCentre = FloatingButtonCentre = null;
        LauncherHovered = LauncherActive = false;
        // The native editor has its own vehicle catalogue and controls. Restore the flight HUD after leaving it.
        if (!Visible || Program.IsEditorOpen)
        {
            CloseQuickSwitchPopup();
            return;
        }

        var viewport = ImGui.GetMainViewport();
        var room = viewport.WorkSize;
        if (room.X < 64 || room.Y < 64) return;
        var area = viewport.WorkPos - viewport.Pos;
        float font = ImGui.GetFontSize();
        var placement = Placement;
        if (placement.FloatingButtonShown || Expanded) Drawn++;
        LauncherSize = new float2(2.15f * font);
        // First-use placement is viewport-relative, independent of HUD scale.
        float2 icon = Clamp(_launcher ?? StoredCorner(placement.Launcher,
            new float2(viewport.Size.X - LauncherSize.X - 10, 50), LauncherSize, viewport), LauncherSize, viewport);
        ImGuiWindowPtr launcherWindow = default;
        if (placement.FloatingButtonShown && Begin("##complex-launcher"u8, viewport, icon, LauncherSize, font))
        {
            try
            {
                launcherWindow = ImGui.Internal.GetCurrentWindow();
                var at = ImGui.GetWindowPos();
                LauncherCentre = at + LauncherSize / 2 - viewport.Pos;
                var drag = Drag("##site"u8, at, LauncherSize, icon, ref _launcher);
                LauncherHovered = drag.Hovered;
                LauncherActive = drag.Active;
                if (drag.Clicked) Expanded = !Expanded;
                if (drag.Completed) FinishLauncherDrag(viewport, icon);
                var draw = ImGui.GetWindowDrawList();
                draw.AddRectFilled(at, at + LauncherSize, drag.Hovered ? Track : Expanded ? Active : Idle, .35f * font);
                Rocket(draw, at + LauncherSize / 2, 1.45f * font, Expanded ? Gold : Ink);
                if (!drag.Active) ImGui.SetItemTooltip("One Way Works Spaceport\nClick to toggle, drag to move"u8);
            }
            finally { ImGui.End(); }
        }
        if (!Expanded)
        {
            _guideOpen = false;
            CloseQuickSwitchPopup();
            return;
        }
        bool quickSwitchShown = placement.QuickSwitchShown;
        var windowUnits = quickSwitchShown ? FullWindowUnits : PanelUnits;
        // Grow controls up to 120% of their standard size, then give additional space to the map.
        // Reserve space for both columns so toggling Quick Switch preserves the map and action sizes.
        float standard = MathF.Min(font, MathF.Min(room.X / FullWindowUnits.X, room.Y / FullWindowUnits.Y));
        float2 trim = windowUnits - MapUnits;
        float fullFit = MathF.Min(room.X / FullWindowUnits.X, room.Y / FullWindowUnits.Y) / standard;
        float2 available = room - (FullWindowUnits - MapUnits) * (standard * MaxActionScale);
        float maxScale = MathF.Min(1.8f, fullFit <= MaxActionScale ? fullFit
            : MathF.Min(available.X / MapUnits.X, available.Y / MapUnits.Y) / standard);
        float mapEm = standard * MathF.Min(Scale, maxScale);
        ActionEm = MathF.Min(standard * MaxActionScale, mapEm);
        MapSize = MapUnits * mapEm;
        Size = MapSize + trim * ActionEm;
        float gap = .35f * font;
        float x = icon.X + LauncherSize.X + gap;
        if (x + Size.X > area.X + room.X) x = icon.X - gap - Size.X;
        Corner = Clamp(_panel ?? StoredCorner(placement.Panel, new float2(x, icon.Y), Size, viewport), Size, viewport);
        if (!_panel.HasValue && placement.FloatingButtonShown) Corner = KeepLauncherClear(Corner, Size, icon, gap, viewport);
        if (!Begin("##complex-hud"u8, viewport, Corner, Size, ActionEm)) return;
        try
        {
            var hud = new Canvas(ImGui.GetWindowDrawList(), ImGui.GetFont(), ImGui.GetWindowPos(), ActionEm, viewport.Pos);
            Corner = hud.At - viewport.Pos;
            Size = ImGui.GetWindowSize();
            QuickSwitchWidth = quickSwitchShown ? QuickSwitchUnits * ActionEm : 0f;
            float leftWidth = Size.X - QuickSwitchWidth;
            string? problem = !system.TryGetSite(out _) ? system.SiteObstacle : system.SceneProblem;
            bool canAimDish = problem == null && !Program.IsEditorOpen && SiteMenus.Item(system, SiteMenus.DishId)?.Action == "dish";
            bool toggleQuickSwitch = Header(hud, viewport, canAimDish, leftWidth, quickSwitchShown);
            // Anchor the map below the title and keep the controls centred on the bottom edge.
            var map = hud with
            {
                At = hud.At + new float2(.45f, 1.95f) * (ActionEm - mapEm) + new float2(0, MapHeaderUnits * ActionEm),
                Em = mapEm
            };
            if (problem == null) Map(map, hud, MathF.Min(standard, ActionEm), leftWidth, system, addQuickSwitch);
            else map.Text(9, 8, .95f, Muted, "SITE UNAVAILABLE"u8, centred: true);
            float2 extra = Size - windowUnits * ActionEm;
            Controls(hud with { At = hud.At + new float2(extra.X / 2, extra.Y + MapHeaderUnits * ActionEm) }, system, problem);
            if (quickSwitchShown) QuickSwitchColumn(hud, leftWidth, drawQuickSwitch);
            Resize(hud, standard, maxScale, viewport, windowUnits);
            Pickers(system, viewport, ActionEm);
            DrawHudSettings(viewport, ActionEm);
            DrawBuildPicker(system, viewport, ActionEm);
            if (toggleQuickSwitch)
            {
                if (quickSwitchShown) CloseQuickSwitchPopup();
                ToggleQuickSwitchPlacement(viewport, icon, gap, quickSwitchShown);
            }
        }
        finally { ImGui.End(); }
        DrawGuide(viewport, ActionEm);
        // If the panel cannot fit alongside the launcher, keep the rocket button accessible without taking focus.
        if (!launcherWindow.IsNull() && OverlapsLauncher(Corner, Size, icon)
            && ImGui.GetCurrentContext().OpenPopupStack.Count == 0 && !_guideOpen)
            ImGui.Internal.BringWindowToDisplayFront(launcherWindow);
    }

    private static void QuickSwitchColumn(Canvas hud, float leftWidth, Action<float> drawQuickSwitch)
    {
        hud.Draw.AddLine(hud.At + new float2(leftWidth, .32f * hud.Em),
            hud.At + new float2(leftWidth, Size.Y - .32f * hud.Em), new ImColor8(250, 252, 255, 190), hud.Stroke);
        hud.Text(leftWidth / hud.Em + .5f, .95f, 1.04f, Gold, "QUICK VESSEL SWITCH"u8);
        ImGui.SetCursorScreenPos(hud.At + new float2(leftWidth + .5f * hud.Em, 1.95f * hud.Em));
        var size = new float2(Math.Max(1f, QuickSwitchWidth - hud.Em), Math.Max(1f, Size.Y - 3.1f * hud.Em));
        bool open = ImGui.BeginChild("##quick-switch-column"u8, size, ImGuiChildFlags.None,
                ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse);
        try
        {
            _quickSwitchColumnId = ImGui.Internal.GetCurrentWindow().ID;
            if (open)
            {
                PushHudControlPalette();
                try { drawQuickSwitch(hud.Em); }
                finally { PopHudControlPalette(); }
            }
        }
        finally { ImGui.EndChild(); }
    }

    // Only the embedded picker belongs to this column. The standalone window and map popups are independent.
    private static int QuickSwitchPopupLevel()
    {
        if (_quickSwitchColumnId is not { } id) return -1;
        var column = ImGui.Internal.FindWindowByID(id);
        if (column.IsNull()) return -1;
        var popups = ImGui.GetCurrentContext().OpenPopupStack;
        for (int i = 0; i < popups.Count; i++)
        {
            var window = popups[i].Window;
            if (!window.IsNull() && ImGui.Internal.IsWindowChildOf(window, column, true, false)) return i;
        }
        return -1;
    }

    private static void CloseQuickSwitchPopup()
    {
        int level = QuickSwitchPopupLevel();
        if (level >= 0) ImGui.Internal.ClosePopupToLevel(level, true);
        _quickSwitchColumnId = null;
    }

    private static float2 Clamp(float2 at, float2 size, ImGuiViewportPtr viewport)
    {
        var min = viewport.WorkPos - viewport.Pos;
        var max = min + viewport.WorkSize - size;
        return new(Math.Clamp(at.X, min.X, Math.Max(min.X, max.X)), Math.Clamp(at.Y, min.Y, Math.Max(min.Y, max.Y)));
    }

    private static bool Begin(ImString name, ImGuiViewportPtr viewport, float2 corner, float2 size, float em)
    {
        ImGui.SetNextWindowViewport(viewport.ID);
        ImGui.SetNextWindowPos(viewport.Pos + corner);
        ImGui.SetNextWindowSize(size);
        ImGui.PushStyleColor(ImGuiCol.WindowBg, Glass);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new float2(0));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, new float2(1));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, .35f * em);
        bool open = ImGui.Begin(name, ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoScrollWithMouse
            | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoDocking | ImGuiWindowFlags.NoFocusOnAppearing);
        ImGui.PopStyleVar(4);
        ImGui.PopStyleColor();
        if (!open) ImGui.End();
        return open;
    }

    // The launcher is itself the drag target. Suppress the release click even if it ends back at the press point.
    private static (bool Clicked, bool Hovered, bool Active, bool Completed) Drag(ImString id, float2 at, float2 size, float2 origin, ref float2? position)
    {
        ImGui.SetCursorScreenPos(at);
        bool click = ImGui.InvisibleButton(id, size);
        if (ImGui.IsItemActivated()) { _pressAt = origin; _dragged = false; }
        bool active = ImGui.IsItemActive(), hovered = ImGui.IsItemHovered();
        if (active && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
        {
            position = _pressAt + ImGui.GetMouseDragDelta();
            _dragged = true;
        }
        if (hovered || active)
            ImGui.SetMouseCursor(active ? ImGuiMouseCursor.ResizeAll : ImGuiMouseCursor.Hand);
        return (click && !_dragged, hovered, active, _dragged && ImGui.IsItemDeactivated());
    }

    private static bool Header(Canvas h, ImGuiViewportPtr viewport, bool canAimDish, float leftWidth, bool quickSwitchShown)
    {
        float headerWidth = leftWidth;
        var titleSize = new float2(headerWidth - 9.8f * h.Em, 1.9f * h.Em);
        DragCentre = Corner + titleSize / 2;
        if (Drag("##move"u8, h.At, titleSize, Corner, ref _panel).Completed) FinishPanelDrag(viewport);
        for (int i = 0; i < 6; i++)
            h.Draw.AddCircleFilled(h.P(.6f + i % 2 * .23f, .72f + i / 2 * .23f), .06f * h.Em, Dim);
        float titleWidth = h.Font.CalcTextSizeA(h.Em, float.MaxValue, 0f, "LAUNCH COMPLEX"u8).X;
        float titleScale = MathF.Min(1.04f, (titleSize.X - 1.4f * h.Em) / titleWidth);
        h.Text(1.35f, .95f, titleScale, Ink, "LAUNCH COMPLEX"u8);
        h = h with { At = h.At + new float2(headerWidth - PanelUnits.X * h.Em, 0) };
        bool dishOpen = SiteMenus.OpenId == SiteMenus.DishId;
        DrawGuideButton(h);
        if (h.Button(9.78f, .24f, 2.55f, "##dish"u8, "DISH"u8, "Aim Parkes or switch its night lights"u8,
                out DishCentre, dishOpen, canAimDish))
        {
            if (dishOpen) SiteMenus.Close();
            else
            {
                var menuSize = ConsoleUi.InitialSize(24, 10);
                float gap = .35f * h.Em;
                float right = Corner.X + Size.X + gap;
                float x = right + menuSize.X <= viewport.WorkPos.X - viewport.Pos.X + viewport.WorkSize.X
                    ? right : Corner.X - menuSize.X - gap;
                SiteMenus.Open(SiteMenus.DishId, viewport.Pos + Clamp(new float2(x, Corner.Y), menuSize, viewport));
            }
        }
        if (h.Button(12.58f, .24f, 1.45f, "##settings"u8, ""u8, "Site controls, carts, dish and options"u8,
                out SettingsCentre, ComplexWindow.Open))
            ComplexWindow.Toggle();
        for (int i = 0; i < 3; i++)
        {
            float y = .68f + .29f * i;
            h.Draw.AddLine(h.P(12.9f, y), h.P(13.71f, y), Muted, h.Stroke);
            h.Draw.AddCircleFilled(h.P(i == 1 ? 13.49f : 13.13f, y), .1f * h.Em, Ink);
        }
        bool toggleQuickSwitch = QuickSwitchToggle(h, quickSwitchShown);
        if (h.Button(16.1f, .24f, 1.45f, "##collapse"u8, ""u8, "Close spaceport window"u8, out _))
            Expanded = false;
        h.Draw.AddLine(h.P(16.48f, 1), h.P(17.17f, 1), Muted, h.Stroke);
        return toggleQuickSwitch;
    }

    private static bool QuickSwitchToggle(Canvas h, bool shown)
    {
        const float x = 14.33f;
        var min = h.P(x, .24f);
        var side = new float2(1.45f * h.Em);
        var max = min + side;
        ImGui.SetCursorScreenPos(min);
        bool clicked = ImGui.InvisibleButton("##quick-switch-column-toggle"u8, side);
        bool hover = ImGui.IsItemHovered();
        // A click outside the embedded filter also closes it and restores access to the map in one gesture.
        if (!clicked && shown && ImGui.IsMouseClicked(ImGuiMouseButton.Left)
            && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenBlockedByPopup) && QuickSwitchPopupLevel() >= 0)
            clicked = true;
        if (hover) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
        ImGui.SetItemTooltip(shown ? "Hide Quick Vessel Switch column"u8 : "Show Quick Vessel Switch column"u8);
        QuickSwitchToggleCentre = (min + max) / 2 - h.Viewport;
        h.Draw.AddRectFilled(min, max, hover ? Track : shown ? Active : Idle, .2f * h.Em);
        h.Draw.AddRect(min, max, hover ? Muted : Track, .2f * h.Em);
        var ink = shown ? Gold : Muted;
        h.Draw.AddRect(h.P(x + .25f, .56f), h.P(x + 1.2f, 1.38f), ink, .07f * h.Em, ImDrawFlags.None, h.Stroke);
        var columnMin = h.P(x + .87f, .72f);
        var columnMax = h.P(x + 1.05f, 1.22f);
        if (shown) h.Draw.AddRectFilled(columnMin, columnMax, ink);
        else h.Draw.AddRect(columnMin, columnMax, ink);
        return clicked;
    }

    private static void Resize(Canvas h, float standard, float maxScale, ImGuiViewportPtr viewport, float2 windowUnits)
    {
        var side = new float2(.94f * h.Em);
        var edge = h.At + Size - new float2(.12f * h.Em);
        ResizeGrip = edge - side / 2 - h.Viewport;
        ImGui.SetCursorScreenPos(edge - side);
        ImGui.InvisibleButton("##resize"u8, side);
        if (ImGui.IsItemActivated())
        {
            _pressAt = ImGui.GetMousePos();
            _originalSize = Size;
            _panel = Corner;
            _resized = false;
        }
        bool active = ImGui.IsItemActive();
        if (active && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
        {
            // Invert the same two-segment size curve used when drawing the panel.
            float2 d = _originalSize + (ImGui.GetMousePos() - _pressAt) - windowUnits * (standard * MaxActionScale);
            float2 axis = (d.X * MapUnits.X + d.Y * MapUnits.Y > 0 ? MapUnits : windowUnits) * standard;
            float scale = Math.Clamp(MaxActionScale + (d.X * axis.X + d.Y * axis.Y) / (axis.X * axis.X + axis.Y * axis.Y), .6f, maxScale);
            _resized |= Math.Abs(Scale - scale) > 1e-4f;
            Scale = scale;
        }
        if (ImGui.IsItemDeactivated())
        {
            if (_resized) FinishPanelDrag(viewport);
            else _panel = null;
        }
        bool hot = active || ImGui.IsItemHovered();
        if (hot && ImGui.IsMouseClicked(ImGuiMouseButton.Right) && Scale != 1)
        {
            Scale = Placement.Scale = 1;
            SavePlacement();
        }
        if (hot) ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeNWSE);
        ImGui.SetItemTooltip("Drag to resize. Right-click to reset."u8);
        edge -= new float2(.14f * h.Em);
        for (int i = 0; i < 3; i++)
        {
            float arm = (.24f + .17f * i) * h.Em;
            h.Draw.AddLine(edge - new float2(0, arm), edge - new float2(arm, 0), hot ? Ink : Dim, h.Stroke);
        }
    }

    private readonly record struct Canvas(ImDrawListPtr Draw, ImFontPtr Font, float2 At, float Em, float2 Viewport)
    {
        internal float Stroke => Math.Max(1, .075f * Em);
        internal float2 P(float x, float y) => At + new float2(x, y) * Em;

        internal void Text(float x, float y, float size, ImColor8 colour, ImString text, bool centred = false)
        {
            if (text.IsEmpty) return;
            float px = size * Em;
            float dx = centred ? Font.CalcTextSizeA(px, float.MaxValue, 0, text).X / 2 : 0;
            Draw.AddText(Font, px, P(x, y) - new float2(dx, px / 2), colour, text);
        }

        internal bool Button(float x, float y, float width, ImString id, ImString label, ImString tip,
            out float2 centre, bool lit = false, bool enabled = true)
        {
            var p = P(x, y);
            var size = new float2(width, 1.45f) * Em;
            centre = p + size / 2 - Viewport;
            ImGui.SetCursorScreenPos(p);
            if (!enabled) ImGui.BeginDisabled();
            bool clicked = ImGui.InvisibleButton(id, size);
            bool hover = ImGui.IsItemHovered();
            if (hover) ImGui.SetMouseCursor(ImGuiMouseCursor.Hand);
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled | ImGuiHoveredFlags.ForTooltip)) ImGui.SetTooltip(tip);
            if (!enabled) ImGui.EndDisabled();
            Draw.AddRectFilled(p, p + size, hover ? Track : lit ? Active : Idle, .2f * Em);
            if (hover) Draw.AddRect(p, p + size, Muted, .2f * Em);
            Text(x + width / 2, y + .725f, .84f, lit ? Gold : enabled ? Ink : Dim, label, centred: true);
            return clicked;
        }
    }

    private static void Rocket(ImDrawListPtr draw, float2 centre, float size, ImColor8 ink)
    {
        float2 P(float x, float y) => centre + new float2(x, y) * size;
        float stroke = MathF.Max(1, size * .064f);
        Span<float2> body = stackalloc float2[]
        {
            P(0, -.5f), P(.14f, -.28f), P(.14f, .02f), P(.31f, .21f), P(.31f, .35f),
            P(.12f, .23f), P(-.12f, .23f), P(-.31f, .35f), P(-.31f, .21f), P(-.14f, .02f), P(-.14f, -.28f)
        };
        draw.AddPolyline(body, ink, ImDrawFlags.Closed, stroke);
        draw.AddCircleFilled(P(0, -.15f), size * .055f, ink);
        draw.AddLine(P(0, .32f), P(0, .5f), Mint, stroke);
    }
}
