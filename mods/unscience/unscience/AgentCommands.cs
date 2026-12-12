using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.HumbleArteestLib;
using MeowSci.KsaAbstractions;
using MeowSci.ThugLife;

namespace MeowSci.Unscience;

// [AgentCommand] is the harness's source-shared attribute (harness/sdk/AgentHooks.props): the mod references no
// harness. A harness that is present finds these by the attribute's name when all mods have loaded and calls them
// on the main thread at the simulation point, passing the call's parameters as JSON text and taking JSON text back.
// Without a harness they are never called. They live in the entry assembly, the one assembly the bridge is sure to
// have loaded when it scans, and drive each submod through the same calls its panel makes (docs/game-tests.md).

/// <summary>What a test run can ask and tell the unscience suite (docs/game-tests.md).</summary>
internal static partial class AgentCommands
{
    [AgentCommand("unscience.state",
        Summary = "The suite's readiness: initialized, every submod (name, panel visible, panels rendered, caught Update/render errors, last error), the Harmony startup report (attempted, completed, failed groups with their errors), how many game methods carry an unscience patch, and the shared seams' flags: PartRenderFilter installed/operational/owners, Vehicle Paint seams, Free Fallin readiness, Thug Life renderer. ready is true when all of those are healthy; problems lists what is not.")]
    internal static string State()
    {
        var mod = RequireMod();
        var report = Patcher.LastReport;
        var problems = new JsonArray();
        if (!mod.IsInitialized) problems.Add("suite not initialized");
        if (report == null) problems.Add("Harmony startup never ran");
        else foreach (var failure in report.Failures) problems.Add($"patch group '{failure.Feature}' failed: {failure.Error.Message}");

        int updateErrors = 0, renderErrors = 0;
        var submods = new JsonArray();
        foreach (var submod in mod.Submods)
        {
            var errors = mod.ErrorsOf(submod);
            updateErrors += errors.UpdateErrors;
            renderErrors += errors.RenderErrors;
            submods.Add(new JsonObject
            {
                ["name"] = submod.Name,
                ["type"] = submod.GetType().Name,
                ["visible"] = mod.IsSubmodVisible(submod),
                ["panelsRendered"] = errors.PanelsRendered,
                ["updateErrors"] = errors.UpdateErrors,
                ["renderErrors"] = errors.RenderErrors,
                ["lastError"] = errors.Last,
            });
        }

        // The seams 6067 touched, read from the features themselves rather than the log.
        var seams = new JsonObject
        {
            ["partRenderFilter"] = new JsonObject
            {
                ["installed"] = PartRenderFilter.IsInstalled,
                ["operational"] = PartRenderFilter.IsOperational,
                ["owners"] = Strings(PartRenderFilter.OwnerNames.OrderBy(n => n, StringComparer.Ordinal)),
            },
            ["vehiclePaint"] = new JsonObject
            {
                ["patches"] = VehiclePaintPatches.AppliedPatchCount,
                ["requiredPatches"] = VehiclePaintPatches.RequiredPatchCount,
            },
            ["thugLife"] = ThugLifeRenderManager.Instance is { IsReady: true },
        };
        if (!PartRenderFilter.IsOperational) problems.Add("PartRenderFilter is not operational");
        if (VehiclePaintPatches.AppliedPatchCount != VehiclePaintPatches.RequiredPatchCount)
            problems.Add($"Vehicle Paint seams {VehiclePaintPatches.AppliedPatchCount}/{VehiclePaintPatches.RequiredPatchCount}");
        if (ThugLifeRenderManager.Instance is not { IsReady: true }) problems.Add("Thug Life renderer is not ready");
        if (updateErrors + renderErrors > 0) problems.Add($"{updateErrors} Update and {renderErrors} render errors caught");

        return new JsonObject
        {
            ["ready"] = problems.Count == 0,
            ["problems"] = problems,
            ["initialized"] = mod.IsInitialized,
            ["disposed"] = mod.IsDisposed,
            ["windowVisible"] = mod.WindowVisible,
            ["page"] = mod.Toolbox?.Selected,
            ["touring"] = mod.Toolbox?.Touring ?? false,
            ["list"] = UnscienceState.ShowFeatureList,
            ["width"] = Math.Round(mod.Toolbox?.Width ?? 0f, 1),
            ["submodCount"] = mod.Submods.Count,
            ["updateErrors"] = updateErrors,
            ["renderErrors"] = renderErrors,
            ["panelsRendered"] = mod.Submods.Count(s => mod.ErrorsOf(s).PanelsRendered > 0),
            ["submods"] = submods,
            ["patches"] = new JsonObject
            {
                ["attempted"] = report?.AttemptedCount ?? 0,
                ["completed"] = report?.CompletedCount ?? 0,
                ["failed"] = report?.FailedCount ?? 0,
                ["failures"] = new JsonArray((report?.Failures ?? Array.Empty<PatchApplicationReport.Failure>())
                    .Select(f => (JsonNode)new JsonObject { ["feature"] = f.Feature, ["error"] = f.Error.Message }).ToArray()),
                ["patchedMethods"] = Harmony.GetAllPatchedMethods()
                    .Count(m => Harmony.GetPatchInfo(m)?.Owners.Contains(Patcher.HarmonyId) == true),
            },
            ["seams"] = seams,
        }.ToJsonString();
    }

