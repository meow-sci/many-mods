using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using Brutal.Numerics;
using KSA;
using MeowSci.BlinkyLib;
using MeowSci.FreeFallinLib;
using MeowSci.HumbleArteestLib;
using MeowSci.ItsSoShinyLib;
using MeowSci.KitchenSinkLib;
using MeowSci.KsaAbstractions;
using MeowSci.ThugLife;
using MeowSci.ThugLifeLib;

namespace MeowSci.Unscience;

// Render-side features 6067 touched: Vehicle Paint, the part render filter's owners (Blinky, Its So Shiny, capsule
// glass), Free Fallin's canopy projection and Thug Life's quads. See AgentCommands.cs for how the harness calls these.
internal static partial class AgentCommands
{
    [AgentCommand("unscience.paint",
        Summary = "Humble Arteest's Vehicle Paint, driven as its panel does: Enable/Disable the paint shaders, blend mode, Paint All with a colour, paint every paintable part of a vehicle, Clear all. Returns active, last error, the seams patched of those required, patched compiles in total and per target shader file (mainViewCompiled: MeshNormalIndirect.frag, the 6067 deferred main view; forwardCompiled: MeshIndirect.frag, secondary views and portraits), painted parts and types, the global switch and colour, and the paint bit shift.",
        Params = ["enable:bool - Enable (true) or Disable (false) the paint shaders",
            "blend:string - Multiply, Tint or Replace",
            "all:bool - Paint All on or off", "allColor:array - [r, g, b] 0..1 for Paint All",
            "paintVehicle:array - [r, g, b]: paint every paintable part of the vehicle this colour",
            "vehicle:string - for paintVehicle (default: the controlled vehicle)",
            "clear:bool - Clear all paint first"])]
    internal static string Paint(string parameters)
    {
        var args = Parse(parameters);
        if (Bool(args, "clear") == true) VehiclePaint.ClearAllPaint();
        if (Text(args, "blend") is { } blend)
            VehiclePaint.BlendMode = Enum.TryParse<PaintBlendMode>(blend, true, out var mode)
                ? mode : throw new ArgumentException($"no blend mode '{blend}' (Multiply, Tint, Replace)");
        if (Color(args, "allColor") is { } allColor) VehiclePaint.GlobalColor = allColor;
        if (Bool(args, "all") is { } all) VehiclePaint.GlobalEnabled = all;
        int painted = 0;
        if (Color(args, "paintVehicle") is { } color)
        {
            // Every part and subpart, as the panel's vehicle groups list them: the models sit on subparts.
            foreach (var part in PartHelpers.GetAllParts(FindVehicle(args)))
            {
                if (!PaintTargets.IsPaintable(part)) continue;
                VehiclePaint.SetPart(part, color);
                painted++;
            }
        }
        string? enableError = null;
        if (Bool(args, "enable") is { } enable)
        {
            if (!enable) VehiclePaint.Disable();
            else if (!VehiclePaint.Enable()) enableError = VehiclePaint.LastError ?? "Could not arm the paint shaders.";
        }
        var compiled = new JsonObject();
        foreach (var file in VehiclePaintShaders.TargetFiles)
            compiled[file] = VehiclePaintShaders.CompiledFiles.Contains(file);
        return new JsonObject
        {
            ["active"] = VehiclePaint.Active,
            ["enableError"] = enableError,
            ["lastError"] = VehiclePaint.LastError,
            ["patches"] = VehiclePaintPatches.AppliedPatchCount,
            ["requiredPatches"] = VehiclePaintPatches.RequiredPatchCount,
            ["compileCount"] = VehiclePaintShaders.CompileCount,
            ["compiled"] = compiled,
            ["mainViewCompiled"] = VehiclePaintShaders.CompiledFiles.Contains("MeshNormalIndirect.frag"),
            ["forwardCompiled"] = VehiclePaintShaders.CompiledFiles.Contains("MeshIndirect.frag"),
            ["requiredTargetsCompiled"] = VehiclePaintShaders.TargetFiles.Take(VehiclePaintShaders.RequiredTargetCount)
                .All(VehiclePaintShaders.CompiledFiles.Contains),
            ["blend"] = VehiclePaint.BlendMode.ToString(),
            ["all"] = VehiclePaint.GlobalEnabled,
            ["allColor"] = Numbers(VehiclePaint.GlobalColor),
            ["paintedNow"] = painted,
            ["paintedParts"] = VehiclePaint.PaintedPartCount,
            ["paintedTypes"] = VehiclePaint.PaintedTemplates.Count,
            ["bitShift"] = VehiclePaint.PaintBitShift,
        }.ToJsonString();
    }

