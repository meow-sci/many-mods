using Brutal.VulkanApi;
using KSA;
using MeowSci.GameProfiler;

namespace Stargato;

internal static class Performance
{
    internal enum Cpu { Input, Views, Camera, Traversal, Projector, Pose, Echo, Depth, Render, Hud, Editor, Settings }
    internal enum Gpu { Depth, Gates, Mist }

    private static readonly string[] CpuKeys = Enum.GetNames<Cpu>();
    private static readonly string[] GpuKeys = Enum.GetNames<Gpu>();
    internal static readonly ProfilerRows Rows = new(
        Array.ConvertAll(CpuKeys, key => "Stargato." + key),
        Array.ConvertAll(GpuKeys, key => "Stargato " + key));

    internal static CpuZone Measure(Cpu row) => Rows.Cpu((int)row);
    internal static GpuZone Measure(Gpu row, CommandBuffer commands) => Rows.Gpu((int)row, commands);

    [AgentCommand("stargato.profiler", Summary = "Stargato CPU allocations and GPU times from View > Profiler.")]
    internal static string Report()
    {
        var report = Rows.Report(CpuKeys, GpuKeys);
        // KSA renders all secondary cameras in this zone, including other viewport owners.
        var feeds = ProfilerRows.Read(Profiler.Gpu, Profiler.GpuTag.SecondaryViewport);
        report["allSecondaryViewsMs"] = Math.Round(feeds.Average, 4);
        return report.ToJsonString();
    }
}