    [AgentCommand("unscience.window",
        Summary = "Opens or closes the Unscience Toolbox window as F11 does, opens a feature's page as a click in its list does, shows or hides every feature in the list, shows or hides the list itself as the button in the title strip does, and tours every listed page (one a frame), so each panel renders against the live game. Returns unscience.state (page: the open page, list: the list is shown, width: the window's, touring: the tour is still running).",
        Params = ["visible:bool - open or close the window", "page:string - open this feature's page (start of its name), or Toolbox for the window's own page",
            "showAll:bool - Toolbox page > Show all (true) or Hide all (false)",
            "list:bool - show the list of features, or the dropdown above the page instead",
            "left:int - move the window's left edge there, in pixels; past the right end puts it against that edge",
            "tour:bool - draw every listed page for one frame, then the open one again",
            "clearErrors:bool - forget the caught errors and panel counts first"])]
    internal static string Window(string parameters)
    {
        var args = Parse(parameters);
        var mod = RequireMod();
        var toolbox = mod.Toolbox ?? throw new InvalidOperationException("the Toolbox window is not there");
        if (Bool(args, "clearErrors") == true) mod.ClearErrors();
        if (Bool(args, "showAll") is { } all) toolbox.ShowAll(all);
        if (Text(args, "page") is { } page) toolbox.Select(page);
        if (Bool(args, "visible") is { } visible) mod.SetWindow(visible);
        if (Bool(args, "list") is { } list) toolbox.ShowList(list);
        if (Int(args, "left") is { } left) toolbox.MoveTo = left;
        if (Bool(args, "tour") == true) toolbox.Tour();
        return State();
    }

    [AgentCommand("unscience.filter",
        Summary = "The shared part render filter (Blinky, Its So Shiny, Kitchen Sink capsule glass hide part instances through it): installed, operational, faulted, owners, and since the last reset the filtered static Compose calls, instances hidden by a part predicate (hiddenParts) and by a model predicate (hiddenModels), and editor selection remaps.",
        Params = ["reset:bool - zero the counters first"])]
    internal static string Filter(string parameters)
    {
        var args = Parse(parameters);
        if (Bool(args, "reset") == true) PartRenderFilter.ResetCounters();
        return new JsonObject
        {
            ["installed"] = PartRenderFilter.IsInstalled,
            ["operational"] = PartRenderFilter.IsOperational,
            ["faulted"] = PartRenderFilter.IsFaulted,
            ["owners"] = Strings(PartRenderFilter.OwnerNames.OrderBy(n => n, StringComparer.Ordinal)),
            ["composes"] = PartRenderFilter.FilteredComposes,
            ["hiddenParts"] = PartRenderFilter.HiddenPartInstances,
            ["hiddenModels"] = PartRenderFilter.HiddenModelInstances,
            ["selectionRemaps"] = PartRenderFilter.SelectionRemaps,
        }.ToJsonString();
    }

    // ---- Shared helpers ----

    private static Mod RequireMod() => Mod.Current is { IsInitialized: true } mod
        ? mod
        : throw new InvalidOperationException("unscience has not finished loading");

    private static T RequireSubmod<T>() where T : class, ISubmod =>
        RequireMod().Find<T>() ?? throw new InvalidOperationException($"no {typeof(T).Name} in the suite");

    private static JsonObject Parse(string parameters)
    {
        if (string.IsNullOrWhiteSpace(parameters)) return new JsonObject();
        try { return JsonNode.Parse(parameters) as JsonObject ?? new JsonObject(); }
        catch (JsonException ex) { throw new ArgumentException($"parameters are not JSON: {ex.Message}"); }
    }

    private static bool? Bool(JsonObject args, string name) => args[name] is { } node ? node.GetValue<bool>() : null;
    private static int? Int(JsonObject args, string name) => args[name] is { } node ? node.GetValue<int>() : null;
    private static double? Double(JsonObject args, string name) => args[name] is { } node ? node.GetValue<double>() : null;
    private static string? Text(JsonObject args, string name) => args[name] is { } node ? node.GetValue<string>() : null;

    private static double3? Vector(JsonObject args, string name)
    {
        if (args[name] is not JsonArray a) return null;
        if (a.Count != 3) throw new ArgumentException($"{name} must be [x, y, z]");
        return new double3(a[0]!.GetValue<double>(), a[1]!.GetValue<double>(), a[2]!.GetValue<double>());
    }

    private static float3? Color(JsonObject args, string name) =>
        Vector(args, name) is { } v ? new float3((float)v.X, (float)v.Y, (float)v.Z) : null;

    /// <summary>The vehicle named by <c>vehicle</c>, else the controlled one.</summary>
    private static Vehicle FindVehicle(JsonObject args, string name = "vehicle")
    {
        if (Text(args, name) is { } id)
            return VehicleProvider.FindVehicle(id) ?? throw new ArgumentException($"no vehicle '{id}'");
        return Program.ControlledVehicle ?? throw new InvalidOperationException("no controlled vehicle");
    }

    private static JsonArray Strings(IEnumerable<string> values) => new(values.Select(v => (JsonNode)v).ToArray());
    private static JsonArray Numbers(double3 v) => new(Math.Round(v.X, 4), Math.Round(v.Y, 4), Math.Round(v.Z, 4));
    private static JsonArray Numbers(float3 v) => new(Math.Round(v.X, 4), Math.Round(v.Y, 4), Math.Round(v.Z, 4));
    private static JsonArray Numbers(int2 v) => new(v.X, v.Y);
}
