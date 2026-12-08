using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using KSA;
using MeowSci.Influenced.Core;

namespace MeowSci.Influenced.Game;

// [AgentCommand] is the harness's source-shared attribute (harness/sdk/AgentHooks.props): the mod references no
// harness. A harness that is present finds these by the attribute's name and calls them on the main thread, passing
// the call's parameters as JSON text and taking JSON text back. Without a harness they are never called.

/// <summary>What a test run can ask and tell Influenced (docs/game-tests.md).</summary>
internal static class AgentCommands
{
    [AgentCommand("influenced.state",
        Summary = "Influenced's state: data folder, settings, brands and their logos (size, shape), place mode (logo, pose, hovered vessel), every placed logo (vessel, part, size, live), the last auto-brand result and any renderer error.")]
    internal static string State()
    {
        var runtime = Runtime();
        var placement = runtime.Placement;
        var state = new JsonObject
        {
            ["dataDirectory"] = runtime.DataDirectory,
            ["settings"] = JsonNode.Parse(JsonSerializer.Serialize(runtime.Settings)),
            ["brands"] = new JsonArray(runtime.Brands.Brands.Select(b => (JsonNode)new JsonObject
            {
                ["name"] = b.Name,
                ["logoCount"] = b.Logos.Count,
                ["logos"] = new JsonArray(b.Logos.Select(l => (JsonNode)new JsonObject
                {
                    ["file"] = l.FileName, ["width"] = l.Width, ["height"] = l.Height,
                    ["chosen"] = l.Chosen.ToString(), ["orientation"] = l.Orientation.ToString(),
                }).ToArray()),
            }).ToArray()),
            ["placingActive"] = placement.Active,
            ["placing"] = placement.Active
                ? new JsonObject
                {
                    ["logo"] = $"{placement.Logo!.Brand}/{placement.Logo.FileName}",
                    ["rollDeg"] = placement.Pose.RollDeg, ["flipX"] = placement.Pose.FlipX,
                    ["flipY"] = placement.Pose.FlipY, ["size"] = placement.Pose.Size,
                    ["hover"] = placement.HoverVesselId,
                }
                : null,
            ["windowVisible"] = runtime.Window.Visible,
            ["status"] = runtime.Window.Status,
            ["logos"] = new JsonArray(runtime.Layer.Logos.Select(l => (JsonNode)new JsonObject
            {
                ["id"] = l.Id, ["vehicle"] = l.VehicleId, ["part"] = l.Part?.Template.Id ?? l.PartTemplateId,
                ["logo"] = $"{l.Brand}/{l.LogoFile}", ["width"] = Math.Round(l.Width, 3),
                ["height"] = Math.Round(l.Height, 3), ["rollDeg"] = Math.Round(l.RollDeg, 2), ["flipX"] = l.FlipX,
                ["flipY"] = l.FlipY, ["auto"] = l.Auto, ["live"] = l.Live, ["image"] = l.ImageState.ToString(),
            }).ToArray()),
            ["placedCount"] = runtime.Layer.Logos.Count,
            ["liveCount"] = runtime.Layer.LiveCount,
            ["lastAutoBrand"] = runtime.LastAutoBrand,
            ["rendererError"] = runtime.Layer.LastError,
        };
        return state.ToJsonString();
    }

    [AgentCommand("influenced.setup",
        Summary = "Test setup: creates a brand (if missing) and copies every PNG of a folder into it, then applies any settings given. Returns influenced.state.",
        Params =
        [
            "brand:string - brand to create or fill",
            "pngDir:string - folder whose *.png files are copied into the brand (relative: to the game's user-data folder)",
            "current:bool - make it the current brand",
            "autoApply:bool - the Auto apply brand setting",
            "level:string - Tasteful, NotTasteful or Influencer",
            "size:number - place-mode size in metres",
            "window:bool - show or hide the window",
        ])]
    internal static string Setup(string parameters)
    {
        var runtime = Runtime();
        var p = Parse(parameters);
        if (p["brand"]?.GetValue<string>() is { Length: > 0 } brandName)
        {
            if (runtime.Brands.Find(brandName) == null && runtime.Brands.Create(brandName, out var error) == null)
                throw new ArgumentException(error);
            var brand = runtime.Brands.Find(brandName)!;
            if (p["pngDir"]?.GetValue<string>() is { Length: > 0 } dir)
            {
                if (!Path.IsPathRooted(dir))
                    dir = Path.Combine(Constants.DocumentsFolderPath, dir);
                if (!Directory.Exists(dir))
                    throw new ArgumentException($"pngDir '{dir}' does not exist");
                foreach (var file in Directory.EnumerateFiles(dir, "*.png"))
                {
                    var target = Path.Combine(brand.Directory, Path.GetFileName(file));
                    if (!File.Exists(target))
                        File.Copy(file, target);
                }
                runtime.Brands.Refresh();
            }
            if (p["current"]?.GetValue<bool>() == true)
                runtime.Settings.CurrentBrand = brandName;
        }
        if (p["autoApply"] is { } auto)
            runtime.Settings.AutoApplyEnabled = auto.GetValue<bool>();
        if (p["level"]?.GetValue<string>() is { } level)
            runtime.Settings.AutoApplyLevel = ParseLevel(level);
        if (p["size"] is { } size)
            runtime.Settings.PlaceSizeMetres = size.GetValue<double>();
        if (p["window"] is { } window)
            runtime.Window.Visible = window.GetValue<bool>();
        runtime.SaveSettings();
        return State();
    }

