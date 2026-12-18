using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;

namespace MeowSci.PreGame.Complex.Ui;

internal static partial class ComplexHud
{
    private static bool _guideOpen;
    internal static bool GuideOpen => _guideOpen;
    internal static float2? InfoCentre, GuideCloseCentre, GuideResetCentre;

    private static void DrawGuideButton(Canvas h)
    {
        bool seen = Placement.GuideSeen;
        if (h.Button(13f, .24f, 1.13f, "##guide"u8, "i"u8,
                seen ? "Launch Complex controls and guide"u8 : "New here? Open the Launch Complex guide."u8,
                out float2 centre, _guideOpen || !seen))
        {
            _guideOpen = !_guideOpen;
            if (_guideOpen && !seen)
            {
                Placement.GuideSeen = true;
                SavePlacement();
            }
        }
        InfoCentre = centre;
        h.Draw.AddCircle(centre + h.Viewport, .43f * h.Em, _guideOpen || !seen ? Gold : Muted, 20, h.Stroke);
    }

    private static void DrawGuide(ImGuiViewportPtr view, float em)
    {
        if (!_guideOpen || !Visible || !Expanded)
        {
            _guideOpen = false;
            return;
        }
        float gap = .4f * em;
        var area = view.WorkPos - view.Pos;
        var room = view.WorkSize;
        float left = Corner.X - area.X - gap, right = area.X + room.X - Corner.X - Size.X - gap;
        float width = MathF.Min(30f * em, room.X);
        float height = MathF.Min(24f * em, room.Y);
        float2 pos;
        bool onRight = right >= left;
        if (MathF.Max(left, right) >= 20f * em)
        {
            width = MathF.Min(width, onRight ? right : left);
            pos = new float2(onRight ? Corner.X + Size.X + gap : Corner.X - width - gap, Corner.Y);
        }
        else
        {
            float above = Corner.Y - area.Y - gap, below = area.Y + room.Y - Corner.Y - Size.Y - gap;
            bool onTop = above >= below;
            if (MathF.Max(above, below) >= 8f * em)
            {
                height = MathF.Min(height, onTop ? above : below);
                pos = new float2(Corner.X, onTop ? Corner.Y - height - gap : Corner.Y + Size.Y + gap);
            }
            else
            {
                // On a crowded screen let the guide cover part of the map, with both close controls reachable.
                height = MathF.Min(height, room.Y - 2f * em);
                pos = new float2(area.X + room.X - width, area.Y + room.Y - height);
            }
        }
        var guideSize = new float2(width, MathF.Max(1, height));
        pos = Clamp(pos, guideSize, view);
        ImGui.SetNextWindowViewport(view.ID);
        ImGui.SetNextWindowPos(view.Pos + pos);
        ImGui.SetNextWindowSize(guideSize);
        var style = ImGui.GetStyle();
        ImGui.PushFont(ImGui.GetFont(), .88f * em / (style.FontScaleMain * style.FontScaleDpi));
        ImGui.PushStyleColor(ImGuiCol.WindowBg, new ImColor8(8, 13, 19, 232));
        ImGui.PushStyleColor(ImGuiCol.Text, Ink);
        ImGui.PushStyleColor(ImGuiCol.Button, Idle);
        ImGui.PushStyleColor(ImGuiCol.ButtonHovered, Track);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new float2(.65f * em));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 0);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, .35f * em);
        bool open = ImGui.Begin("##complex-guide"u8, ImGuiWindowFlags.NoDecoration | ImGuiWindowFlags.NoDocking
            | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing);
        try
        {
            if (!open) return;
            ImGui.TextColored(Mint.AsFloat4(), "LAUNCH COMPLEX GUIDE"u8);
            if (ImGui.Button(" Reset layout "u8)) ResetLayout();
            GuideResetCentre = ItemCentre(view);
            ImGui.SameLine(0, .6f * em);
            if (ImGui.Button(" Close "u8)) _guideOpen = false;
            GuideCloseCentre = ItemCentre(view);
            ImGui.Separator();
            bool child = ImGui.BeginChild("##complex-guide-body"u8, new float2(0));
            try
            {
                if (child) DrawGuideRows(em);
            }
            finally { ImGui.EndChild(); }
        }
        finally
        {
            ImGui.End();
            ImGui.PopStyleVar(3);
            ImGui.PopStyleColor(4);
            ImGui.PopFont();
        }
    }

    private static void DrawGuideRows(float em)
    {
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new float2(.25f, .4f) * em);
        ImGui.PushStyleColor(ImGuiCol.TableRowBgAlt, Idle);
        bool table = ImGui.BeginTable("##complex-guide-table"u8, 2, ImGuiTableFlags.RowBg | ImGuiTableFlags.NoSavedSettings);
        try
        {
            if (!table) return;
            ImGui.TableSetupColumn("##topic"u8, ImGuiTableColumnFlags.WidthFixed, 7.5f * em);
            ImGui.TableSetupColumn("##detail"u8, ImGuiTableColumnFlags.WidthStretch);
            GuideRow("Arrive"u8, "Spawn Kitten chooses a free roster member. Teleport moves the EVA kitten you already control on this body. Choose a room or grounds destination from the grouped list."u8);
            GuideRow("Walk / board"u8, $"Walk with {Input.GetAssignmentString(InputAction.Forward)} / {Input.GetAssignmentString(InputAction.Backward)} and {Input.GetAssignmentString(InputAction.Left)} / {Input.GetAssignmentString(InputAction.Right)}. {Input.GetAssignmentString(InputAction.Sprint)} sprints. At a seat, use {Input.GetAssignmentString(InputAction.Board)} to board or leave. Press F near a site console or right-click it for actions.");
            GuideRow("Map"u8, "Click a kitten, rover, cart or spacecraft marker to control and follow it. Click a marker count to hide or restore that kind. Hover facility names and carts for details."u8);
            GuideRow("Quick Switch"u8, $"Right-click a map marker to add its vessel. Check the vessels you want to cycle with {Input.GetAssignmentString(InputAction.VesselPrevious)} / {Input.GetAssignmentString(InputAction.VesselNext)}.");
            GuideRow("Build"u8, "Choose Build Rover or Build Rocket, a launch site and a blank, saved or ready-made design. Rovers start horizontally and rockets vertically. The rover setup option displays the forward arrow. Use Last Launched to control the craft after launch."u8);
            GuideRow("Platform"u8, "Control the current deck occupant or roll the platform to Simon’s Shed or LC-1. Roll a craft outside the Shed before ignition. Stop brakes the platform in place."u8);
            GuideRow("Cameras / Dish"u8, "Open Cameras for independent preset views and arrange or reset their windows. Open Dish to aim, stow, track or switch its lights."u8);
            GuideRow("HUD layout"u8, "Drag the launcher or panel title to move them. Drag the lower corner to scale the map; right-click the grip to reset scale. Mods > Launch Complex shows or hides the launcher. Reset layout returns the launcher, map and scale to their defaults."u8);
        }
        finally
        {
            if (table) ImGui.EndTable();
            ImGui.PopStyleColor();
            ImGui.PopStyleVar();
        }
    }

    private static void GuideRow(ImString label, ImString detail)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.PushStyleColor(ImGuiCol.Text, Gold);
        ImGui.TextWrapped(label);
        ImGui.PopStyleColor();
        ImGui.TableNextColumn();
        ImGui.TextWrapped(detail);
    }
}
