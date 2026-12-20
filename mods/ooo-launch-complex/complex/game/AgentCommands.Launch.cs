using System;
using System.Text.Json;
using System.Text.Json.Nodes;
using Brutal.ImGuiApi;
using KSA;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Drawing;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Launch;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Ui;
using MeowSci.Ui;
using Carrier = MeowSci.OutOfOptions.LaunchComplex.Complex.Platform.PlatformCarrier;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex;

/// <summary>Harness commands for the platform, launching, the menus and the dish (docs/game-tests.md, complex-rollout, complex-launch, complex-dish).</summary>
internal static class LaunchAgentCommands
{
    [AgentCommand("complex.roll",
        Summary = "Rolls the platform as the window's buttons do: to \"pad\", \"vab\" or \"stop\". Returns ok, the obstacle when refused, and the "
            + "platform's state (complex.platform).",
        Params = ["to:string! - pad, vab or stop"])]
    internal static string Roll(string parameters)
    {
        var p = Parse(parameters);
        var system = System();
        if (!system.TryGetSite(out SiteFrame site)) throw new InvalidOperationException(system.SiteObstacle);
        int what = (p.GetProperty("to").GetString() ?? "") switch
        {
            "pad" => 0,
            "vab" => 1,
            "stop" => 2,
            _ => throw new ArgumentException("to is pad, vab or stop"),
        };
        string? obstacle = null;
        bool ok = true;
        if (what == 2) Carrier.Stop(system, "Stopped by hand.");
        else ok = Carrier.TryGo(system, what == 0 ? system.Run!.Length : 0, out obstacle);
        var state = PhysicsAgentCommands.PlatformState(system, site);
        state["ok"] = ok;
        state["obstacle"] = obstacle;
        return state.ToJsonString();
    }

    [AgentCommand("complex.editor",
        Summary = "The vehicle editor from the complex: open true opens it for the controlled kitten as the design station does (launch site "
            + "the VAB landmark by default); launch true presses the editor's LAUNCH VEHICLE (the game's launch checks and our occupied-platform "
            + "question run; answer popups with ui.popups); switch true takes control of the craft launched from it. Returns the opener, "
            + "the launched craft, the location chosen in the editor or launch menu, the controlled vehicle and the last launch at a landmark.",
        Params = ["open:boolean", "location:string - initial location when opening, resolved by the game's launch list", "launch:boolean", "switch:boolean",
            "confirm:boolean - presses CONFIRM on every open confirmation popup (the game's no-crew question, ours), as a hand does"])]
    internal static string Editor(string parameters)
    {
        var p = Parse(parameters);
        var system = System();
        string? result = null;
        if (Flag(p, "open") == true)
            result = EditorVisit.Open(system, p.TryGetProperty("location", out var location)
                ? location.GetString() ?? LaunchComplexSystem.VabLandmark
                : LaunchComplexSystem.VabLandmark);
        if (Flag(p, "launch") == true)
        {
            var editor = Program.Editor ?? throw new InvalidOperationException("the vehicle editor is not open");
            var parts = editor.EditingSpace.Parts ?? throw new InvalidOperationException("the editor has no craft");
            LaunchCheck.Run(parts, () => editor.RequestExit(launchNewVehicle: true));
            result = "launch pressed";
        }
        if (Flag(p, "switch") == true) result = EditorVisit.SwitchToLaunched();
        JsonArray? confirmed = null;
        if (Flag(p, "confirm") == true)
        {
            confirmed = new JsonArray();
            var list = HarmonyLib.AccessTools.Field(typeof(Popup), "Popups")?.GetValue(null) as System.Collections.IEnumerable
                ?? throw new InvalidOperationException("Popup.Popups is gone");
            var onSuccess = HarmonyLib.AccessTools.Method(typeof(SuccessActionPopup), "OnSuccess", Type.EmptyTypes)
                ?? throw new InvalidOperationException("SuccessActionPopup.OnSuccess is gone");
            var open = new System.Collections.Generic.List<SuccessActionPopup>();
            foreach (var item in list) if (item is SuccessActionPopup { Active: true } popup) open.Add(popup);
            foreach (var popup in open)
            {
                popup.Active = false;
                onSuccess.Invoke(popup, null);
                confirmed.Add(popup.GetType().Name);
            }
        }
        return new JsonObject
        {
            ["result"] = result,
            ["confirmed"] = confirmed,
            ["open"] = Program.Editor != null,
            ["vehicleSavesOpen"] = VehicleSaves.IsOpen,
            ["opener"] = EditorVisit.Opener,
            ["launched"] = EditorVisit.Launched?.Id,
            ["location"] = LaunchLocations.ChosenLocation(),
            ["controlled"] = Program.ControlledVehicle?.Id,
            ["lastLaunch"] = LaunchLocations.Last,
            ["installed"] = EditorVisit.Installed && LaunchLocations.Installed,
        }.ToJsonString();
    }