    [AgentCommand("influenced.brand",
        Summary = "Auto-brands the controlled vessel now (as at launch), replacing its auto-placed logos. Returns the count and message.",
        Params = ["level:string - Tasteful, NotTasteful or Influencer (default: the setting)", "brand:string - brand (default: current)"])]
    internal static string Brand(string parameters)
    {
        var runtime = Runtime();
        var p = Parse(parameters);
        var vehicle = Program.ControlledVehicle ?? throw new InvalidOperationException("no controlled vessel");
        var brand = p["brand"]?.GetValue<string>() is { } name
            ? runtime.Brands.Find(name) ?? throw new ArgumentException($"no brand '{name}'")
            : null;
        var level = p["level"]?.GetValue<string>() is { } l ? ParseLevel(l) : (BrandingLevel?)null;
        var count = runtime.AutoBrand(vehicle, brand, level);
        return new JsonObject { ["placed"] = count, ["message"] = runtime.LastAutoBrand }.ToJsonString();
    }

    [AgentCommand("influenced.clear",
        Summary = "Removes placed logos: those on one vessel, or every one.",
        Params = ["vehicle:string - vessel id (default: every vessel)"])]
    internal static string Clear(string parameters)
    {
        var runtime = Runtime();
        var p = Parse(parameters);
        int removed;
        if (p["vehicle"]?.GetValue<string>() is { } id)
            removed = runtime.Layer.RemoveFromVehicle(id, autoOnly: false);
        else
        {
            removed = runtime.Layer.Logos.Count;
            runtime.Layer.Remove(runtime.Layer.Logos.ToList());
        }
        return new JsonObject { ["removed"] = removed }.ToJsonString();
    }

    [AgentCommand("influenced.place",
        Summary = "Starts place mode with a logo, as clicking its thumbnail does (the window hides). Move the pointer with ui.pointer, press keys with ui.keys, click to place.",
        Params = ["logo!:string - file name of a logo of the brand", "brand:string - brand (default: current)"])]
    internal static string Place(string parameters)
    {
        var runtime = Runtime();
        var p = Parse(parameters);
        var brandName = p["brand"]?.GetValue<string>() ?? runtime.Settings.CurrentBrand;
        var brand = runtime.Brands.Find(brandName) ?? throw new ArgumentException($"no brand '{brandName}'");
        var file = p["logo"]?.GetValue<string>() ?? throw new ArgumentException("logo is required");
        var logo = brand.Logos.FirstOrDefault(l => string.Equals(l.FileName, file, StringComparison.OrdinalIgnoreCase))
                   ?? throw new ArgumentException($"no logo '{file}' in {brand.Name}");
        runtime.Placement.Begin(logo);
        return State();
    }

    [AgentCommand("influenced.key",
        Summary = "Presses and releases a key through the game's own key dispatch (GameSettings.OnKeyAll), as a keyboard would, so place mode's key hook is what answers. Returns whether the press was swallowed and influenced.state.",
        Params = ["key!:string - W, A, S, D, Q, E or Escape", "shift:bool - hold Shift"])]
    internal static string Key(string parameters)
    {
        var p = Parse(parameters);
        var name = p["key"]?.GetValue<string>() ?? throw new ArgumentException("key is required");
        if (!Enum.TryParse<Brutal.GlfwApi.GlfwKey>(name, ignoreCase: true, out var key))
            throw new ArgumentException($"unknown key '{name}'");
        var mods = p["shift"]?.GetValue<bool>() == true ? Brutal.GlfwApi.GlfwModifier.Shift : default;
        var window = Program.GetWindow();
        var swallowed = GameSettings.OnKeyAll(new RenderCore.Input.GlfwKeyEvent(window, Brutal.GlfwApi.GlfwKeyAction.Press, key, mods));
        GameSettings.OnKeyAll(new RenderCore.Input.GlfwKeyEvent(window, Brutal.GlfwApi.GlfwKeyAction.Release, key, mods));
        var state = JsonNode.Parse(State())!.AsObject();
        state["swallowed"] = swallowed;
        return state.ToJsonString();
    }

    private static BrandingLevel ParseLevel(string text)
        => Enum.TryParse<BrandingLevel>(text.Replace(" ", ""), ignoreCase: true, out var level)
            ? level
            : throw new ArgumentException($"level must be Tasteful, NotTasteful or Influencer, not '{text}'");

    private static JsonObject Parse(string parameters)
    {
        if (string.IsNullOrWhiteSpace(parameters))
            return new JsonObject();
        try { return JsonNode.Parse(parameters) as JsonObject ?? new JsonObject(); }
        catch (JsonException ex) { throw new ArgumentException($"parameters are not JSON: {ex.Message}"); }
    }

    private static InfluencedRuntime Runtime() =>
        Mod.Runtime ?? throw new InvalidOperationException(
            "influenced is not running: " + (Mod.StartupError ?? "it has not started or was unloaded"));
}
