using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using Brutal.Numerics;
using KSA;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Ui;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex;

internal static class ComplexHudAgentCommands
{
    [AgentCommand("complex.hud",
        Summary = "Launch Complex launcher and HUD state, with kitten and rover markers and screen points for real clicks and drags. Toggle invokes the Mods menu action.",
        Params = ["toggle:boolean", "visible:boolean", "rover:string - return a marker for this exact id"])]
    internal static string Hud(string parameters)
    {
        using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(parameters) ? "{}" : parameters);
        JsonElement args = document.RootElement;
        if (args.TryGetProperty("toggle", out var toggle) && toggle.ValueKind == JsonValueKind.True)
            LaunchComplexSystem.ToggleWindow();
        if (args.TryGetProperty("visible", out var visible) && visible.ValueKind is JsonValueKind.True or JsonValueKind.False)
            ComplexHud.Show(visible.GetBoolean(), false);

        var markers = new JsonArray();
        JsonNode? inactiveMarker = null;
        var roverMarkers = new JsonObject();
        var rocketMarkers = new JsonObject();
        if (ComplexHud.Expanded && LaunchComplexSystem.Current is { } system)
        {
            foreach (var kitten in ComplexActions.Kittens(system))
                if (ComplexHud.MarkerCentres.TryGetValue(kitten.Name, out float2 centre))
                {
                    var marker = new JsonObject
                    {
                        ["name"] = kitten.Name,
                        ["controlled"] = kitten.Controlled,
                        ["aboard"] = kitten.Aboard,
                        ["position"] = new JsonArray(kitten.Position.X, kitten.Position.Y, kitten.Position.Z),
                        ["point"] = Point(centre),
                    };
                    markers.Add(marker);
                    if (!kitten.Controlled) inactiveMarker ??= marker.DeepClone();
                }
            foreach (var rover in ComplexActions.Rovers(system))
                if (ComplexHud.RoverMarkerCentres.TryGetValue(rover.Id, out float2 centre))
                    roverMarkers[rover.Id] = new JsonObject
                    {
                        ["kind"] = rover.IsCart ? "cart" : "rover",
                        ["controlled"] = rover.Controlled,
                        ["position"] = new JsonArray(rover.Position.X, rover.Position.Y, rover.Position.Z),
                        ["point"] = Point(centre),
                    };
            foreach (var rocket in ComplexActions.Spacecraft(system))
                if (ComplexHud.RocketMarkerCentres.TryGetValue(rocket.Id, out float2 centre))
                    rocketMarkers[rocket.Id] = new JsonObject
                    {
                        ["controlled"] = rocket.Controlled,
                        ["position"] = new JsonArray(rocket.Position.X, rocket.Position.Y, rocket.Position.Z),
                        ["point"] = Point(centre),
                    };
        }

        var spawns = new JsonObject();
        foreach (var (place, centre) in ComplexHud.SpawnChoices)
            spawns[place] = Point(centre);
        var actors = new JsonObject();
        JsonNode? firstActor = null;
        foreach (var (name, centre) in ComplexHud.SpawnActors)
        {
            actors[name] = Point(centre);
            firstActor ??= new JsonObject { ["name"] = name, ["point"] = Point(centre) };
        }
        var filters = new JsonObject();
        foreach (var (kind, centre) in ComplexHud.FilterCentres) filters[kind] = Point(centre);
        var filterCounts = new JsonObject();
        foreach (var (kind, count) in ComplexHud.MapFilterCounts) filterCounts[kind] = count;
        var facilities = new JsonObject();
        foreach (var (kind, centre) in ComplexHud.FacilityCentres) facilities[kind] = Point(centre);
        var buildChoices = new JsonObject();
        foreach (var (choice, centre) in ComplexHud.BuildChoices) buildChoices[choice] = Point(centre);
        var views = new JsonObject();
        foreach (var (index, centre) in ComplexHud.ViewChoices)
            views[index.ToString(System.Globalization.CultureInfo.InvariantCulture)] = Point(centre);

