using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;

namespace MeowSci.OutOfOptions.Rovers;

internal static class RoverResetPopup
{
    internal readonly record struct Request(Vehicle Vehicle, int Forward, int Right, float Height, float Distance);

    internal const float DefaultHeight = 0.5f;
    internal const float MinHeight = 0.1f;
    private const float DefaultDistance = 1f;
    private const ImGuiSliderFlags RangeFlags = ImGuiSliderFlags.AlwaysClamp | ImGuiSliderFlags.NoInput | ImGuiSliderFlags.NoRoundToFormat;

    private static Vehicle? _vehicle;
    private static float _heightPosition;
    private static float _distancePosition;

    internal static Request? Pending;
    internal static bool Visible;
    internal static readonly float2[] Buttons = new float2[9];
    internal static float2 HeightSlider;
    internal static float2 DistanceSlider;
    internal static float2 HeightMaximum;
    internal static float2 DistanceMaximum;
    internal static float Height => ResetRange.MetresAt(_heightPosition, MinHeight);
    internal static float Distance => ResetRange.MetresAt(_distancePosition, 0f);

    internal static void Open(Vehicle vehicle)
    {
        _vehicle = vehicle;
        _heightPosition = ResetRange.PositionAt(DefaultHeight, MinHeight);
        _distancePosition = ResetRange.PositionAt(DefaultDistance, 0f);
        ImGui.OpenPopup("Reset rover"u8);
    }

