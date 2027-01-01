using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using KSA;
using MeowSci.GameProfiler;

[assembly: InternalsVisibleTo("MeowSci.CarbonNiteNite")]

namespace OutOfOptions.CarbonNiteNite;

internal static class Performance
{
    internal enum Cpu { Cycle, Power, Stasis, Pose, Passenger, Submissions, Arm, Cone, Controls }
    private static readonly string[] Keys = Enum.GetNames<Cpu>();
    internal static readonly ProfilerRows Rows = new(Array.ConvertAll(Keys, key => "CarbonNiteNite." + key), []);
    internal static CpuZone Measure(Cpu row) => Rows.Cpu((int)row);

    // These draws share KSA's indirect command buffers. Count our own inputs on
    // the recording thread, and read the game's actual GPU timestamps on demand.
    private static ulong frame;
    private static int dots, lines, sweeps, armTriangles;
    internal static void BeginSubmissions()
    {
        var current = Program.GetRenderer().FrameCount;
        if (frame == current) return;
        frame = current;
        dots = lines = sweeps = armTriangles = 0;
    }

    internal static void AddDots(int count) => dots += count;
    internal static void AddLines(int count) => lines += count;
    internal static void AddSweep(int samples, int sides)
    {
        ++sweeps;
        armTriangles += (samples - 1) * sides * 2;
    }

    internal static string Report()
    {
        var report = Rows.Report(Keys, []);
        var gpu = report["gpu"]!.AsObject();
        report["gpuScope"] = "Shared KSA passes across the scene, in ms. Passes may overlap.";
        var sharedCpu = new JsonObject();
        report["sharedCpu"] = sharedCpu;
        sharedCpu["ShadowBounds"] = Timings(Profiler.MainThread, Profiler.Tag.PartModelsShadowBounds);
        sharedCpu["ShadowRuns"] = Timings(Profiler.MainThread, Profiler.Tag.PartModelsShadowRuns);
        gpu[nameof(Profiler.GpuTag.PBRMaterial)] = Timings(Profiler.Gpu, Profiler.GpuTag.PBRMaterial);
        gpu[nameof(Profiler.GpuTag.Glass)] = Timings(Profiler.Gpu, Profiler.GpuTag.Glass);
        gpu[nameof(Profiler.GpuTag.GizmoLines)] = Timings(Profiler.Gpu, Profiler.GpuTag.GizmoLines);
        gpu[nameof(Profiler.GpuTag.VesselPrePassOpaque)] = Timings(Profiler.Gpu, Profiler.GpuTag.VesselPrePassOpaque);
        gpu[nameof(Profiler.GpuTag.VesselPrePassTranslucent)] = Timings(Profiler.Gpu, Profiler.GpuTag.VesselPrePassTranslucent);
        gpu[nameof(Profiler.GpuTag.LightPasses)] = Timings(Profiler.Gpu, Profiler.GpuTag.LightPasses);
        gpu[nameof(Profiler.GpuTag.LightShadowAtlas)] = Timings(Profiler.Gpu, Profiler.GpuTag.LightShadowAtlas);
        gpu[nameof(Profiler.GpuTag.LightShadowPartModel)] = Timings(Profiler.Gpu, Profiler.GpuTag.LightShadowPartModel);
        gpu[nameof(Profiler.GpuTag.LightShadowSpline)] = Timings(Profiler.Gpu, Profiler.GpuTag.LightShadowSpline);
        gpu[nameof(Profiler.GpuTag.LightCulling)] = Timings(Profiler.Gpu, Profiler.GpuTag.LightCulling);
        gpu[nameof(Profiler.GpuTag.LightPrePass)] = Timings(Profiler.Gpu, Profiler.GpuTag.LightPrePass);
        gpu[nameof(Profiler.GpuTag.CascadedShadows)] = Timings(Profiler.Gpu, Profiler.GpuTag.CascadedShadows);
        gpu[nameof(Profiler.GpuTag.VehicleInstancing)] = Timings(Profiler.Gpu, Profiler.GpuTag.VehicleInstancing);
        gpu[nameof(Profiler.GpuTag.Spline)] = Timings(Profiler.Gpu, Profiler.GpuTag.Spline);
        // The harness may query just before this frame's render data is built.
        bool fresh = Rows.Registered && Profiler.MainThread.IsActive && frame != 0 &&
            unchecked(Program.GetRenderer().FrameCount - frame) <= 1;
        report["submissions"] = new JsonObject
        {
            ["frame"] = fresh ? frame : null,
            ["dots"] = fresh ? dots : 0,
            ["guideLines"] = fresh ? lines : 0,
            ["armSweeps"] = fresh ? sweeps : 0,
            ["armTriangles"] = fresh ? armTriangles : 0
        };
        return report.ToJsonString();

        static JsonObject Timings(IProfilerSource source, ProfilerTag tag)
        {
            var sample = ProfilerRows.Read(source, tag);
            return new JsonObject
            {
                ["name"] = System.Text.Encoding.UTF8.GetString(tag.RawBytes),
                ["last"] = Math.Round(sample.Last, 4),
                ["average"] = Math.Round(sample.Average, 4),
                ["frameAverage"] = Math.Round(sample.FrameAverage, 3),
                ["frames"] = sample.Frames
            };
        }
    }
}