        var launcher = ComplexHud.LauncherCentre;
        var placement = ComplexHud.Placement;
        return new JsonObject
        {
            ["visible"] = ComplexHud.Visible,
            ["expanded"] = ComplexHud.Expanded,
            ["drawn"] = ComplexHud.Drawn,
            ["scale"] = Round(ComplexHud.Scale),
            ["launcher"] = ComplexHud.Visible && placement.FloatingButtonShown ? Point(launcher) : null,
            ["floatingButtonShown"] = placement.FloatingButtonShown,
            ["kittenHudShown"] = placement.KittenHudShown,
            ["kittenHudToggle"] = ComplexHud.KittenHudToggleCentre is { } kittenToggle ? Point(kittenToggle) : null,
            ["trenchSmokeEnabled"] = placement.TrenchSmokeEnabled,
            ["trenchSmokeToggle"] = ComplexHud.TrenchSmokeToggleCentre is { } trenchSmokeToggle ? Point(trenchSmokeToggle) : null,
            ["hudSettings"] = ComplexHud.Expanded ? Point(ComplexHud.HudSettingsCentre) : null,
            ["resetHud"] = ComplexHud.ResetHudCentre is { } reset ? Point(reset) : null,
            ["floatingButton"] = ComplexHud.FloatingButtonCentre is { } floating ? Point(floating) : null,
            ["launcherHovered"] = ComplexHud.LauncherHovered,
            ["launcherActive"] = ComplexHud.LauncherActive,
            ["launcherDrag"] = Point(launcher + new float2(launcher.X > 240 ? -95 : 95, 0)),
            ["launcherPlacement"] = placement.Launcher is { } launcherAt ? Point(new float2(launcherAt.X, launcherAt.Y)) : null,
            ["panelPlacement"] = placement.Panel is { } panelAt ? Point(new float2(panelAt.X, panelAt.Y)) : null,
            ["placementScale"] = Round(placement.Scale),
            ["placementSettings"] = ComplexHud.PlacementSettingsPath,
            ["placementCanSave"] = placement.CanSave,
            ["corner"] = Point(ComplexHud.Corner),
            ["size"] = Point(ComplexHud.Size),
            ["mapSize"] = Point(ComplexHud.MapSize),
            ["quickSwitchWidth"] = ComplexHud.Expanded ? Round(ComplexHud.QuickSwitchWidth) : null,
            ["quickSwitchShown"] = placement.QuickSwitchShown,
            ["quickSwitchToggle"] = ComplexHud.QuickSwitchToggleCentre is { } columnToggle ? Point(columnToggle) : null,
            ["quickSwitchContext"] = ComplexHud.Expanded && ComplexHud.QuickSwitchContextCentre is { } context ? Point(context) : null,
            ["quickSwitchTarget"] = ComplexHud.Expanded ? ComplexHud.QuickSwitchContextTarget : null,
            ["actionButtonSize"] = Point(ComplexHud.ActionButtonSize),
            ["drag"] = Point(ComplexHud.DragCentre),
            ["panelDrag"] = Point(ComplexHud.DragCentre + new float2(ComplexHud.Corner.X > 125 ? -85 : 85,
                ComplexHud.Corner.Y > 100 ? -55 : 55)),
            ["resize"] = Point(ComplexHud.ResizeGrip),
            ["resizeGrow"] = Point(ComplexHud.ResizeGrip + new float2(90, 65)),
            ["resizeShowcase"] = Point(ComplexHud.ResizeGrip + new float2(195, 145)),
            ["resizeShrink"] = Point(ComplexHud.ResizeGrip - new float2(115, 82)),
            ["spawn"] = Point(ComplexHud.SpawnCentre),
            ["teleport"] = Point(ComplexHud.TeleportCentre),
            ["teleportEnabled"] = ComplexHud.TeleportEnabled,
            ["spawnActors"] = actors,
            ["firstActor"] = firstActor,
            ["destinationActor"] = ComplexHud.DestinationActor,
            ["spawns"] = spawns,
            ["markers"] = markers,
            ["markerCount"] = markers.Count,
            ["inactiveMarker"] = inactiveMarker,
            ["roverMarkers"] = roverMarkers,
            ["roverMarkerCount"] = roverMarkers.Count,
            ["rocketMarkers"] = rocketMarkers,
            ["rocketMarkerCount"] = rocketMarkers.Count,
            ["filters"] = filters,
            ["filterCounts"] = filterCounts,
            ["facilities"] = facilities,
            ["hoveredFacility"] = ComplexHud.HoveredFacility,
            ["hoveredCart"] = ComplexHud.HoveredCart,
            ["hoveredCartOccupied"] = ComplexHud.HoveredCartDetails?.Occupied,
            ["hoveredCartChargesAtOwnBay"] = ComplexHud.HoveredCartDetails?.ChargesAtOwnBay,
            ["targetRover"] = args.TryGetProperty("rover", out var target) && target.GetString() is { } id
                ? roverMarkers[id]?.DeepClone() : null,
            ["cameras"] = Point(ComplexHud.ViewsCentre),
            ["views"] = views,
            ["rover"] = Point(ComplexHud.RoverCentre),
            ["rocket"] = Point(ComplexHud.RocketCentre),
            ["buildChoices"] = buildChoices,
            ["buildOpen"] = ComplexHud.BuildOpenCentre is { } buildOpen ? Point(buildOpen) : null,
            ["buildCancel"] = ComplexHud.BuildCancelCentre is { } buildCancel ? Point(buildCancel) : null,
            ["buildSetup"] = ComplexHud.BuildSetupCentre is { } buildSetup ? Point(buildSetup) : null,
            ["buildSource"] = ComplexHud.BuildSelection.Source.ToString(),
            ["buildSite"] = ComplexHud.BuildSelection.Site.ToString(),
            ["buildDesign"] = ComplexHud.BuildSelection.Design,
            ["buildShowSetup"] = ComplexHud.BuildSelection.ShowRoverSetup,
            ["lastLaunched"] = Launch.EditorVisit.Launched?.Id,
            ["lastLaunchControl"] = ComplexHud.LastLaunchedCentre is { } lastControl ? Point(lastControl) : null,
            ["vab"] = Point(ComplexHud.VabCentre),
            ["pad"] = Point(ComplexHud.PadCentre),
            ["stop"] = Point(ComplexHud.StopCentre),
            ["platformControl"] = Point(ComplexHud.OccupantCentre),
            ["platformOccupant"] = ComplexHud.PlatformOccupantId,
            ["platformShedAdvisory"] = ComplexHud.PlatformShedAdvisory,
            ["dish"] = ComplexHud.Expanded ? Point(ComplexHud.DishCentre) : null,
            ["info"] = ComplexHud.InfoCentre is { } info ? Point(info) : null,
            ["guideOpen"] = ComplexHud.GuideOpen,
            ["guideSeen"] = placement.GuideSeen,
            ["guideClose"] = ComplexHud.GuideCloseCentre is { } guideClose ? Point(guideClose) : null,
            ["guideReset"] = ComplexHud.GuideResetCentre is { } guideReset ? Point(guideReset) : null,
            ["settings"] = Point(ComplexHud.SettingsCentre),
            ["settingsOpen"] = ComplexWindow.Open,
            ["visitActor"] = LaunchComplexSystem.Current is { } complex ? Launch.KittenVisits.PreviewVisitor(complex) : null,
            ["siteControlsMessage"] = ComplexPanels.Message,
            ["siteControlsMessageIsError"] = ComplexPanels.MessageIsError,
            ["message"] = ComplexHud.Message,
            ["messageIsError"] = ComplexHud.MessageIsError,
            ["controlled"] = Program.ControlledVehicle?.Id,
            ["following"] = Program.MainViewport.BaseCamera.Following?.Id,
        }.ToJsonString();
    }

    private static JsonNode? Point(float2 value) => float.IsFinite(value.X) && float.IsFinite(value.Y)
        ? new JsonArray(Round(value.X), Round(value.Y)) : null;

    private static double? Round(float value) => float.IsFinite(value) ? Math.Round(value, 3) : null;
}