    [AgentCommand("complex.launchMenu",
        Summary = "Open the native saved-vehicle launch menu at the selected landmark, choose a saved design, and press its native launch action.",
        Params = ["open:boolean", "save:string - a saved design name", "id:string - vehicle name", "location:string - defaults to the VAB", "launch:boolean"])]
    internal static string LaunchMenu(string parameters)
    {
        var p = Parse(parameters);
        if (Flag(p, "open") == true)
        {
            if (Program.Editor != null || Program.LaunchMenu != null) throw new InvalidOperationException("A launch menu or editor is already open.");
            VehicleSave? selected = null;
            if (p.TryGetProperty("save", out var saveName))
            {
                foreach (var save in VehicleSaves.AsSpan())
                    if (save.Id == saveName.GetString()) { selected = save; break; }
                if (selected == null) throw new ArgumentException("No such saved design in the native launch menu.");
            }
            string before = VehicleLaunchMenu.StartingLocation;
            VehicleLaunchMenu.StartingLocation = p.TryGetProperty("location", out var location) ? location.GetString()! : LaunchComplexSystem.VabLandmark;
            try { Program.LaunchMenu = new VehicleLaunchMenu(); }
            finally { VehicleLaunchMenu.StartingLocation = before; }
            var menu = Program.LaunchMenu;
            if (selected != null)
            {
                HarmonyLib.AccessTools.Field(typeof(VehicleLaunchMenu), "_selectedVehicleSave").SetValue(menu, new VehicleSaveObject(selected));
                HarmonyLib.AccessTools.Field(typeof(VehicleLaunchMenu), "_vehicleName").SetValue(menu, selected.Id);
            }
            if (p.TryGetProperty("id", out var id)) HarmonyLib.AccessTools.Field(typeof(VehicleLaunchMenu), "_vehicleName").SetValue(menu, id.GetString());
            Program.LaunchMenuFlag = true;
        }
        if (Flag(p, "launch") == true)
        {
            var menu = Program.LaunchMenu ?? throw new InvalidOperationException("The native launch menu is closed.");
            var tree = HarmonyLib.AccessTools.Field(typeof(VehicleLaunchMenu), "_previewTree").GetValue(menu) as PartTree
                ?? throw new InvalidOperationException("The saved design has not loaded.");
            var launch = HarmonyLib.AccessTools.Method(typeof(VehicleLaunchMenu), "LaunchVehicle", [typeof(PartTree)]);
            LaunchCheck.Run(tree, () => launch.Invoke(menu, [tree]));
        }
        return new JsonObject
        {
            ["open"] = Program.LaunchMenu != null,
            ["location"] = LaunchLocations.ChosenLocation(),
            ["lastLaunch"] = LaunchLocations.Last,
            ["queuedMarkerAge"] = LaunchLocations.LastMenuMarkerAge,
            ["creationEpochError"] = LaunchLocations.LastMenuEpochError,
        }.ToJsonString();
    }

    [AgentCommand("complex.menu",
        Summary = "The right click menus and hints: locate gives an interactable's centre on the screen (window pixels) for ui.pointer; "
            + "open opens its menu as a right click on it does; close closes it. Returns the open menu, what the last right click picked, "
            + "the kitten's hint, its interactable and the dish controls when trace is enabled.",
        Params = ["locate:string - an interactable id", "open:string - an interactable id", "close:boolean", "trace:boolean",
            "pick:string - an interactable id: what a right click at its centre would pick now (picked)"])]
    internal static string Menu(string parameters)
    {
        var p = Parse(parameters);
        if (Flag(p, "trace") is { } trace) ConsoleTrace.Enabled = trace;
        var system = System();
        if (!system.TryGetSite(out SiteFrame site)) throw new InvalidOperationException(system.SiteObstacle);
        JsonArray? screen = null;
        if (p.TryGetProperty("locate", out var locate))
        {
            var at = SiteMenus.ScreenOf(system, site, locate.GetString() ?? "") ?? throw new ArgumentException("no such interactable");
            screen = new JsonArray(Math.Round(at.X, 1), Math.Round(at.Y, 1));
        }
        if (p.TryGetProperty("open", out var open))
        {
            string id = open.GetString() ?? "";
            var at = SiteMenus.ScreenOf(system, site, id) ?? throw new ArgumentException("no such interactable");
            SiteMenus.Open(id, at);
        }
        if (Flag(p, "close") == true) SiteMenus.Close();
        string? picked = null;
        if (p.TryGetProperty("pick", out var pick))
        {
            var at = SiteMenus.ScreenOf(system, site, pick.GetString() ?? "") ?? throw new ArgumentException("no such interactable");
            picked = SiteMenus.Pick(system, site, at) ?? (SiteMenus.LastBlockedAt != null ? "hidden by a wall" : "nothing");
        }
        return new JsonObject
        {
            ["screen"] = screen,
            ["picked"] = picked,
            ["open"] = SiteMenus.OpenId,
            ["lastPick"] = SiteMenus.LastPick,
            ["blockedAt"] = SiteMenus.LastBlockedAt,
            ["hint"] = SiteMenus.Hint,
            ["hintId"] = SiteMenus.HintId,
            ["dishControls"] = SiteMenus.OpenId == SiteMenus.DishId && ConsoleTrace.Enabled ? new JsonObject
            {
                ["altitude"] = ControlPoint("complex-dish-alt"),
                ["azimuth"] = ControlPoint("complex-dish-az"),
                ["stow"] = ControlPoint("complex-dish-0"),
                ["track"] = ControlPoint("complex-dish-1"),
                ["lights"] = ControlPoint("complex-dish-lights"),
            } : null,
        }.ToJsonString();
    }

