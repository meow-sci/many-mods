using MeowSci.GameProfiler;

namespace MeowSci.TheDish.Game;

/// <summary>A row of The Dish on the game profiler's main thread (View &gt; Profiler).</summary>
internal enum CpuRow
{
    /// <summary>Finding, steering and posing every dish, once a frame.</summary>
    Update,

    /// <summary>The window, while it is open.</summary>
    Window,
}

/// <summary>The Dish's rows in the game's own profiler; see shared/GameProfiler/README.md.</summary>
internal static class DishProfiler
{
    internal static readonly ProfilerRows Rows = new(["TheDish.Update", "TheDish.Window"], []);

    internal static CpuZone Cpu(CpuRow row) => Rows.Cpu((int)row);

    internal static System.Text.Json.Nodes.JsonObject Report() => Rows.Report(["update", "window"], []);
}
