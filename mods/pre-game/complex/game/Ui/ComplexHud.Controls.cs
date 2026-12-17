using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.PreGame.Complex.Core;
using MeowSci.PreGame.Complex.Platform;

namespace MeowSci.PreGame.Complex.Ui;

internal static partial class ComplexHud
{
    private static void Controls(Canvas h, LaunchComplexSystem system, string? problem)
    {
        var run = system.Run!;
        bool rolling = run.State == RunState.Rolling;
        bool braking = rolling && run.Target > 0 && run.Target < run.Length;
        bool canRoll = problem == null && system.PlatformProblem == null && !Program.IsEditorOpen;
        bool toPad = run.Target == run.Length, toVab = run.Target == 0;
        h.Text(.55f, 15.11f, .8f, Muted, "PLATFORM"u8);
        if (rolling)
        {
            if (braking) h.Text(12, 15.11f, .8f, Gold, "BRAKING"u8, centred: true);
            else h.Text(12, 15.11f, .8f, Mint, $"{Math.Abs(run.Target - run.Distance):F0} m to {(toPad ? "LC-1" : "VAB")}   {Math.Abs(run.Speed):F1} m/s", centred: true);
        }
        else h.Text(12, 15.11f, .8f, Gold, toPad ? "AT LC-1"u8 : toVab ? "IN VAB"u8 : "STOPPED"u8, centred: true);
        // The two destinations are in map order. The pointer travels the same fraction as the deck on the map.
        float x = .55f + 16.9f * (float)(run.Distance / run.Length);
        h.Draw.AddLine(h.P(.55f, 15.79f), h.P(17.45f, 15.79f), Track, h.Stroke);
        h.Draw.AddLine(h.P(.55f, 15.79f), h.P(x, 15.79f), Mint, h.Stroke);
        h.Draw.AddCircleFilled(h.P(x, 15.79f), .14f * h.Em, Gold);

        if (h.Button(.45f, 16.13f, 6.05f, "##vab"u8, "TO VAB"u8, "Return the platform to the vehicle assembly building"u8,
                out VabCentre, toVab, canRoll && !toVab)) Request(Command.Vab);
        if (h.Button(6.75f, 16.13f, 4.5f, "##stop"u8, "STOP"u8, "Brake the platform to a stop"u8,
                out StopCentre, braking, canRoll && rolling)) Request(Command.Stop);
        if (h.Button(11.5f, 16.13f, 6.05f, "##pad"u8, "TO LC-1 PAD"u8, "Roll the platform to the launch pad"u8,
                out PadCentre, toPad, canRoll && !toPad)) Request(Command.Pad);

        h.Draw.AddLine(h.P(.45f, 17.92f), h.P(17.55f, 17.92f), Track);
        string? obstacle = ComplexActions.SpawnObstacle(system);
        if (h.Button(.45f, 18.25f, 8.4f, "##spawn"u8, "SPAWN KITTEN"u8, obstacle ?? "Choose where a free kitten steps out",
                out SpawnCentre, ImGui.IsPopupOpen("##places"u8), obstacle == null)) ImGui.OpenPopup("##places"u8);
        ActionButtonSize = ImGui.GetItemRectSize();
        bool viewing = ImGui.IsPopupOpen("##cameras"u8) || SiteViews.AnyOpen;
        if (h.Button(9.15f, 18.25f, 8.4f, "##views"u8, "CAMERAS"u8, "Open or close views around the site"u8,
                out ViewsCentre, viewing)) ImGui.OpenPopup("##cameras"u8);
        foreach (float cx in (ReadOnlySpan<float>)[8.1f, 16.8f])
            h.Draw.AddTriangleFilled(h.P(cx - .18f, 18.88f), h.P(cx + .18f, 18.88f), h.P(cx, 19.09f), Dim);

        bool canBuild = problem == null && !Program.IsEditorOpen;
        if (h.Button(.45f, 20, 8.4f, "##rover"u8, "BUILD ROVER"u8, "Open the vehicle editor in horizontal mode"u8,
                out RoverCentre, enabled: canBuild)) Request(Command.Rover);
        if (h.Button(9.15f, 20, 8.4f, "##rocket"u8, "BUILD ROCKET"u8, "Open the vehicle editor in vertical mode"u8,
                out RocketCentre, enabled: canBuild)) Request(Command.Rocket);

        bool recent = Message != null && Environment.TickCount64 - _messageAt < 6500;
        string? note = problem ?? system.PlatformProblem ?? (recent ? Message : PlatformCarrier.FreshMessage(system));
        if (note == null) h.Text(.55f, 22.22f, .76f, Muted, Markers.Count + Rovers.Count == 0
            ? "Spawn a kitten to explore the site"u8 : "Select a marker to take control"u8);
        else
        {
            var left = h.P(.5f, 21.64f);
            var right = h.P(16.64f, 22.85f);
            ImGui.PushClipRect(left, right, true);
            h.Text(.55f, 22.22f, .76f, problem != null || system.PlatformProblem != null || recent && MessageIsError ? Bad : Mint, note);
            ImGui.PopClipRect();
            if (ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(left, right)) ImGui.SetTooltip(note);
        }
    }