    private static JsonArray? ControlPoint(string id)
    {
        if (!ConsoleTrace.Controls.TryGetValue(id, out var rect) || !rect.Visible || rect.Frame < ImGui.GetFrameCount() - 2)
            return null;
        var point = (rect.Min + rect.Max) * .5f - ImGui.GetMainViewport().Pos;
        return new JsonArray(point.X, point.Y);
    }

    [AgentCommand("complex.dish",
        Summary = "Aim the ground station dish by altitude above the horizon and azimuth clockwise from north. Stow points it up. "
            + "Track follows the controlled vehicle. Lights switches the observatory's night fixtures.",
        Params = ["altitude:number", "azimuth:number", "zenith:number - legacy angle from vertical", "stow:boolean", "track:boolean", "lights:boolean"])]
    internal static string Dish(string parameters)
    {
        var p = Parse(parameters);
        var system = System();
        var dish = system.Dish;
        var m = dish.Motion;
        bool hasAltitude = p.TryGetProperty("altitude", out var alt);
        bool hasAzimuth = p.TryGetProperty("azimuth", out var az);
        bool hasZenith = p.TryGetProperty("zenith", out var zen);
        if (hasAltitude || hasAzimuth || hasZenith)
        {
            double azimuth = hasAzimuth ? az.GetDouble() : m.TargetAzimuth;
            double altitude = hasAltitude ? alt.GetDouble() : hasZenith ? 90 - zen.GetDouble() : m.TargetAltitude;
            dish.AimAltitude(altitude, azimuth);
        }
        if (Flag(p, "stow") == true) dish.Stow();
        if (Flag(p, "track") is { } track) dish.Track(track);
        if (Flag(p, "lights") is { } lights) dish.LightsEnabled = lights;
        var report = dish.ReadStatus(system);
        return new JsonObject
        {
            ["altitude"] = Math.Round(m.Altitude, 3),
            ["azimuth"] = Math.Round(m.Azimuth, 3),
            ["zenith"] = Math.Round(m.Zenith, 3),
            ["targetAltitude"] = Math.Round(m.TargetAltitude, 3),
            ["targetAzimuth"] = Math.Round(m.TargetAzimuth, 3),
            ["targetZenith"] = Math.Round(m.TargetZenith, 3),
            ["moving"] = m.IsMoving,
            ["tracking"] = dish.Tracking,
            ["status"] = report.State.ToString(),
            ["target"] = report.Target,
            ["reason"] = report.Reason,
            ["requestedAltitude"] = report.Requested is { } sight ? Math.Round(sight.Altitude, 3) : null,
            ["requestedAzimuth"] = report.Requested is { } direction ? Math.Round(direction.Azimuth, 3) : null,
            ["reachableAltitude"] = report.Requested is { } reachable ? Math.Round(reachable.ReachableAltitude, 3) : null,
            ["reachableAzimuth"] = report.Requested is { } aim ? Math.Round(aim.Azimuth, 3) : null,
            ["lights"] = dish.LightsEnabled,
            ["lightsRendered"] = SiteRenderer.Current?.Lights.DishLightsSent ?? 0,
            ["beaconPosition"] = SiteRenderer.Current?.Lights.DishBeaconPosition is { } beacon
                ? new JsonArray(Math.Round(beacon.X, 3), Math.Round(beacon.Y, 3), Math.Round(beacon.Z, 3)) : null,
        }.ToJsonString();
    }

    private static LaunchComplexSystem System() =>
        LaunchComplexSystem.Current ?? throw new InvalidOperationException("the launch complex is not running");

    private static JsonElement Parse(string parameters) =>
        JsonDocument.Parse(string.IsNullOrWhiteSpace(parameters) ? "{}" : parameters).RootElement.Clone();

    private static bool? Flag(JsonElement p, string name) =>
        p.TryGetProperty(name, out var value) && value.ValueKind is JsonValueKind.True or JsonValueKind.False ? value.GetBoolean() : null;
}