    [AgentCommand("unscience.blinky",
        Summary = "Blinky's LCD grids, driven as its panel does: Build a grid of pixel engines on a vehicle, light a pattern (each lit pixel ignites the vehicle unless it has no signal), Turn Off, Destroy, and the Render Pixel Parts switch. Returns every grid (vehicle, name, cols, rows, owned parts, lit pixels), the vehicle's authority, signal, ignition and throttle, Require Signal, ignitions requested and held back for lack of signal (KSA 6054), and the render filter's counters.",
        Params = ["vehicle:string - vehicle id (default: the controlled vehicle)", "grid:string - grid name (default 'agent')",
            "build:bool - build an 8 x 8 grid with the panel's defaults", "cols:int - with build (default 8)", "rows:int - with build (default 8)",
            "pattern:string - allOn, checkerboard, rows or cols", "off:bool - Turn Off", "destroy:bool - remove the grid's parts",
            "renderPixels:bool - Render Pixel Parts (show the engine meshes)"])]
    internal static string Blinky(string parameters)
    {
        var args = Parse(parameters);
        string grid = Text(args, "grid") ?? "agent";
        string? error = null;
        if (Bool(args, "renderPixels") is { } render) BlinkyPatchState.RenderPixelParts = render;
        bool needsVehicle = Bool(args, "build") == true || Text(args, "pattern") != null
            || Bool(args, "off") == true || Bool(args, "destroy") == true;
        Vehicle? vehicle = needsVehicle || Text(args, "vehicle") != null ? FindVehicle(args) : Program.ControlledVehicle;
        if (vehicle != null && Bool(args, "build") == true)
        {
            if (!PixelGrid.IsValidGridName(grid)) throw new ArgumentException($"'{grid}' is not a valid grid name");
            var built = LcdGridBuilder.BuildGrid(vehicle, grid, new LcdGridConfig
            {
                Width = Int(args, "cols") ?? 8, Height = Int(args, "rows") ?? 8, Spacing = 5.0f,
                OffsetX = 0f, OffsetY = 0f, OffsetZ = 0f, PartScale = 0.010f,
                EnginePartId = "CorePropulsionA_Prefab_EngineA3", Layout = GridLayout.Flat,
            });
            if (built != null) BlinkyGridManager.Register(vehicle, grid, built);
            else error = "Build failed (see the game log)";
        }
        if (vehicle != null && Text(args, "pattern") is { } pattern)
        {
            Func<(int row, int col), bool> selector = pattern.ToLowerInvariant() switch
            {
                "allon" => PixelPatterns.AllOn,
                "checkerboard" => PixelPatterns.Checkerboard,
                "rows" => PixelPatterns.AlternatingRows,
                "cols" => PixelPatterns.AlternatingCols,
                _ => throw new ArgumentException($"no pattern '{pattern}' (allOn, checkerboard, rows, cols)"),
            };
            if (!BlinkyGridManager.ApplyPattern(vehicle.Id, grid, selector)) error = $"no grid '{grid}' on {vehicle.Id}";
        }
        if (vehicle != null && Bool(args, "off") == true && !BlinkyGridManager.TurnOff(vehicle.Id, grid))
            error = $"no grid '{grid}' on {vehicle.Id}";
        if (vehicle != null && Bool(args, "destroy") == true)
        {
            if (BlinkyGridManager.Get(vehicle.Id, grid) is { } state)
            {
                LcdGridBuilder.DestroyGrid(vehicle, state.BlinkyGrid);
                BlinkyGridManager.Unregister(vehicle.Id, grid);
            }
            else error = $"no grid '{grid}' on {vehicle.Id}";
        }
        return new JsonObject
        {
            ["error"] = error,
            ["renderPixels"] = BlinkyPatchState.RenderPixelParts,
            ["grids"] = new JsonArray(BlinkyGridManager.Grids.Values.Select(g => (JsonNode)new JsonObject
            {
                ["vehicle"] = g.VehicleId,
                ["name"] = g.GridName,
                ["cols"] = g.BlinkyGrid.Grid.Cols,
                ["rows"] = g.BlinkyGrid.Grid.Rows,
                ["ownedParts"] = g.BlinkyGrid.OwnedParts.Count,
                ["lit"] = g.ActivePixelCount,
            }).ToArray()),
            ["vehicle"] = vehicle == null ? null : ControlState(vehicle),
            ["ignitions"] = BlinkyGridManager.Ignitions,
            ["ignitionsHeldWithoutSignal"] = BlinkyGridManager.IgnitionsHeldWithoutSignal,
            ["filter"] = JsonNode.Parse(Filter("")),
        }.ToJsonString();
    }

