using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Brutal.Numerics;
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
        Summary = "Influenced's state: data folder, settings, brands and their logos (size, shape), place mode (logo, pose, hovered vessel), every placed logo (vessel, part, size, live) and the count on each vessel, the vehicle editor (open, design, its craft's logos), the last auto-brand and design results and any renderer error.")]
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
            // The current brand, so a check does not depend on which other brands sort first.
            ["currentBrand"] = runtime.Brands.Find(runtime.Settings.CurrentBrand) is { } current
                ? new JsonObject { ["name"] = current.Name, ["logoCount"] = current.Logos.Count }
                : null,
            ["placingActive"] = placement.Active,
            ["placing"] = placement.Active
                ? new JsonObject
                {
                    ["logo"] = $"{placement.Logo!.Brand}/{placement.Logo.FileName}",
                    ["rollDeg"] = placement.Pose.RollDeg, ["flipX"] = placement.Pose.FlipX,
                    ["flipY"] = placement.Pose.FlipY, ["size"] = placement.Pose.Size,
                    ["hover"] = placement.HoverVesselId, ["image"] = placement.ImageState.ToString(),
                }
                : null,
            ["windowVisible"] = runtime.Window.Visible,
            ["windowTab"] = runtime.Window.Tab.ToString(),
            // In game-window pixels, like ui and ui.pointer: ImGui's own count starts at the desktop corner.
            ["windowRect"] = new JsonArray(runtime.Window.LastRect.X - Brutal.ImGuiApi.ImGui.GetMainViewport().Pos.X,
                runtime.Window.LastRect.Y - Brutal.ImGuiApi.ImGui.GetMainViewport().Pos.Y,
                runtime.Window.LastRect.Z, runtime.Window.LastRect.W),
            ["thumbnails"] = runtime.Thumbnails.Count,
            ["loadingImages"] = runtime.Layer.LoadingImages,
            ["imageCacheFiles"] = Directory.Exists(runtime.ImageCacheDirectory)
                ? Directory.GetFiles(runtime.ImageCacheDirectory, "*.ktx2").Length : 0,
            ["thumbnailsInView"] = runtime.Thumbnails.InView,
            ["ui"] = new JsonObject(Ui.MainWindow.UiPoints.Select(kv =>
                new KeyValuePair<string, JsonNode?>(kv.Key, new JsonArray(Math.Round(kv.Value.X), Math.Round(kv.Value.Y))))),
            ["status"] = runtime.Window.Status,
            ["logos"] = new JsonArray(runtime.Layer.Logos.Select(l => (JsonNode)new JsonObject
            {
                ["id"] = l.Id, ["vehicle"] = l.VehicleId, ["part"] = l.Part?.Template.Id ?? l.PartTemplateId,
                ["logo"] = $"{l.Brand}/{l.LogoFile}", ["width"] = Math.Round(l.Width, 3),
                ["height"] = Math.Round(l.Height, 3), ["rollDeg"] = Math.Round(l.RollDeg, 2), ["flipX"] = l.FlipX,
                ["flipY"] = l.FlipY, ["auto"] = l.Auto, ["live"] = l.Live, ["image"] = l.ImageState.ToString(),
                ["frames"] = l.Atlas?.Frames ?? 1, ["frame"] = l.FrameIndex, ["animate"] = l.Animate,
                ["speed"] = l.AnimationSpeed, ["previewing"] = l.PreviewUntilFrame >= runtime.Layer.Frame,
                ["atlas"] = l.Atlas is { } atlas ? new JsonArray(atlas.Width, atlas.Height) : null,
                ["hidden"] = l.Hidden, ["treePath"] = string.Join(".", l.TreePath.Concat(l.SubPartPath)),
                ["position"] = new JsonArray(Math.Round(l.Position.X, 4), Math.Round(l.Position.Y, 4),
                    Math.Round(l.Position.Z, 4)),
                ["drawn"] = l.Live ? Drawn(l) : null,
                ["wrap"] = l.Wrapped ? Wrap(l) : null,
                ["screen"] = Screen(l),
            }).ToArray()),
            ["shape"] = DrawnShape(runtime.Layer.Logos),
            ["placedCount"] = runtime.Layer.Logos.Count,
            ["logosByVessel"] = new JsonObject(runtime.Layer.Logos.GroupBy(l => l.VehicleId).Select(g =>
                new KeyValuePair<string, JsonNode?>(g.Key, g.Count()))),
            ["liveCount"] = runtime.Layer.LiveCount,
            ["lastAutoBrand"] = runtime.LastAutoBrand,
            ["editor"] = EditorState(runtime),
            ["lastDesignEvent"] = runtime.Layer.LastDesignEvent,
            ["lastSaveEvent"] = runtime.Layer.LastSaveEvent,
            ["highlighted"] = runtime.Layer.Highlighted,
            ["logoPaneOverflow"] = Math.Round(runtime.Window.LogoPaneOverflow, 1),
            ["replacing"] = runtime.Placement.Replacing?.Id ?? 0,
            ["rendererError"] = runtime.Layer.LastError,
            ["gameProfiler"] = InfluencedProfiler.Report(),
        };
        return state.ToJsonString();
    }

    /// <summary>The vehicle editor as Influenced sees it: open, the craft's design name, its logos.</summary>
    private static JsonObject EditorState(InfluencedRuntime runtime)
    {
        var editor = InfluencedRuntime.EditorTarget()?.Editor;
        var logos = runtime.Layer.EditorLogos;
        return new JsonObject
        {
            ["open"] = editor != null,
            ["design"] = editor != null ? runtime.Layer.EditorDesignName(editor) : null,
            ["parts"] = editor?.EditingSpace.Parts?.Count ?? 0,
            ["logoCount"] = logos.Count,
            ["liveCount"] = logos.Count(l => l.Live),
            ["dropped"] = runtime.Layer.EditorLogosDropped,
            ["logosByPart"] = new JsonObject(logos.GroupBy(l => l.EditorPartId).Select(g =>
                new KeyValuePair<string, JsonNode?>(g.Key.ToString(System.Globalization.CultureInfo.InvariantCulture), g.Count()))),
            ["logos"] = new JsonArray(logos.Select(l => (JsonNode)new JsonObject
            {
                ["id"] = l.Id, ["part"] = l.Part?.Template.Id ?? l.PartTemplateId, ["partId"] = l.EditorPartId,
                ["sub"] = string.Join(".", l.SubPartPath),
                ["logo"] = $"{l.Brand}/{l.LogoFile}", ["auto"] = l.Auto, ["live"] = l.Live,
                ["hidden"] = l.Hidden, ["width"] = Math.Round(l.Width, 3), ["rollDeg"] = Math.Round(l.RollDeg, 2),
                ["position"] = new JsonArray(Math.Round(l.Position.X, 4), Math.Round(l.Position.Y, 4),
                    Math.Round(l.Position.Z, 4)),
                ["screen"] = Screen(l),
            }).ToArray()),
        };
    }

    [AgentCommand("influenced.setup",
        Summary = "Test setup: creates a brand (if missing) and copies every PNG of a folder into it, then applies any settings given. Returns influenced.state.",
        Params =
        [
            "brand:string - brand to create or fill",
            "imageDir:string - folder whose PNG and GIF files are copied into the brand (relative: to the game's user-data folder)",
            "touchImages:bool - mark the brand's images as just changed, so each is built again (cold cache) the next time a logo uses it",
            "copies:int - copy each image this many times (name-2.png, name-3.png, ...) to make a big brand (default 1)",
            "current:bool - make it the current brand",
            "autoApply:bool - the Auto apply brand setting",
            "level:string - Tasteful, Tacky or Influencer",
            "size:number - place-mode size in metres",
            "window:bool - show or hide the window",
            "tab:string - the window tab to show: Brands, Vessel or Settings",
            "windowPos:number[] - move the window's top-left corner to [x, y] pixels",
            "thumbScale:number - Thumb Size in font heights (the slider's value / font size)",
            "removeBrand:string - move this brand to brands/.trash first (test cleanup)",
        ])]
    internal static string Setup(string parameters)
    {
        var runtime = Runtime();
        var p = Parse(parameters);
        if (p["removeBrand"]?.GetValue<string>() is { Length: > 0 } removeName
            && runtime.Brands.Find(removeName) is { } removeBrand
            && !runtime.Brands.Delete(removeBrand, out var removeError))
            throw new InvalidOperationException(removeError);
        if (p["brand"]?.GetValue<string>() is { Length: > 0 } brandName)
        {
            if (runtime.Brands.Find(brandName) == null && runtime.Brands.Create(brandName, out var error) == null)
                throw new ArgumentException(error);
            var brand = runtime.Brands.Find(brandName)!;
            if (p["imageDir"]?.GetValue<string>() is { Length: > 0 } dir)
            {
                if (!Path.IsPathRooted(dir))
                    dir = Path.Combine(Constants.DocumentsFolderPath, dir);
                if (!Directory.Exists(dir))
                    throw new ArgumentException($"imageDir '{dir}' does not exist");
                var copies = Math.Max(1, p["copies"]?.GetValue<int>() ?? 1);
                foreach (var file in Directory.EnumerateFiles(dir))
                {
                    if (!LogoShape.IsImageFile(file))
                        continue;
                    for (var copy = 1; copy <= copies; copy++)
                    {
                        var name = copy == 1
                            ? Path.GetFileName(file)
                            : $"{Path.GetFileNameWithoutExtension(file)}-{copy}{Path.GetExtension(file)}";
                        var target = Path.Combine(brand.Directory, name);
                        if (!File.Exists(target))
                            File.Copy(file, target);
                    }
                }
                runtime.Brands.Refresh();
            }
            if (p["touchImages"]?.GetValue<bool>() == true)
            {
                var now = DateTime.UtcNow;
                foreach (var logo in brand.Logos)
                    File.SetLastWriteTimeUtc(logo.Path, now);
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
        if (p["thumbScale"] is { } thumbScale)
            runtime.Settings.ThumbnailScale = thumbScale.GetValue<double>();
        if (p["windowPos"] is JsonArray { Count: 2 } windowPos)
            runtime.Window.MoveTo(new float2(windowPos[0]!.GetValue<float>(), windowPos[1]!.GetValue<float>()));
        if (p["tab"]?.GetValue<string>() is { } tab)
            runtime.Window.RequestTab(Enum.Parse<Ui.WindowTab>(tab, ignoreCase: true));
        runtime.SaveSettings();
        return State();
    }

    [AgentCommand("influenced.brand",
        Summary = "Auto-brands the controlled vessel now (as at launch), or the craft in the vehicle editor while it is open, replacing its auto-placed logos. Returns the count, the time it took (ms), the message, the logo files used and sameLogos (true when they are exactly the ones it wore before).",
        Params = ["level:string - Tasteful, Tacky or Influencer (default: the setting)", "brand:string - brand (default: current)",
            "seed:int - the layout's random seed (default: a fresh one each time)"])]
    internal static string Brand(string parameters)
    {
        var runtime = Runtime();
        var p = Parse(parameters);
        var target = InfluencedRuntime.EditorTarget()
                     ?? BrandTarget.Of(Program.ControlledVehicle ?? throw new InvalidOperationException("no controlled vessel"));
        var brand = p["brand"]?.GetValue<string>() is { } name
            ? runtime.Brands.Find(name) ?? throw new ArgumentException($"no brand '{name}'")
            : null;
        var level = p["level"]?.GetValue<string>() is { } l ? ParseLevel(l) : (BrandingLevel?)null;
        var before = AutoLogoFiles(runtime, target);
        var seed = p["seed"]?.GetValue<int>();
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var count = runtime.AutoBrand(target, brand, level, seed);
        var ms = watch.Elapsed.TotalMilliseconds;
        var after = AutoLogoFiles(runtime, target);
        var used = new JsonArray();
        foreach (var file in after)
            used.Add(file);
        return new JsonObject
        {
            ["placed"] = count,
            ["ms"] = Math.Round(ms, 1),
            ["timings"] = AutoBrander.LastTimings,
            ["message"] = runtime.LastAutoBrand,
            ["logos"] = used,
            ["sameLogos"] = before.Count > 0 && before.SetEquals(after),
        }.ToJsonString();
    }

    [AgentCommand("influenced.coverage",
        Summary = "How much of a craft's hull its logos cover: samples the hull with rays from 12 directions round its long axis (HullSampler) and counts the samples some logo's projection box paints (inside the box, facing it past the decal shader's cutoff; transparent pixels count). Returns coverage (0 to 1), solid (the share inside the middle 80% of a logo where the hull faces it by at least 0.4, as the Influencer planner counts it), the sample and ray counts, the grid spacing, the time the scan took, per whole part (largest first) its samples and coverage, and worstPart (the least covered part with at least 100 samples).",
        Params = ["vehicle:string - vessel id (default: the editor's craft while it is open, else the controlled vessel)",
            "parts:int - how many parts to list (default 20)"])]
    internal static string Coverage(string parameters)
    {
        var runtime = Runtime();
        var p = Parse(parameters);
        var target = p["vehicle"]?.GetValue<string>() is { } id
            ? BrandTarget.Of(Universe.CurrentSystem?.Get(id) as Vehicle ?? throw new ArgumentException($"no vessel '{id}'"))
            : InfluencedRuntime.EditorTarget()
              ?? BrandTarget.Of(Program.ControlledVehicle ?? throw new InvalidOperationException("no controlled vessel"));
        if (target.Parts is not { } parts || !VesselGeometry.TryMeasure(parts, out var axes))
            throw new InvalidOperationException("could not measure the craft");
        var watch = System.Diagnostics.Stopwatch.StartNew();
        var scan = HullSampler.Scan(parts, axes);
        var scanMs = watch.Elapsed.TotalMilliseconds;

        var logos = new List<PlacedLogo>();
        runtime.Layer.LogosOn(target, logos);
        var boxes = new List<LogoBox>();
        var identity = double4x4.Identity;
        foreach (var logo in logos)
            if (!logo.Hidden && logo.Part is { } part
                && HullSampler.TryBox(logo, part.MatrixAsmb2Ego(in identity), out var box))
                boxes.Add(box);

        var perPart = new Dictionary<Part, (int Samples, int Covered)>();
        var covered = 0;
        var solid = 0;
        for (var i = 0; i < scan.Samples.Count; i++)
        {
            foreach (var box in boxes)
                if (HullCoverage.Covers(box, scan.Samples[i], InfluencerPlanner.SolidShare, InfluencerPlanner.SolidFacing))
                {
                    solid++;
                    break;
                }
            var hit = false;
            foreach (var box in boxes)
                if (HullCoverage.Covers(box, scan.Samples[i]))
                {
                    hit = true;
                    break;
                }
            var whole = HullSampler.Whole(scan.Parts[i]);
            perPart.TryGetValue(whole, out var tally);
            perPart[whole] = (tally.Samples + 1, tally.Covered + (hit ? 1 : 0));
            if (hit)
                covered++;
        }
        // The least covered part big enough to matter (100 samples is about a square metre at the measuring grid).
        var worst = perPart.Where(kv => kv.Value.Samples >= 100)
            .Select(kv => (Part: kv.Key, Coverage: (double)kv.Value.Covered / kv.Value.Samples))
            .DefaultIfEmpty().MinBy(w => w.Part == null ? 2.0 : w.Coverage);
        var list = new JsonArray();
        foreach (var (part, tally) in perPart.OrderByDescending(kv => kv.Value.Samples).Take(p["parts"]?.GetValue<int>() ?? 20))
            list.Add(new JsonObject
            {
                ["part"] = part.Template.Id,
                ["instance"] = part.InstanceId,
                ["samples"] = tally.Samples,
                ["coverage"] = Math.Round((double)tally.Covered / tally.Samples, 3),
            });
        return new JsonObject
        {
            ["coverage"] = scan.Samples.Count == 0 ? 0 : Math.Round((double)covered / scan.Samples.Count, 4),
            ["solid"] = scan.Samples.Count == 0 ? 0 : Math.Round((double)solid / scan.Samples.Count, 4),
            ["samples"] = scan.Samples.Count,
            ["covered"] = covered,
            ["logos"] = boxes.Count,
            ["rays"] = scan.Rays,
            ["spacing"] = Math.Round(scan.Spacing, 3),
            ["scanMs"] = Math.Round(scanMs, 1),
            ["length"] = Math.Round(axes.Length, 2),
            ["radius"] = Math.Round(axes.Radius, 2),
            ["worstPart"] = worst.Part == null ? null : new JsonObject
            {
                ["part"] = worst.Part.Template.Id,
                ["instance"] = worst.Part.InstanceId,
                ["coverage"] = Math.Round(worst.Coverage, 3),
            },
            ["parts"] = list,
        }.ToJsonString();
    }

    private static SortedSet<string> AutoLogoFiles(InfluencedRuntime runtime, BrandTarget target)
    {
        var files = new SortedSet<string>(StringComparer.OrdinalIgnoreCase);
        var logos = new List<PlacedLogo>();
        runtime.Layer.LogosOn(target, logos);
        foreach (var logo in logos)
            if (logo.Auto)
                files.Add($"{logo.Brand}/{logo.LogoFile}");
        return files;
    }

    [AgentCommand("influenced.clear",
        Summary = "Removes placed logos: those on one vessel, or every one (and every logo on the editor's craft).",
        Params = ["vehicle:string - vessel id (default: every vessel)"])]
    internal static string Clear(string parameters)
    {
        var runtime = Runtime();
        var p = Parse(parameters);
        runtime.Placement.Cancel();
        int removed;
        if (p["vehicle"]?.GetValue<string>() is { } id)
            removed = runtime.Layer.RemoveFromVehicle(id, autoOnly: false);
        else
        {
            removed = runtime.Layer.Logos.Count + runtime.Layer.EditorLogos.Count;
            runtime.Layer.Remove(runtime.Layer.Logos.Concat(runtime.Layer.EditorLogos).ToList());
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
        Params = ["key!:string - W, A, S, D, Q, E, R or Escape", "shift:bool - hold Shift"])]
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

    /// <summary>The live logo's box as drawn this frame: width and height in metres and the angle between its sides.</summary>
    /// <summary>Where a live logo's centre is on screen, in game-window pixels as <c>ui.pointer</c> takes them; null when off screen.</summary>
    private static JsonArray? Screen(PlacedLogo logo)
    {
        if (!logo.Live || logo.Part is not { } part || Program.GetMainCamera() is not { } camera)
            return null;
        double4x4 craft;
        if (logo.InEditor && Program.Editor is { } editor)
            craft = editor.EditingSpace.GetMatrixAsmb2Ego(camera);
        else if (logo.Vehicle is { } vehicle)
            craft = vehicle.GetMatrixAsmb2Ego(camera);
        else
            return null;
        var partMatrix = part.MatrixAsmb2Ego(in craft);
        var screen = camera.EgoToScreen(VesselGeometry.ToEgo(in partMatrix, logo.Position));
        return float.IsFinite(screen.X) && float.IsFinite(screen.Y)
            ? new JsonArray(Math.Round(screen.X), Math.Round(screen.Y))
            : null;
    }

    private static JsonObject Drawn(PlacedLogo logo)
    {
        var (w, h, skew) = Measure(logo);
        return new JsonObject { ["width"] = Math.Round(w, 3), ["height"] = Math.Round(h, 3), ["cornerDeg"] = Math.Round(90 - skew, 2) };
    }

    /// <summary>
    /// How far drawn logos stray from their stored size and shape: the worst relative size error and the worst corner
    /// away from 90 degrees, over every live logo. Non-zero when a part's scale leaks into the logo.
    /// </summary>
    private static JsonObject DrawnShape(System.Collections.Generic.IEnumerable<PlacedLogo> logos)
    {
        double worstSize = 0, worstSkew = 0;
        var live = 0;
        foreach (var logo in logos)
        {
            if (!logo.Live)
                continue;
            live++;
            var (w, h, skew) = Measure(logo);
            worstSize = Math.Max(worstSize, Math.Max(Math.Abs(w / logo.Width - 1), Math.Abs(h / logo.Height - 1)));
            worstSkew = Math.Max(worstSkew, Math.Abs(skew));
        }
        return new JsonObject { ["live"] = live, ["maxSizeError"] = Math.Round(worstSize, 4), ["maxSkewDeg"] = Math.Round(worstSkew, 3) };
    }

    /// <summary>A wrapped logo's cylinder: its centre on the axis (part frame), and as drawn: the radius in metres and the angle round it.</summary>
    private static JsonObject Wrap(PlacedLogo logo)
    {
        var json = new JsonObject
        {
            ["centre"] = new JsonArray(Math.Round(logo.WrapCentre.X, 4), Math.Round(logo.WrapCentre.Y, 4),
                Math.Round(logo.WrapCentre.Z, 4)),
            ["axis"] = new JsonArray(Math.Round(logo.WrapAxis.X, 4), Math.Round(logo.WrapAxis.Y, 4),
                Math.Round(logo.WrapAxis.Z, 4)),
            ["drawnWrapped"] = logo.Draw.Wrap.On,
        };
        if (logo.Live && logo.Draw.Wrap.On)
        {
            var m = logo.Draw.EgoToDecal;
            var scale = new double3(m.X.X, m.X.Y, m.X.Z).Length();
            json["radius"] = scale > 0 ? Math.Round(1 / scale, 3) : null;
            var w = logo.Draw.Wrap;
            json["box"] = new JsonArray(Math.Round(w.BoxMin.X, 3), Math.Round(w.BoxMin.Y, 3), Math.Round(w.BoxMin.Z, 3),
                Math.Round(w.BoxMax.X, 3), Math.Round(w.BoxMax.Y, 3), Math.Round(w.BoxMax.Z, 3));
            json["thickness"] = Math.Round(w.BoxMin.W, 3);
            json["arcDeg"] = Math.Round(2 * 0.5 / Math.Max(1e-9, Math.Abs(w.Sheet.X)) * 180 / Math.PI, 1);
        }
        return json;
    }

    private static (double Width, double Height, double SkewDeg) Measure(PlacedLogo logo)
    {
        var m = logo.Draw.DecalToEgo;
        double3 x = new(m.X.X, m.X.Y, m.X.Z), y = new(m.Y.X, m.Y.Y, m.Y.Z);
        var w = x.Length();
        var h = y.Length();
        var cos = w > 0 && h > 0 ? double3.Dot(x, y) / (w * h) : 0;
        return (w, h, 90.0 - Math.Acos(Math.Clamp(cos, -1, 1)) * 180.0 / Math.PI);
    }

    private static BrandingLevel ParseLevel(string text)
        => BrandingLevels.TryParse(text, out var level)
            ? level
            : throw new ArgumentException($"level must be Tasteful, Tacky or Influencer, not '{text}'");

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