    internal static void Draw(RoverInstance rover, ImGuiViewportPtr viewport, float resetX, float2 hudTop, float hudHeight, float em)
    {
        if (!ImGui.IsPopupOpen("Reset rover"u8)) return;

        HudResize.PushFont(em);
        float gap = .25f * em, padding = .45f * em;
        float side = 2.8f * em, grid = 3 * side + 2 * gap, left = 3.5f * em;
        float width = left + gap + grid;
        var box = new float2(side);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new float2(padding));
        ImGui.PushStyleVar(ImGuiStyleVar.PopupRounding, .35f * em);
        ImGui.PushStyleVar(ImGuiStyleVar.PopupBorderSize, 0);
        ImGui.PushStyleVar(ImGuiStyleVar.FrameRounding, .2f * em);
        ImGui.PushStyleVar(ImGuiStyleVar.GrabRounding, .15f * em);
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new float2(gap));
        ImGui.PushStyleColor(ImGuiCol.PopupBg, RoverHud.Panel);
        ImGui.PushStyleColor(ImGuiCol.Text, RoverHud.Ink);
        ImGui.PushStyleColor(ImGuiCol.Button, RoverHud.ButtonFill);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, RoverHud.Track);
        ImGui.PushStyleColor(ImGuiCol.ButtonActive, RoverHud.Track);
        ImGui.PushStyleColor(ImGuiCol.FrameBg, RoverHud.ButtonFill);
        ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, RoverHud.Track);
        ImGui.PushStyleColor(ImGuiCol.FrameBgActive, RoverHud.Track);
        ImGui.PushStyleColor(ImGuiCol.SliderGrab, RoverHud.Forward);
        ImGui.PushStyleColor(ImGuiCol.SliderGrabActive, RoverHud.Forward);
        float margin = MathF.Min(width * .5f + padding, viewport.WorkSize.X * 0.5f);
        float x = Math.Clamp(resetX, viewport.WorkPos.X + margin, viewport.WorkPos.X + viewport.WorkSize.X - margin);
        float height = grid + ImGui.GetTextLineHeight() + ImGui.GetFrameHeight() + 2 * (gap + padding);
        float aboveRoom = hudTop.Y - viewport.WorkPos.Y;
        float below = hudTop.Y + hudHeight;
        float belowRoom = viewport.WorkPos.Y + viewport.WorkSize.Y - below;
        bool above = aboveRoom >= height + gap || aboveRoom >= belowRoom;
        ImGui.SetNextWindowPos(new float2(x, above ? hudTop.Y - gap : below + gap),
            ImGuiCond.Appearing, new float2(0.5f, above ? 1f : 0f));
        bool open = ImGui.BeginPopup("Reset rover"u8);
        try
        {
            if (!open) return;
            if (!ReferenceEquals(_vehicle, rover.Vehicle) || !rover.Recovery.CanReset(rover))
            {
                ImGui.CloseCurrentPopup();
                return;
            }

            Visible = true;
            ImGui.Text("Move distance · ↑ = nose"u8);
            ImGui.SetNextItemWidth(width);
            ImGui.SliderFloat("##rover-reset-distance"u8, ref _distancePosition, 0f, 1f, ""u8, RangeFlags);
            DistanceSlider = ItemCentre(viewport.Pos);
            DistanceMaximum = new float2(ImGui.GetItemRectMax().X - 1f - viewport.Pos.X, DistanceSlider.Y);
            ImString distanceText = $"{Distance:F1} m";
            ImGui.GetWindowDrawList().AddText(DistanceSlider + viewport.Pos - ImGui.CalcTextSize(distanceText) * .5f,
                RoverHud.Ink, distanceText);
            ImGui.SetItemTooltip("Horizontal move · fine control to 5 m, up to 50 m"u8);

            float2 gridTop = ImGui.GetCursorScreenPos();
            ImGui.BeginGroup();
            ImGui.Text("Height"u8);
            ImGui.VSliderFloat("##rover-reset-height"u8, new float2(left, grid - 2 * ImGui.GetTextLineHeightWithSpacing()),
                ref _heightPosition, 0f, 1f, ""u8, RangeFlags);
            HeightSlider = ItemCentre(viewport.Pos);
            HeightMaximum = new float2(HeightSlider.X, ImGui.GetItemRectMin().Y + 1f - viewport.Pos.Y);
            ImGui.SetItemTooltip("Drop height · fine control to 5 m, up to 50 m"u8);
            ImGui.Text($"{Height:F1} m");
            ImGui.EndGroup();

            var draw = ImGui.GetWindowDrawList();
            for (int i = 0; i < Buttons.Length; i++)
            {
                int forward = 1 - i / 3, right = i % 3 - 1;
                ImGui.SetCursorScreenPos(gridTop + new float2(left + gap + (i % 3) * (side + gap), (i / 3) * (side + gap)));
                ImGui.PushID(i);
                bool clicked = i == 4 ? ImGui.Button("Same"u8, box) : ImGui.Button("##direction"u8, box);
                ImGui.PopID();
                var centre = ItemCentre(viewport.Pos);
                Buttons[i] = centre;
                if (i != 4) DrawArrow(draw, centre + viewport.Pos, new float2(right, -forward), em);
                if (!clicked) continue;
                Pending = new Request(rover.Vehicle, forward, right, Height, Distance);
                ImGui.CloseCurrentPopup();
                break;
            }
        }
        finally
        {
            if (open) ImGui.EndPopup();
            ImGui.PopStyleColor(10);
            ImGui.PopStyleVar(6);
            ImGui.PopFont();
        }
    }

    private static void DrawArrow(ImDrawListPtr draw, float2 centre, float2 direction, float em)
    {
        direction /= MathF.Sqrt(direction.X * direction.X + direction.Y * direction.Y);
        var across = new float2(-direction.Y, direction.X);
        float2 tip = centre + direction * (.48f * em);
        float2 shoulder = tip - direction * (.36f * em);
        float2 wing = across * (.25f * em);
        float thickness = .09f * em;
        draw.AddLine(centre - direction * (.48f * em), tip, RoverHud.Ink, thickness);
        draw.AddLine(shoulder - wing, tip, RoverHud.Ink, thickness);
        draw.AddLine(tip, shoulder + wing, RoverHud.Ink, thickness);
    }

    private static float2 ItemCentre(float2 origin) => (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f - origin;
}