    [AgentCommand("unscience.shiny",
        Summary = "Its So Shiny's light grids, driven as its panel does: Build a grid of lights on a vehicle, light a pattern, Turn Off, Destroy, and the Render Shiny Parts switch (unlit lights are hidden through the shared render filter). Returns every grid (vehicle, name, cols, rows, owned parts, lit) and the render filter's counters.",
        Params = ["vehicle:string - vehicle id (default: the controlled vehicle)", "grid:string - grid name (default 'agent')",
            "build:bool - build a grid with the panel's defaults", "cols:int - with build (default 8)", "rows:int - with build (default 8)",
            "color:array - [r, g, b] with build (default [1, 0.8, 0.2])", "intensity:float - with build (default 5)",
            "pattern:string - allOn, checkerboard, rows or cols", "off:bool - Turn Off", "destroy:bool - remove the grid's parts",
            "renderParts:bool - Render Shiny Parts (show unlit lights too)"])]
    internal static string Shiny(string parameters)
    {
        var args = Parse(parameters);
        string grid = Text(args, "grid") ?? "agent";
        string? error = null;
        if (Bool(args, "renderParts") is { } render) ShinyPatchState.RenderShinyParts = render;
        bool needsVehicle = Bool(args, "build") == true || Text(args, "pattern") != null
            || Bool(args, "off") == true || Bool(args, "destroy") == true;
        Vehicle? vehicle = needsVehicle || Text(args, "vehicle") != null ? FindVehicle(args) : Program.ControlledVehicle;
        if (vehicle != null && Bool(args, "build") == true)
        {
            if (!ShinyPixelGrid.IsValidGridName(grid)) throw new ArgumentException($"'{grid}' is not a valid grid name");
            var built = ShinyGridBuilder.BuildGrid(vehicle, grid, new ShinyGridConfig
            {
                Width = Int(args, "cols") ?? 8, Height = Int(args, "rows") ?? 8, Layout = ShinyGridLayout.Flat,
            });
            if (built != null)
                ShinyGridManager.Register(vehicle, grid, built, Color(args, "color") ?? new float3(1f, 0.8f, 0.2f),
                    (float)(Double(args, "intensity") ?? 5));
            else error = "Build failed (see the game log)";
        }
        if (vehicle != null && Text(args, "pattern") is { } pattern)
        {
            Func<(int row, int col), bool> selector = pattern.ToLowerInvariant() switch
            {
                "allon" => ShinyPixelPatterns.AllOn,
                "checkerboard" => ShinyPixelPatterns.Checkerboard,
                "rows" => ShinyPixelPatterns.AlternatingRows,
                "cols" => ShinyPixelPatterns.AlternatingCols,
                _ => throw new ArgumentException($"no pattern '{pattern}' (allOn, checkerboard, rows, cols)"),
            };
            if (!ShinyGridManager.ApplyPattern(vehicle.Id, grid, selector)) error = $"no grid '{grid}' on {vehicle.Id}";
        }
        if (vehicle != null && Bool(args, "off") == true && !ShinyGridManager.TurnOff(vehicle.Id, grid))
            error = $"no grid '{grid}' on {vehicle.Id}";
        if (vehicle != null && Bool(args, "destroy") == true)
        {
            if (ShinyGridManager.Get(vehicle.Id, grid) is { } state)
            {
                ShinyGridBuilder.DestroyGrid(vehicle, state.ShinyGrid);
                ShinyGridManager.Unregister(vehicle.Id, grid);
            }
            else error = $"no grid '{grid}' on {vehicle.Id}";
        }
        return new JsonObject
        {
            ["error"] = error,
            ["renderParts"] = ShinyPatchState.RenderShinyParts,
            ["grids"] = new JsonArray(ShinyGridManager.Grids.Values.Select(g => (JsonNode)new JsonObject
            {
                ["vehicle"] = g.VehicleId,
                ["name"] = g.GridName,
                ["cols"] = g.ShinyGrid.Grid.Cols,
                ["rows"] = g.ShinyGrid.Grid.Rows,
                ["ownedParts"] = g.ShinyGrid.OwnedParts.Count,
                ["lit"] = g.ActivePixels.Count,
            }).ToArray()),
            ["filter"] = JsonNode.Parse(Filter("")),
        }.ToJsonString();
    }

