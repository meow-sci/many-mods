using MeowSci.GameProfiler;

namespace MeowSci.Influenced.Game;

/// <summary>An Influenced row on the game profiler's main thread (View &gt; Profiler).</summary>
internal enum CpuRow
{
    /// <summary>The per-frame update (<c>Program.OnFrameViewports</c> postfix): thumbnails, launches waiting to be
    /// branded, place mode and the logos, under the game's <c>OnFrameViewports</c> row.</summary>
    Frame,

    /// <summary>The logos' upkeep inside <see cref="Frame"/>: following each logo's part, image loads, composing every
    /// logo against the camera.</summary>
    Logos,

    /// <summary>The window (StarMap <c>AfterGui</c>, only while the interface is shown).</summary>
    Window,

    /// <summary>Recording the logos into the scene (the <c>ResolveAttachments</c> postfix).</summary>
    Draw,
}

/// <summary>An Influenced row on the game profiler's GPU timeline.</summary>
internal enum GpuRow
{
    /// <summary>The logos' decal pass: one box per live logo, lit like the hull.</summary>
    Logos,
}

/// <summary>Influenced's rows in the game's own profiler; see shared/GameProfiler/README.md.</summary>
internal static class InfluencedProfiler
{
    private static readonly string[] CpuKeys = ["frame", "logos", "window", "draw"];
    private static readonly string[] GpuKeys = ["logos"];

    internal static readonly ProfilerRows Rows = new(
        ["Influenced.Frame", "Influenced.Logos", "Influenced.Window", "Influenced.Draw"],
        ["Influenced Logos"]);

    internal static CpuZone Cpu(CpuRow row) => Rows.Cpu((int)row);

    internal static GpuZone Gpu(GpuRow row, Brutal.VulkanApi.CommandBuffer commands) => Rows.Gpu((int)row, commands);

    internal static System.Text.Json.Nodes.JsonObject Report() => Rows.Report(CpuKeys, GpuKeys);
}
