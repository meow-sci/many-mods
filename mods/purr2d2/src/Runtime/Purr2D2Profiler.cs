using System.Text.Json.Nodes;
using Brutal.VulkanApi;
using MeowSci.GameProfiler;

namespace Purr2D2.Runtime;

/// <summary>A purr2d2 row on the game profiler's main thread (View &gt; Profiler).</summary>
internal enum CpuRow
{
    /// <summary>The whole settled update, inside the game's <c>PrepareFrame</c>; the rows below it nest in this one.</summary>
    Update,
    /// <summary>Everything slicing does in the settled update: contacts, queues and the steps below.</summary>
    Slicing,
    /// <summary>Copying the source part's or ground object's triangles for the worker.</summary>
    SliceCapture,
    /// <summary>Registering, uploading and natively preparing finished fragments.</summary>
    SliceUpload,
    /// <summary>Splitting the source off its vessel and swapping it for the fragments.</summary>
    SliceCommit,
    /// <summary>Furce: targets, capture, throws and break-ups.</summary>
    Force,
    /// <summary>Cape cloth.</summary>
    Capes,
    /// <summary>The per-frame part after the editor step: pipelines, audio and preferences.</summary>
    Frame,
    /// <summary>The in-flight overlay.</summary>
    Overlay,
    /// <summary>The settings window.</summary>
    Window,
    /// <summary>Recording blades, sparks, slag and fire into the scene.</summary>
    Draw,
}

/// <summary>A purr2d2 row on the game profiler's GPU timeline.</summary>
internal enum GpuRow
{
    /// <summary>Blades, sparks, slag and tree fire in the translucency pass.</summary>
    Effects,
    /// <summary>Blades drawn after the ocean, when the camera sees one through or against water.</summary>
    WaterBlades,
}

/// <summary>purr2d2's rows in the game's own profiler; see shared/GameProfiler/README.md.</summary>
internal static class Purr2D2Profiler
{
    private static readonly string[] CpuKeys =
        ["update", "slicing", "sliceCapture", "sliceUpload", "sliceCommit", "force", "capes", "frame", "overlay", "window", "draw"];
    private static readonly string[] GpuKeys = ["effects", "waterBlades"];

    internal static readonly ProfilerRows Rows = new(
        ["Purr2D2.Update", "Purr2D2.Slicing", "Purr2D2.SliceCapture", "Purr2D2.SliceUpload", "Purr2D2.SliceCommit",
            "Purr2D2.Force", "Purr2D2.Capes", "Purr2D2.Frame", "Purr2D2.Overlay", "Purr2D2.Window", "Purr2D2.Draw"],
        ["Purr2D2 Effects", "Purr2D2 Water Blades"]);

    internal static CpuZone Cpu(CpuRow row) => Rows.Cpu((int)row);

    internal static GpuZone Gpu(GpuRow row, CommandBuffer commands) => Rows.Gpu((int)row, commands);

    internal static JsonObject Report() => Rows.Report(CpuKeys, GpuKeys);
}