    [AgentCommand("unscience.capsuleGlass",
        Summary = "Kitchen Sink's capsule glass experiment (hides the stock medium capsule's opaque window models through the shared render filter so the IVA glass shows): switch it as the panel's checkbox does. Returns enabled, available, whether the IVA force-render patches are installed and in effect, and the render filter's counters.",
        Params = ["enabled:bool - switch the experiment"])]
    internal static string CapsuleGlass(string parameters)
    {
        var args = Parse(parameters);
        if (Bool(args, "enabled") is { } enabled) CapsuleGlassExperiment.SetEnabled(enabled);
        return new JsonObject
        {
            ["enabled"] = CapsuleGlassExperiment.Enabled,
            ["available"] = CapsuleGlassExperiment.IsAvailable,
            ["ivaForceRenderInstalled"] = IvaForceRender.IsInstalled,
            ["ivaForceRenderEffective"] = IvaForceRender.EffectiveEnabled,
            ["filter"] = JsonNode.Parse(Filter("")),
        }.ToJsonString();
    }

    [AgentCommand("unscience.freeFallin",
        Summary = "Free Fallin's parachute canopy material, driven as its panel does: pick a texture mode (Stock, Replace, FullCanopy, CenterDecal), a PNG from the shared library and a tint, then Apply; or Restore Stock. Returns the panel's status line, whether the projection shaders are available and which reached the renderer (skinned vertex, forward ModelPbr.frag, and the 6067 deferred pre-pass ModelNormal.frag), whether a custom material is applied and its mode, and how many deployed canopies have been seen drawing.",
        Params = ["mode:string - Stock, Replace, FullCanopy or CenterDecal; applies", "texture:string - a PNG file name in the shared PNG library",
            "tint:array - [r, g, b] 0..1", "restore:bool - Restore Stock",
            "deploy:bool - deploy every parachute on the vehicle now, as its part menu's Deploy does",
            "vehicle:string - for deploy and chutes (default: the controlled vehicle)"])]
    internal static string FreeFallin(string parameters)
    {
        var args = Parse(parameters);
        var submod = RequireSubmod<FreeFallinSubmod>();
        if (Bool(args, "restore") == true) FreeFallinPatches.RestoreStock();
        if (Text(args, "mode") is { } modeText)
        {
            var mode = Enum.TryParse<CanopyTextureMode>(modeText, true, out var parsed)
                ? parsed : throw new ArgumentException($"no mode '{modeText}' (Stock, Replace, FullCanopy, CenterDecal)");
            float4? tint = Color(args, "tint") is { } c ? new float4(c.X, c.Y, c.Z, 1f) : null;
            submod.ApplyFromAgent(mode, Text(args, "texture"), tint);
        }
        var chutes = Program.ControlledVehicle == null && Text(args, "vehicle") == null
            ? Array.Empty<Parachute>() : FindVehicle(args).Parts.Modules.Get<Parachute>().ToArray();
        if (Bool(args, "deploy") == true)
        {
            if (chutes.Length == 0) throw new InvalidOperationException("the vehicle has no parachute");
            foreach (var chute in chutes) chute.Deploy();
        }
        var compiled = CanopyProjectionShaders.Compiled;
        return new JsonObject
        {
            ["message"] = submod.Message,
            ["shadersAvailable"] = CanopyProjectionShaders.Available,
            ["shaderError"] = CanopyProjectionShaders.LastError,
            ["compiled"] = new JsonObject
            {
                ["skinnedVertex"] = compiled.SkinnedVertex,
                ["modelPbr"] = compiled.PbrFragment,
                ["modelNormal"] = compiled.NormalFragment,
            },
            ["applied"] = CanopyMaterialController.Enabled,
            ["mode"] = CanopyMaterialController.AppliedSettings?.TextureMode.ToString(),
            ["texture"] = CanopyMaterialController.AppliedSettings?.TextureName,
            ["canopiesSeen"] = FreeFallinPatches.ObservedCount,
            ["chutes"] = Strings(chutes.Select(c => c.State.ToString())),
            ["pngs"] = Strings(PngLibrary.Scan()),
        }.ToJsonString();
    }