    private static void Pickers(LaunchComplexSystem system, ImGuiViewportPtr viewport, float em)
    {
        bool cameras = ImGui.IsPopupOpen("##cameras"u8);
        if (!cameras && !ImGui.IsPopupOpen("##places"u8)) return;
        var places = system.Scene?.Places;
        int count = cameras ? SiteViews.Count : places?.Count ?? 0;
        var style = ImGui.GetStyle();
        float gap = .25f * em, pad = .45f * em;
        var room = viewport.WorkSize;
        float width = Math.Min(room.X, (cameras ? 16 : 18) * em);
        float height = Math.Min(room.Y, (count * 1.45f + (cameras ? 4.35f : 2.55f)) * em);
        float left = Corner.X + viewport.Pos.X - viewport.WorkPos.X;
        float x = room.X - left - Size.X >= left ? Corner.X + Size.X + gap : Corner.X - width - gap;
        var pos = Clamp(new float2(x, Corner.Y + (Size.Y - height) / 2), new float2(width, height), viewport);
        ImGui.SetNextWindowViewport(viewport.ID);
        ImGui.SetNextWindowPos(viewport.Pos + pos, ImGuiCond.Appearing);
        ImGui.SetNextWindowSize(new float2(width, height));
        ImGui.PushFont(ImGui.GetFont(), .87f * em / (style.FontScaleMain * style.FontScaleDpi));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new float2(pad));
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new float2(gap));
        ImGui.PushStyleVar(ImGuiStyleVar.PopupRounding, .35f * em);
        ImGui.PushStyleVar(ImGuiStyleVar.PopupBorderSize, 0);
        ImGui.PushStyleVar(ImGuiStyleVar.SelectableTextAlign, new float2(.04f, .5f));
        ImGui.PushStyleColor(ImGuiCol.PopupBg, new ImColor8(8, 13, 19, 232));
        ImGui.PushStyleColor(ImGuiCol.Text, Ink);
        ImGui.PushStyleColor(ImGuiCol.Header, Active);
        ImGui.PushStyleColor(ImGuiCol.HeaderHovered, Track);
        ImGui.PushStyleColor(ImGuiCol.HeaderActive, Active);
        bool open = ImGui.BeginPopup(cameras ? "##cameras"u8 : "##places"u8);
        try
        {
            if (!open) return;
            if (cameras) CameraPicker = ImGui.Internal.GetCurrentWindow();
            ImGui.TextColored(Mint.AsFloat4(), cameras ? "SITE CAMERAS"u8 : "SPAWN KITTEN"u8);
            ImGui.Separator();
            bool canOpen = cameras && SiteViews.CanOpen;
            for (int i = 0; i < count; i++)
            {
                bool active = cameras && SiteViews.IsOpen(i);
                string label = cameras ? SiteViews.Label(i) : places![i].Title;
                ImGui.PushID(i);
                bool disabled = cameras && !active && !canOpen;
                if (disabled) ImGui.BeginDisabled();
                if (active) ImGui.PushStyleColor(ImGuiCol.Text, Gold);
                bool clicked = ImGui.Selectable(label, active, cameras ? ImGuiSelectableFlags.NoAutoClosePopups : ImGuiSelectableFlags.None,
                    new float2(0, 1.2f * em));
                if (active) ImGui.PopStyleColor();
                if (disabled) ImGui.EndDisabled();
                ImGui.PopID();
                if (ImGui.IsItemVisible())
                {
                    float2 centre = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) / 2 - viewport.Pos;
                    if (cameras) Cameras[i] = centre;
                    else Places[places![i].Id] = centre;
                }
                if (!clicked) continue;
                if (cameras)
                {
                    SiteViews.Toggle(i);
                    canOpen = SiteViews.CanOpen;
                }
                else Request(Command.Spawn, places![i].Id);
            }
            if (cameras)
            {
                if (SiteViews.Error is { } error) ImGui.TextColored(Bad.AsFloat4(), error);
                else ImGui.TextColored(Muted.AsFloat4(), "Select again to close a view."u8);
            }
        }
        finally
        {
            if (open) ImGui.EndPopup();
            ImGui.PopStyleColor(5);
            ImGui.PopStyleVar(5);
            ImGui.PopFont();
        }
    }
}
