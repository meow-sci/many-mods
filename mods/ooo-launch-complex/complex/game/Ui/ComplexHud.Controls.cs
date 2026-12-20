using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Core;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Platform;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Ui;

internal static partial class ComplexHud
{
    private static string? _destinationActor;
    private static bool _teleporting;
    internal static string? DestinationActor => _destinationActor;
    internal static bool TeleportEnabled { get; private set; }
    internal static string? PlatformOccupantId { get; private set; }
    internal static bool PlatformShedAdvisory { get; private set; }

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
        else h.Text(12, 15.11f, .8f, Gold, run.State == RunState.AtPad ? "AT LC-1"u8 : run.State == RunState.AtVab ? "IN VAB"u8 : "STOPPED"u8, centred: true);

        var occupant = problem == null ? ComplexActions.DisplayPlatformOccupant(system) : null;
        PlatformOccupantId = occupant?.Id;
        PlatformShedAdvisory = occupant != null && ComplexActions.PlatformInShed(system);
        var occupantLeft = h.P(.55f, 15.51f);
        var occupantRight = h.P(12.2f, 16.83f);
        ImGui.PushClipRect(occupantLeft, occupantRight, true);
        h.Text(.55f, 16.12f, .84f, occupant == null ? Muted : Ink, occupant?.Id ?? "Empty platform");
        ImGui.PopClipRect();
        if (occupant != null && ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(occupantLeft, occupantRight))
            ImGui.SetTooltip(occupant.Id);
        if (h.Button(12.35f, 15.42f, 5.2f, "##occupant"u8, "CONTROL"u8, "Take control of the craft on the platform"u8,
                out OccupantCentre, occupant != null && ReferenceEquals(Program.ControlledVehicle, occupant),
                occupant != null && !Program.IsEditorOpen) && occupant != null) Request(Command.ControlPlatform, occupant.Id);
        // The two destinations are in map order. The pointer travels the same fraction as the deck on the map.
        float x = .55f + 16.9f * (float)(run.Distance / run.Length);
        h.Draw.AddLine(h.P(.55f, 17.09f), h.P(17.45f, 17.09f), Track, h.Stroke);
        h.Draw.AddLine(h.P(.55f, 17.09f), h.P(x, 17.09f), Mint, h.Stroke);
        h.Draw.AddCircleFilled(h.P(x, 17.09f), .14f * h.Em, Gold);

        if (h.Button(.45f, 17.43f, 6.05f, "##vab"u8, "TO VAB"u8, "Return the platform to the vehicle assembly building"u8,
                out VabCentre, toVab, canRoll && !toVab)) Request(Command.Vab);
        if (h.Button(6.75f, 17.43f, 4.5f, "##stop"u8, "STOP"u8, "Brake the platform to a stop"u8,
                out StopCentre, braking, canRoll && rolling)) Request(Command.Stop);
        if (h.Button(11.5f, 17.43f, 6.05f, "##pad"u8, "TO LC-1 PAD"u8, "Roll the platform to the launch pad"u8,
                out PadCentre, toPad, canRoll && !toPad)) Request(Command.Pad);

        h.Draw.AddLine(h.P(.45f, 19.22f), h.P(17.55f, 19.22f), Track);
        string? obstacle = ComplexActions.SpawnObstacle(system);
        if (h.Button(.45f, 19.55f, 6.05f, "##spawn"u8, "SPAWN KITTEN"u8, obstacle ?? "Choose a free roster kitten and their destination",
                out SpawnCentre, ImGui.IsPopupOpen("##places"u8) && !_teleporting, obstacle == null))
        {
            _teleporting = false;
            _destinationActor = null;
            ImGui.OpenPopup("##places"u8);
        }
        ActionButtonSize = ImGui.GetItemRectSize();
        string? teleportObstacle = ComplexActions.TeleportObstacle(system);
        TeleportEnabled = teleportObstacle == null;
        if (h.Button(6.75f, 19.55f, 5.3f, "##teleport"u8, "TELEPORT"u8, teleportObstacle ?? "Move only the currently controlled EVA kitten",
                out TeleportCentre, ImGui.IsPopupOpen("##places"u8) && _teleporting, TeleportEnabled))
        {
            _teleporting = true;
            _destinationActor = Program.ControlledVehicle!.Id;
            ImGui.OpenPopup("##places"u8);
        }
        bool viewing = ImGui.IsPopupOpen("##cameras"u8) || SiteViews.AnyOpen;
        if (h.Button(12.3f, 19.55f, 5.25f, "##views"u8, "CAMERAS"u8, "Open or close views around the site"u8,
                out ViewsCentre, viewing)) ImGui.OpenPopup("##cameras"u8);