    [AgentCommand("unscience.thugLife",
        Summary = "Thug Life's sunglasses: on a kitten as the panel's 'animate thug' button does (they slide onto the face), or anchored to a vehicle's root part as Create does with the panel's default pose; or remove them all. Returns the renderer's readiness and last error, every pair (vehicle, part, visible, sliding), and since start the quads drawn, those skipped inside the wearer's own reflection probe (KSA 6016) and those skipped because the render target changed (MSAA).",
        Params = ["vehicle:string - vehicle or kitten id (default: the controlled vehicle)",
            "wear:bool - put sunglasses on it (a kitten gets the animated preset)", "clear:bool - remove every pair"])]
    internal static string ThugLife(string parameters)
    {
        var args = Parse(parameters);
        var manager = ThugLifeRenderManager.Instance ?? throw new InvalidOperationException("Thug Life's renderer is not up");
        string? error = null;
        if (Bool(args, "clear") == true)
            foreach (var entry in manager.Entries.ToArray()) manager.Remove(entry);
        if (Bool(args, "wear") == true)
        {
            var vehicle = FindVehicle(args);
            if (KittenGlassesPreset.IsKitten(vehicle))
                error = RequireSubmod<ThugLifeSubmod>().WearKittenGlasses(vehicle);
            else if (!manager.Add(new ThugLifeEntry { Vehicle = vehicle, Part = vehicle.Parts.Root, Visible = true }))
                error = manager.LastError ?? "thug-life renderer is unavailable.";
        }
        return new JsonObject
        {
            ["error"] = error,
            ["ready"] = manager.IsReady,
            ["gpuReady"] = manager.IsGpuReady,
            ["lastError"] = manager.LastError,
            ["pairs"] = new JsonArray(manager.Entries.Select(e => (JsonNode)new JsonObject
            {
                ["vehicle"] = e.Vehicle?.Id,
                ["part"] = e.Part?.Id,
                ["visible"] = e.Visible,
                ["sliding"] = e.Slide is { IsDone: false },
                ["position"] = Numbers(e.Position),
            }).ToArray()),
            ["draws"] = ThugLifeQuadRenderer.Draws,
            ["probeSkips"] = ThugLifeQuadRenderer.ProbeSkips,
            ["targetMismatches"] = ThugLifeQuadRenderer.TargetMismatches,
        }.ToJsonString();
    }

    /// <summary>A vehicle's control state as the 6067 comms rules see it.</summary>
    private static JsonObject ControlState(Vehicle vehicle) => new()
    {
        ["id"] = vehicle.Id,
        ["authority"] = vehicle.Authority.ToString(),
        ["noSignalHold"] = vehicle.Authority is ControlAuthority.AttitudeOnly or ControlAuthority.UploadedBurnsOnly,
        ["signal"] = vehicle.Signal.Status.ToString(),
        ["requireSignal"] = Universe.Rules.RequireSignal,
        ["ignited"] = vehicle.IsSet(VehicleEngine.MainIgnite, false),
        ["throttle"] = Math.Round(vehicle.GetManualThrottle(), 3),
    };
}
