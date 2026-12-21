using System;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Core;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Launch;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Ui;

/// <summary>The controlled kitten's site readout and exact, native boarding/EVA actions. Independent of the map.</summary>
internal static partial class KittenHud
{
    private static readonly ImColor8 Glass = new(0, 0, 0, 158), Gold = new(255, 210, 90, 255),
        Mint = new(99, 233, 209, 255), Ink = new(250, 252, 255, 255), Muted = new(203, 215, 225, 255),
        Active = new(255, 196, 65, 44), Hover = new(228, 236, 244, 62), Bad = new(255, 148, 124, 255);

    private static CelestialSystem? _world;
    private static KittenRosterData? _roster;
    private static KeyHash _lastEva;
    private static bool _guide = true;
    private static string? _message;
    private static long _messageAt;
    private const float DefaultHeightEm = 10f;
    private const float WidthEm = 19.5f;
    private static float _reservedHeightEm = DefaultHeightEm;
    private static float2? _movingCorner;
    private static float2 _pressAt, _pressCorner, _pressSize;
    private static float _pressScale;
    private static bool _placementChanged;

    // The agent bridge reads the same state and actual button rectangle the player saw.
    internal static bool Visible { get; private set; }
    internal static string? Name { get; private set; }
    internal static ScenePlace? Place { get; private set; }
    internal static string? Host { get; private set; }
    internal static int? Seat { get; private set; }
    internal static uint? SeatPart { get; private set; }
    internal static bool Seated { get; private set; }
    internal static bool Eligible { get; private set; }
    internal static float2? BoardCentre { get; private set; }
    internal static float2? ExitCentre { get; private set; }
    internal static float2? InfoCentre { get; private set; }
    internal static float2? Corner { get; private set; }
    internal static float2? Size { get; private set; }
    internal static float2? DragCentre { get; private set; }
    internal static float2? ResizeCentre { get; private set; }
    internal static float DisplayScale { get; private set; }
    internal static bool GuideOpen => _guide;
    internal static string? LastResult { get; private set; }

    internal static void Reset()
    {
        _world = null;
        _roster = null;
        _lastEva = KeyHash.Zero;
        _guide = true;
        _pending = null;
        ClearBoardCache();
        _message = LastResult = null;
        _reservedHeightEm = DefaultHeightEm;
        ResetPlacement();
        ClearFrame();
    }

    internal static void ResetPlacement()
    {
        _movingCorner = null;
        _placementChanged = false;
    }

    private static void ClearFrame()
    {
        Visible = Seated = Eligible = false;
        Name = Host = null;
        Place = null;
        Seat = null;
        SeatPart = null;
        BoardCentre = ExitCentre = InfoCentre = Corner = Size = DragCentre = ResizeCentre = null;
    }

    private static void ObserveWorld()
    {
        if (ReferenceEquals(_world, Universe.CurrentSystem) && ReferenceEquals(_roster, Universe.KittenRoster)) return;
        Reset();
        _world = Universe.CurrentSystem;
        _roster = Universe.KittenRoster;
    }

    private static bool Context(LaunchComplexSystem system, out Vehicle vessel, out double3 position)
    {
        vessel = Program.ControlledVehicle!;
        position = default;
        return Program.DrawUI && Program.IsLoaded && !Program.IsEditorOpen && !Program.IsModalOpen()
            && Program.MainViewport.Mode != CameraMode.Map && system.Scene != null && system.Layout is { } layout
            && system.TryGetSite(out SiteFrame site) && Live(vessel)
            && KittenVisits.AtSite(vessel, site, out position)
            && HudNavigation.SpacecraftAtComplex(layout, position.X, position.Y, position.Z);
    }

    private static bool Live(Vehicle? vessel)
    {
        if (_world == null || vessel is not { IsDisposed: false, Parts.IsDisposed: false }) return false;
        var all = _world.All.AsSpan();
        return (uint)vessel.LookupIndex < (uint)all.Length && ReferenceEquals(all[vessel.LookupIndex], vessel);
    }

    private static ScenePlace? NearestPlace(SceneFile scene, double3 position)
    {
        ScenePlace? nearest = null;
        double best = double.PositiveInfinity;
        foreach (var place in scene.Places)
        {
            var delta = position - new double3(place.Position.X, place.Position.Y, place.Position.Z);
            double square = double3.Dot(delta, delta);
            if (square >= best) continue;
            best = square;
            nearest = place;
        }
        return nearest;
    }

