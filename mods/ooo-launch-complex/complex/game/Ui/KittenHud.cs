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
    private static float _reservedHeightEm = DefaultHeightEm;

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
        ClearFrame();
    }

    private static void ClearFrame()
    {
        Visible = Seated = Eligible = false;
        Name = Host = null;
        Place = null;
        Seat = null;
        SeatPart = null;
        BoardCentre = ExitCentre = InfoCentre = Corner = null;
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
        if (!Context(system, out Vehicle vessel, out double3 position))
        {
            ClearBoardCache();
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
        float em = ImGui.GetFontSize();
        float width = MathF.Min(19.5f * em, viewport.WorkSize.X / 2 - 8 * em);
        if (width < 5 * em || viewport.WorkSize.Y < 8 * em) return;
        // Reserve space for the expanded guide so folding it keeps its header and controls in place.
        float height = MathF.Min(_reservedHeightEm * em, viewport.WorkSize.Y - em);
        float2 anchor = Anchor(viewport, width, height, em);
        ImGui.SetNextWindowViewport(viewport.ID);
        ImGui.SetNextWindowPos(anchor, ImGuiCond.Always);
        ImGui.SetNextWindowSize(new float2(width, 0), ImGuiCond.Always);
        ImGui.PushStyleColor(ImGuiCol.WindowBg, Glass);
        ImGui.PushStyleColor(ImGuiCol.Text, Ink);
        ImGui.PushStyleColor(ImGuiCol.Button, Active);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, Hover);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, Hover);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new float2(.55f * em));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, .35f * em);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, .2f * em);
        bool open = ImGui.Begin("##ooo-launch-complex-kitten-hud"u8, ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.AlwaysAutoResize
            | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoDocking | ImGuiWindowFlags.NoFocusOnAppearing | ImGuiWindowFlags.NoMove);
        try
        {
            if (!open) return;
            Visible = true;
            Corner = ImGui.GetWindowPos() - viewport.Pos;
            _reservedHeightEm = MathF.Max(_reservedHeightEm, ImGui.GetWindowSize().Y / em);
            ImGui.TextColored(Gold.AsFloat4(), Name);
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
        }
        finally
        {
            ImGui.End();
            ImGui.PopStyleVar(4);
            ImGui.PopStyleColor(5);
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