        bool canBuild = problem == null && !Program.IsEditorOpen;
        bool building = ImGui.IsPopupOpen("##build-choice"u8);
        if (h.Button(.45f, 21.3f, 8.4f, "##rover"u8, "BUILD ROVER"u8, "Choose a rover design and launch site"u8,
                out RoverCentre, building && _buildChoice.Rover, canBuild)) OpenBuildPicker(system, true);
        if (h.Button(9.15f, 21.3f, 8.4f, "##rocket"u8, "BUILD ROCKET"u8, "Choose a rocket design and launch site"u8,
                out RocketCentre, building && !_buildChoice.Rover, canBuild)) OpenBuildPicker(system, false);
        DrawLaunchHandoff(h);

        bool recent = Message != null && Environment.TickCount64 - _messageAt < 6500;
        string? note = problem ?? system.PlatformProblem ?? (recent ? Message : PlatformShedAdvisory
            ? "Roll clear of Simon’s Shed before ignition." : PlatformCarrier.FreshMessage(system));
        if (note == null) h.Text(.55f, 25.12f, .76f, Muted, Markers.Count + Rovers.Count + Rockets.Count == 0
            ? "Spawn a kitten to explore the site"u8 : "Select a marker to take control"u8);
        else
        {
            var left = h.P(.5f, 24.54f);
            var right = h.P(16.64f, 25.75f);
            ImGui.PushClipRect(left, right, true);
            h.Text(.55f, 25.12f, .76f, problem != null || system.PlatformProblem != null || recent && MessageIsError ? Bad : Mint, note);
            ImGui.PopClipRect();
            if (ImGui.IsWindowHovered() && ImGui.IsMouseHoveringRect(left, right)) ImGui.SetTooltip(note);
        }
    }

    private static void Pickers(LaunchComplexSystem system, ImGuiViewportPtr viewport, float em)
    {
        bool cameras = ImGui.IsPopupOpen("##cameras"u8);
        if (!cameras && !ImGui.IsPopupOpen("##places"u8)) return;
        var places = system.Scene?.Places;
        var eligible = !cameras && !_teleporting ? ComplexActions.EligibleKittens() : null;
        bool choosingActor = !cameras && !_teleporting && _destinationActor == null;
        int count = cameras ? SiteViews.Count : choosingActor ? eligible!.Count : places?.Count ?? 0;
        var style = ImGui.GetStyle();
        float gap = .25f * em, pad = .45f * em;
        var room = viewport.WorkSize;
        float width = Math.Min(room.X, (cameras ? 16 : 18) * em);
        float height = Math.Min(room.Y, (count * 1.45f + (cameras ? 9f : choosingActor ? 2.55f : 15.5f)) * em);
        float left = Corner.X + viewport.Pos.X - viewport.WorkPos.X;
        float x = room.X - left - Size.X >= left ? Corner.X + Size.X + gap : Corner.X - width - gap;
        var pos = Clamp(new float2(x, Corner.Y + (Size.Y - height) / 2), new float2(width, height), viewport);
        ImGui.SetNextWindowViewport(viewport.ID);
        // Choosing a kitten replaces the short roster with a longer destination list in the same popup.
        ImGui.SetNextWindowPos(viewport.Pos + pos);
        ImGui.SetNextWindowSize(new float2(width, height));
        ImGui.PushFont(ImGui.GetFont(), .87f * em / (style.FontScaleMain * style.FontScaleDpi));
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new float2(pad));
        ImGui.PushStyleVar(ImGuiStyleVar.ItemSpacing, new float2(gap));
        ImGui.PushStyleVar(ImGuiStyleVar.PopupRounding, .35f * em);
        ImGui.PushStyleVar(ImGuiStyleVar.PopupBorderSize, 0);
        ImGui.PushStyleVar(ImGuiStyleVar.SelectableTextAlign, new float2(.04f, .5f));
        PushHudControlPalette();
        bool open = ImGui.BeginPopup(cameras ? "##cameras"u8 : "##places"u8);
        try
        {
            if (!open) return;
            if (cameras) CameraPicker = ImGui.Internal.GetCurrentWindow();
            ImGui.TextColored(Mint.AsFloat4(), cameras ? "SITE CAMERAS"u8 : _teleporting ? "TELEPORT"u8 : "SPAWN KITTEN"u8);
            ImGui.Separator();
            if (!cameras)
            {
                if (choosingActor)
                {
                    ImGui.TextDisabled("Choose a free kitten"u8);
                    for (int i = 0; i < count; i++)
                    {
                        string name = eligible![i];
                        if (ImGui.Selectable(name, false, ImGuiSelectableFlags.NoAutoClosePopups, new float2(0, 1.2f * em)))
                        {
                            _destinationActor = name;
                            ImGui.SetScrollY(0);
                        }
                        if (ImGui.IsItemVisible()) Actors[name] = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) / 2 - viewport.Pos;
                    }
                    if (count == 0) ImGui.TextDisabled("No free kittens available."u8);
                }
                else if (places != null && _destinationActor is { } actor)
                {
                    ImGui.TextColored(Gold.AsFloat4(), actor);
                    if (!_teleporting)
                    {
                        ImGui.SameLine();
                        if (ImGui.SmallButton("Change kitten"u8))
                        {
                            _destinationActor = null;
                            ImGui.SetScrollY(0);
                        }
                    }
                    foreach (var group in DestinationGroups)
                    {
                        bool header = false;
                        for (int i = 0; i < places.Count; i++)
                        {
                            var place = places[i];
                            if (HudNavigation.Group(place.Id) != group) continue;
                            if (!header)
                            {
                                ImGui.SeparatorText(FacilityName(group));
                                header = true;
                            }
                            ImGui.PushID(i);
                            bool selected = ImGui.Selectable(place.Title, false, ImGuiSelectableFlags.None, new float2(0, 1.2f * em));
                            ImGui.PopID();
                            if (ImGui.IsItemVisible()) Places[place.Id] = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) / 2 - viewport.Pos;
                            if (selected) Request(_teleporting ? Command.Teleport : Command.Spawn, place.Id, actor);
                        }
                    }
                }
                return;
            }
            bool canOpen = cameras && SiteViews.CanOpen;
            for (int i = 0; i < count; i++)
            {
                bool active = cameras && SiteViews.IsOpen(i);
                string label = SiteViews.Label(i);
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
                    Cameras[i] = centre;
                }
                if (!clicked) continue;
                SiteViews.Toggle(i);
                canOpen = SiteViews.CanOpen;
            }
            DrawCameraFooter(viewport);
        }
        finally
        {
            if (open) ImGui.EndPopup();
            PopHudControlPalette();
            ImGui.PopStyleVar(5);
            ImGui.PopFont();
        }
    }

    private static readonly HudNavigation.Facility[] DestinationGroups = Enum.GetValues<HudNavigation.Facility>();

    private static ReadOnlySpan<byte> FacilityName(HudNavigation.Facility group) => group switch
    {
        HudNavigation.Facility.Shed => "Simon’s Shed (VAB)"u8,
        HudNavigation.Facility.Pad => "LC-1 Launch Pad"u8,
        HudNavigation.Facility.Control => "Mission Control"u8,
        HudNavigation.Facility.Science => "Science Center"u8,
        HudNavigation.Facility.AstronautHall => "Astronaut Hall"u8,
        HudNavigation.Facility.Grounds => "Plaza and Grounds"u8,
        HudNavigation.Facility.Dish => "Parkes Ground Station"u8,
        HudNavigation.Facility.Proving => "Jazzy Rover Proving Grounds"u8,
        HudNavigation.Facility.Engines => "Engine Testing Site"u8,
        _ => "Other locations"u8,
    };
}
