using System.Text.Json.Nodes;
using KSA;
using SkyFawkes.Experiment;

namespace SkyFawkes.Runtime;

internal sealed partial class ReentryRuntime
{
    /// <summary>The GPU-only plasma experiment (docs/experiments/gpu-volumetric.md), off unless a test switches it on.</summary>
    internal readonly GpuPlasma GpuPlasma = new();

    /// <summary><c>skyfawkes.gpu</c>.</summary>
    internal string AgentGpu(string parameters)
    {
        JsonObject given = JsonNode.Parse(string.IsNullOrWhiteSpace(parameters) ? "{}" : parameters) as JsonObject ?? [];
        GpuPlasma gpu = GpuPlasma;
        void Bool(string name, Action<bool> set) { if (given[name] is { } v) set(v.GetValue<bool>()); }
        void Int(string name, int min, int max, Action<int> set) { if (given[name] is { } v) set(Math.Clamp((int)v.GetValue<double>(), min, max)); }
        void Float(string name, float min, float max, Action<float> set) { if (given[name] is { } v) set(Math.Clamp((float)v.GetValue<double>(), min, max)); }

        Bool("enabled", v => gpu.Enabled = v);
        Bool("classic", v => gpu.Classic = v);
        Bool("plasma", v => gpu.DrawPlasma = v);
        Bool("voxels", v => gpu.ShowVoxels = v);
        Bool("everyFrame", v => gpu.VoxelizeEveryFrame = v);
        Bool("profile", v => Profiler.Gpu.IsActive = v);
        Bool("rebuild", v => { if (v) gpu.Rebuild(); });
        Bool("restart", v => { if (v) gpu.Restart(); });
        Bool("statistics", v => { if (v) gpu.RequestStatistics(); });
        if (given["view"] is { } view) gpu.Mode = Enum.Parse<GpuPlasma.View>(view.GetValue<string>(), ignoreCase: true);
        if (given["source"] is { } source) gpu.Source = Enum.Parse<AeroVoxelSourceType>(source.GetValue<string>(), ignoreCase: true);
        Int("voxelCells", AeroVoxelizer.MIN_CELLS_ON_LONGEST_AXIS, AeroVoxelizer.MAX_CELLS_ON_LONGEST_AXIS, v => gpu.VoxelCells = v);
        Int("flowCells", 32, 192, v => gpu.FlowCells = v & ~3);
        Int("steps", 0, 64, v => gpu.StepsPerFrame = v);
        Float("cfl", 0.02f, 0.5f, v => gpu.Cfl = v);
        Float("gamma", 1.05f, 1.67f, v => gpu.Gamma = v);
        Float("maxMach", 1.5f, 40f, v => gpu.MaxMach = v);
        Float("order", 0f, 1f, v => gpu.Order = v);
        Float("threshold", 0.05f, 0.99f, v => gpu.OpenThreshold = v);
        Float("afterglow", 0f, 1f, v => gpu.Afterglow = v);
        Float("brightness", 0f, 100f, v => gpu.Brightness = v);
        Float("stride", 0.25f, 8f, v => gpu.RayStride = v);
        Float("raySteps", 8f, 1024f, v => gpu.RaySteps = v);
        Float("streaks", 0f, 1f, v => gpu.Streaks = v);

        JsonObject state = gpu.State();
        // What the mod's CPU mesh of the aero mesh says of the same hull, for comparison.
        if (Program.ControlledVehicle is { } vehicle && _effects.TryGet(vehicle, out VehicleEffect? effect))
        {
            state["aeroMesh"] = new JsonObject
            {
                ["triangles"] = effect.Mesh?.TriangleCount ?? 0,
                ["frontalArea"] = Number(effect.Footprint.FrontalArea, 3),
                ["bakeMilliseconds"] = Number(effect.BakeMilliseconds, 1),
            };
        }

        return state.ToJsonString();
    }
}