    internal static void Draw(LaunchComplexSystem system)
    {
        ObserveWorld();
        ClearFrame();
        if (!ComplexHud.Placement.KittenHudShown || !Context(system, out Vehicle vessel, out double3 position))
        {
            ClearBoardCache();
            ResetPlacement();
            return;
        }

        BoardChoice? board = null;
        ExitChoice? exit = null;
        if (vessel is KittenEva kitten)
        {
            Name = kitten.Id;
            _lastEva = KeyHash.Make(kitten.Id);
            board = BoardForDisplay(kitten);
            if (board is { } target)
            {
                Host = target.Host.Id;
                Seat = target.Number;
                SeatPart = target.Seat.Parent.FullPart.InstanceId;
                Eligible = true;
            }
        }
        else
        {
            ClearBoardCache();
            exit = FindExit(vessel);
            if (exit is not { } occupant) return;
            Name = occupant.Kitten.Name;
            Host = vessel.Id;
            Seat = occupant.Number;
            SeatPart = occupant.Seat.Parent.FullPart.InstanceId;
            Seated = true;
            Eligible = occupant.Check == EvaCheck.Ready;
        }

        Place = NearestPlace(system.Scene!, position);
        var viewport = ImGui.GetMainViewport();
        float standard = ImGui.GetFontSize();
        float fit = MathF.Min(1.8f, MathF.Min(viewport.WorkSize.X / (WidthEm * standard),
            viewport.WorkSize.Y / (_reservedHeightEm * standard)));
        if (fit < .6f) return;
        var preferences = ComplexHud.Placement;
        DisplayScale = MathF.Min(preferences.KittenScale, fit);
        float em = standard * DisplayScale;
        float width = WidthEm * em;
        // Reserve space for the expanded guide so folding it keeps its header and controls in place.
        float height = MathF.Min(_reservedHeightEm * em, viewport.WorkSize.Y - em);
        var reservedSize = new float2(width, height);
        float2 anchor = _movingCorner ?? StoredAnchor(viewport, reservedSize, em);
        anchor = Clamp(anchor, reservedSize, viewport);
        ImGui.SetNextWindowViewport(viewport.ID);
        ImGui.SetNextWindowPos(anchor, ImGuiCond.Always);
        ImGui.SetNextWindowSize(new float2(width, 0), ImGuiCond.Always);
        var style = ImGui.GetStyle();
        ImGui.PushFont(ImGui.GetFont(), em / (style.FontScaleMain * style.FontScaleDpi));
        ImGui.PushStyleColor(ImGuiCol.WindowBg, Glass);
        ImGui.PushStyleColor(ImGuiCol.Text, Ink);
        ImGui.PushStyleColor(ImGuiCol.Button, Active);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, Hover);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, Hover);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new float2(.55f * em));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, .35f * em);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, .2f * em);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding, style.FramePadding * DisplayScale);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, style.ItemSpacing * DisplayScale);
        bool open = ImGui.Begin("##ooo-launch-complex-kitten-hud"u8, ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize
            | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoDocking | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoMove);
        try
        {
            if (!open) return;
            Visible = true;
            Corner = ImGui.GetWindowPos() - viewport.Pos;
            Size = ImGui.GetWindowSize();
            DrawTitle(viewport, reservedSize, em, vessel is KittenEva);
            if (vessel is KittenEva)
            {
                float side = ImGui.GetFrameHeight();
                ImGui.SameLine(ImGui.GetWindowWidth() - ImGui.GetStyle().WindowPadding.X - side);
                if (!_guide) ImGui.PushStyleColor(ImGuiCol.Button, new ImColor8(255, 255, 255, 24));
                bool toggle = ImGui.Button("i##guide"u8, new float2(side));
                if (!_guide) ImGui.PopStyleColor();
                if (toggle) _guide = !_guide;
                InfoCentre = Centre(viewport.Pos);
                ImGui.SetItemTooltip("Movement and boarding keys"u8);
            }
            ImGui.TextColored(Muted.AsFloat4(), $"Near {Place?.Title ?? "Launch complex"}");
            if (vessel is KittenEva eva)
                DrawEva(eva, board, viewport.Pos);
            else if (exit is { } aboard)
                DrawExit(aboard, viewport.Pos);
            if (_message != null && Environment.TickCount64 - _messageAt < 4500)
            {
                ImGui.PushStyleColor(ImGuiCol.Text, Bad);
                ImGui.TextWrapped(_message);
                ImGui.PopStyleColor();
            }
            DrawResizeGrip(viewport, reservedSize, em, fit);
            _reservedHeightEm = MathF.Max(_reservedHeightEm,
                (ImGui.GetCursorScreenPos().Y - ImGui.GetWindowPos().Y + ImGui.GetStyle().WindowPadding.Y) / em);
        }
        finally
        {
            ImGui.End();
            ImGui.PopStyleVar(6);
            ImGui.PopStyleColor(5);
            ImGui.PopFont();
        }
    }

    private static float2 StoredAnchor(ImGuiViewportPtr viewport, float2 size, float em)
    {
        if (ComplexHud.Placement.KittenPanel is not { } corner) return Anchor(viewport, size.X, size.Y, em);
        var (x, y) = corner.Place(viewport.WorkPos.X, viewport.WorkPos.Y, viewport.WorkSize.X, viewport.WorkSize.Y, size.X, size.Y);
        return new float2(MathF.Round(x), MathF.Round(y));
    }

    private static float2 Clamp(float2 at, float2 size, ImGuiViewportPtr viewport)
    {
        var min = viewport.WorkPos;
        var max = min + viewport.WorkSize - size;
        return new float2(Math.Clamp(at.X, min.X, MathF.Max(min.X, max.X)), Math.Clamp(at.Y, min.Y, MathF.Max(min.Y, max.Y)));
    }

    private static void StartPlacement()
    {
        _pressAt = ImGui.GetMousePos();
        _pressCorner = ImGui.GetWindowPos();
        _pressSize = ImGui.GetWindowSize();
        _pressScale = DisplayScale;
        _placementChanged = false;
    }

    private static void FinishPlacement(ImGuiViewportPtr viewport, float2 reservedSize)
    {
        if (_placementChanged)
        {
            var at = Clamp(_movingCorner ?? ImGui.GetWindowPos(), reservedSize, viewport);
            ComplexHud.Placement.KittenPanel = HudCorner.From(at.X, at.Y, viewport.WorkPos.X, viewport.WorkPos.Y,
                viewport.WorkSize.X, viewport.WorkSize.Y, reservedSize.X, reservedSize.Y, ComplexHud.Placement.KittenPanel);
            ComplexHud.SavePlacement();
        }
        ResetPlacement();
    }

    private static void DrawTitle(ImGuiViewportPtr viewport, float2 reservedSize, float em, bool hasGuide)
    {
        var at = ImGui.GetCursorScreenPos();
        float height = ImGui.GetFrameHeight();
        float width = MathF.Max(em, ImGui.GetContentRegionAvail().X - (hasGuide ? height + ImGui.GetStyle().ItemSpacing.X : 0));
        ImGui.InvisibleButton("##kitten-move"u8, new float2(width, height));
        DragCentre = Centre(viewport.Pos);
        if (ImGui.IsItemActivated()) StartPlacement();
        if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
        {
            _movingCorner = _pressCorner + ImGui.GetMousePos() - _pressAt;
            _placementChanged = true;
        }
        if (ImGui.IsItemDeactivated()) FinishPlacement(viewport, reservedSize);
        bool hot = ImGui.IsItemActive() || ImGui.IsItemHovered();
        if (hot) ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeAll);
        ImGui.SetItemTooltip("Drag to move the kitten information HUD"u8);
        var draw = ImGui.GetWindowDrawList();
        for (int i = 0; i < 6; i++)
            draw.AddCircleFilled(at + new float2(.09f + (i % 2) * .22f, .4f + (i / 2) * .22f) * em, .055f * em, Muted);
        draw.PushClipRect(at, at + new float2(width, height), true);
        draw.AddText(ImGui.GetFont(), em, at + new float2(.7f * em, (height - em) / 2), Gold, Name!);
        draw.PopClipRect();
    }

    private static void DrawResizeGrip(ImGuiViewportPtr viewport, float2 reservedSize, float em, float fit)
    {
        float side = .85f * em;
        ImGui.SetCursorPosX(ImGui.GetWindowWidth() - ImGui.GetStyle().WindowPadding.X - side);
        var at = ImGui.GetCursorScreenPos();
        ImGui.InvisibleButton("##kitten-resize"u8, new float2(side));
        ResizeCentre = Centre(viewport.Pos);
        if (ImGui.IsItemActivated()) StartPlacement();
        if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
        {
            var delta = ImGui.GetMousePos() - _pressAt;
            float fraction = (delta.X * _pressSize.X + delta.Y * _pressSize.Y) /
                (_pressSize.X * _pressSize.X + _pressSize.Y * _pressSize.Y);
            ComplexHud.Placement.KittenScale = Math.Clamp(_pressScale * (1 + fraction), .6f, fit);
            _movingCorner = _pressCorner;
            _placementChanged = true;
        }
        if (ImGui.IsItemDeactivated()) FinishPlacement(viewport, reservedSize);
        bool hot = ImGui.IsItemActive() || ImGui.IsItemHovered();
        if (hot) ImGui.SetMouseCursor(ImGuiMouseCursor.ResizeNWSE);
        ImGui.SetItemTooltip("Drag to resize the kitten information HUD"u8);
        var edge = at + new float2(side);
        var draw = ImGui.GetWindowDrawList();
        for (int i = 0; i < 3; i++)
        {
            float arm = (.25f + .17f * i) * em;
            draw.AddLine(edge - new float2(0, arm), edge - new float2(arm, 0), hot ? Ink : Muted, MathF.Max(1, .06f * em));
        }
    }

    private static float2 Anchor(ImGuiViewportPtr viewport, float width, float height, float em)
    {
        var work = viewport.WorkPos;
        var room = viewport.WorkSize;
        var edge = work + room;
        var size = new float2(width, height);
        // The stock site hint and camera-centred boarding prompt are in the middle, the navball and drive HUD on the left.
        var right = new float2(edge.X - width - 2.5f * em, MathF.Max(work.Y + .5f * em, edge.Y - height - 3.5f * em));
        if (!ComplexHud.Expanded) return right;
        float2 map = viewport.Pos + ComplexHud.Corner;
        float2 end = map + ComplexHud.Size;
        if (!Overlaps(right, size, map, end)) return right;
        // A right-side map leaves the far left clear. Use mid-height there to give the vehicle and navball gauges room.
        var left = new float2(work.X + 2.5f * em, MathF.Max(work.Y + .5f * em, work.Y + .45f * room.Y - height / 2));
        if (!Overlaps(left, size, map, end)) return left;
        // A wider map can leave a strip above or below it. Keep the overlay off-centre even there.
        if (end.Y + em + height <= edge.Y - em) return new float2(right.X, end.Y + em);
        if (map.Y - em - height >= work.Y) return new float2(right.X, map.Y - em - height);
        return right;
    }

    private static bool Overlaps(float2 at, float2 size, float2 other, float2 otherEnd) =>
        at.X < otherEnd.X && at.X + size.X > other.X && at.Y < otherEnd.Y && at.Y + size.Y > other.Y;

    private static void DrawEva(KittenEva kitten, BoardChoice? board, float2 viewport)
    {
        if (_guide)
        {
            bool direct = kitten.ControlMode == KittenControlMode.Direct && kitten.LocomotionState.Mode != LocomotionMode.Ladder;
            InputAction forward = direct ? InputAction.TranslateForward : InputAction.Forward;
            InputAction left = direct ? InputAction.TranslateLeft : InputAction.Left;
            InputAction backward = direct ? InputAction.TranslateBackward : InputAction.Backward;
            InputAction right = direct ? InputAction.TranslateRight : InputAction.Right;
            ImGui.TextWrapped($"{(direct ? "Translate" : "Move")}  {Binding(forward)} / {Binding(left)} / {Binding(backward)} / {Binding(right)}");
            if (direct)
                ImGui.TextWrapped($"Up {Binding(InputAction.TranslateUp)}    Down {Binding(InputAction.TranslateDown)}");
            else if (kitten.LocomotionState.Mode == LocomotionMode.Ladder)
                ImGui.TextWrapped($"Let go {Binding(InputAction.CameraUp)}    Grab {Binding(InputAction.Grab)}");
            else
                ImGui.TextWrapped($"Sprint {Binding(InputAction.Sprint)}    Jump {Binding(InputAction.CameraUp)}");
        }

        if (board is not { } target)
        {
            ImGui.PushStyleColor(ImGuiCol.Text, Muted);
            ImGui.TextWrapped($"Board {Binding(InputAction.Board)} · {(BoardLocked(kitten) ? "Unavailable at this time warp" : "No free seat in reach")}");
            ImGui.PopStyleColor();
            return;
        }
        ImGui.PushStyleColor(ImGuiCol.Text, Mint);
        ImGui.TextWrapped($"{target.Host.Id} · Seat {target.Number}");
        ImGui.PopStyleColor();
        if (ImGui.Button($"Board  {Binding(InputAction.Board)}###board", new float2(-1, 0)))
            _pending = new Pending(_roster!, target, null);
        BoardCentre = Centre(viewport);
    }

    private static void DrawExit(ExitChoice exit, float2 viewport)
    {
        ImGui.TextWrapped($"Aboard {exit.Host.Id} · Seat {exit.Number}");
        bool ready = exit.Check == EvaCheck.Ready;
        ImGui.BeginDisabled(!ready);
        if (ImGui.Button($"Exit {exit.Kitten.Name}###exit", new float2(-1, 0)))
            _pending = new Pending(_roster!, null, exit);
        ExitCentre = Centre(viewport);
        ImGui.EndDisabled();
        if (!ready && ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
            ImGui.SetTooltip(EvaSuit.GetRefusalTooltip(exit.Check));
    }

    private static string Binding(InputAction action) => Input.GetAssignmentString(action);

    private static float2 Centre(float2 viewport) => (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) / 2 - viewport;
}
