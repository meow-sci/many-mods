using System.Runtime.CompilerServices;
using Brutal.VulkanApi;
using KSA;
using TerminalKit.Brutal;

namespace purrTTY.Display.Diagnostics;

/// <summary>A purrTTY row on the game profiler's main thread (View &gt; Profiler).</summary>
public enum CpuRow
{
    /// <summary>The 2D terminal windows and purrTTY's dialogs (StarMap <c>OnAfterGui</c>), under the game's
    /// <c>OnDrawUi</c> row: shell output, row rebuilds and ImGui calls.</summary>
    Windows,

    /// <summary>Recording the 2D windows' grids into the UI pass (the ImGui draw callback), under the game's
    /// <c>Render</c> row.</summary>
    WindowsDraw,

    /// <summary>The in-world panels' per-frame tick (shell output, row rebuilds) and the text caches' upkeep, a
    /// top-level row after the game's <c>PostRender</c>.</summary>
    InWorldFrame,

    /// <summary>The in-world panels' click-to-focus and input, under the game's <c>OnDrawUi</c> row.</summary>
    InWorldInput,

    /// <summary>Recording the in-world panels into a view's scene pass, under the game's
    /// <c>RecordCommandBuffer</c> row.</summary>
    InWorldDraw,

    /// <summary>The terminal emulator: draining the shell's output into libghostty-vt and reading its screen
    /// back (<c>BuildFrame</c>), under <see cref="Windows"/> or <see cref="InWorldFrame"/>.</summary>
    Vt,

    /// <summary>The text renderer: shaping and rebuilding the rows that changed, kitty image uploads, under
    /// <see cref="Windows"/> or <see cref="InWorldFrame"/>.</summary>
    Text,
}

/// <summary>A purrTTY row on the game profiler's GPU timeline.</summary>
public enum GpuRow
{
    /// <summary>The 2D windows' grid draws, inside the game's <c>UI</c> row.</summary>
    Windows,

    /// <summary>The in-world panels' draws, for every view that draws them.</summary>
    InWorld,
}

/// <summary>
/// purrTTY's rows in the game's own profiler (View &gt; Profiler), the same way Sky Fawkes adds its own: main-thread
/// rows for every per-frame hook (<see cref="CpuRow"/>) and GPU rows for the grid draws (<see cref="GpuRow"/>). The
/// game records only while that window is open, and so does purrTTY: with it closed a zone reads one flag of the
/// game's profiler and touches nothing else. Main thread only; a zone opened on another thread is skipped.
/// Main-thread rows are named as the game names its own (type and step), GPU rows in words, as the game's are.
/// </summary>
public static class GameProfiler
{
    private static readonly string[] s_cpuNames =
    [
        "purrTTY.Windows",
        "purrTTY.Windows.Draw",
        "purrTTY.InWorld.Frame",
        "purrTTY.InWorld.Input",
        "purrTTY.InWorld.Draw",
        "purrTTY.Vt",
        "purrTTY.Text",
    ];

    private static readonly string[] s_gpuNames =
    [
        "purrTTY Windows",
        "purrTTY In-World Panels",
    ];

    private static ProfilerTag?[] s_cpu = new ProfilerTag?[s_cpuNames.Length];
    private static ProfilerTag?[] s_gpu = new ProfilerTag?[s_gpuNames.Length];
    private static int s_mainThread = -1;
    private static readonly WindowsDrawObserver s_windowsDraw = new();

    /// <summary>True once the rows are registered with the game's profiler.</summary>
    public static bool Registered { get; private set; }

    /// <summary>Why the rows are missing (registration failed, or the profiler refused a zone), or null.</summary>
    public static string? Error { get; private set; }

    /// <summary>The name of a main-thread row.</summary>
    public static string NameOf(CpuRow row) => s_cpuNames[(int)row];

    /// <summary>The name of a GPU row.</summary>
    public static string NameOf(GpuRow row) => s_gpuNames[(int)row];

    /// <summary>The tag of a main-thread row, or null while unregistered.</summary>
    public static ProfilerTag? TagOf(CpuRow row) => s_cpu[(int)row];

    /// <summary>The tag of a GPU row, or null while unregistered.</summary>
    public static ProfilerTag? TagOf(GpuRow row) => s_gpu[(int)row];

    /// <summary>
    /// Registers the rows once, on the main thread (mod load); the calling thread becomes the one zones are
    /// recorded on. On failure purrTTY runs without them and <see cref="Error"/> says why.
    /// </summary>
    public static void Register()
    {
        if (Registered)
        {
            return;
        }

        try
        {
            // GetOrRegisterTag hands back an existing tag of the same name (a mod reload) rather than throwing as
            // the constructor does.
            var cpu = new ProfilerTag?[s_cpuNames.Length];
            for (int i = 0; i < cpu.Length; i++)
            {
                cpu[i] = Profiler.GetOrRegisterTag(s_cpuNames[i]);
            }

            var gpu = new ProfilerTag?[s_gpuNames.Length];
            for (int i = 0; i < gpu.Length; i++)
            {
                gpu[i] = Profiler.GetOrRegisterTag(s_gpuNames[i]);
            }

            (s_cpu, s_gpu) = (cpu, gpu);
            s_mainThread = Environment.CurrentManagedThreadId;
            Error = null;
            Registered = true;

            // The 2D windows' grids are recorded in TerminalKit's ImGui draw callback: time them there.
            ImGuiGridBridge.DrawObserver = s_windowsDraw;
        }
        catch (Exception error)
        {
            Disable(error);
        }
    }

    /// <summary>Forgets the rows (mod unload). The game keeps the tags; a later <see cref="Register"/> gets them back.</summary>
    public static void Unregister()
    {
        Registered = false;
        s_mainThread = -1;
        if (ReferenceEquals(ImGuiGridBridge.DrawObserver, s_windowsDraw))
        {
            ImGuiGridBridge.DrawObserver = null;
        }

        Array.Clear(s_cpu);
        Array.Clear(s_gpu);
    }

    /// <summary>
    /// Opens a main-thread zone for <paramref name="row"/> while the profiler records; dispose it (a <c>using</c>)
    /// to close it, since the game's profiler throws at the end of its frame when a zone is left open.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static CpuZone Cpu(CpuRow row) => Registered && Profiler.MainThread.IsActive ? BeginCpu(row) : default;

    /// <summary>
    /// Opens a GPU zone for <paramref name="row"/> in <paramref name="commands"/> (a timestamp) while the profiler
    /// records the GPU; dispose it after the draws it measures were recorded into the same command buffer.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static GpuZone Gpu(GpuRow row, CommandBuffer commands)
        => Registered && Profiler.Gpu.IsActive ? BeginGpu(row, commands) : default;

    private static CpuZone BeginCpu(CpuRow row)
    {
        if (s_cpu[(int)row] is not { } tag || Environment.CurrentManagedThreadId != s_mainThread)
        {
            return default;
        }

        try
        {
            // A no-op, matched by a no-op End, when the profiler is paused or between frames.
            Profiler.MainThread.Begin(tag);
            return new CpuZone(true);
        }
        catch (Exception error)
        {
            Disable(error);
            return default;
        }
    }

    private static GpuZone BeginGpu(GpuRow row, CommandBuffer commands)
    {
        if (s_gpu[(int)row] is not { } tag || Environment.CurrentManagedThreadId != s_mainThread)
        {
            return default;
        }

        try
        {
            Profiler.Gpu.Begin(tag, commands);
            return new GpuZone(commands);
        }
        catch (Exception error)
        {
            Disable(error);
            return default;
        }
    }

    internal static void EndCpu()
    {
        try
        {
            Profiler.MainThread.End();
        }
        catch (Exception error)
        {
            Disable(error);
        }
    }

    internal static void EndGpu(CommandBuffer commands)
    {
        try
        {
            Profiler.Gpu.End(commands);
        }
        catch (Exception error)
        {
            Disable(error);
        }
    }

    // CPU and GPU zones around each 2D window's grid draw (token bit 0: CPU zone open, bit 1: GPU zone open).
    private sealed class WindowsDrawObserver : IGridDrawObserver
    {
        public int BeforeDraw(CommandBuffer commandBuffer)
        {
            int token = Cpu(CpuRow.WindowsDraw).IsOpen ? 1 : 0;
            return Gpu(GpuRow.Windows, commandBuffer).IsOpen ? token | 2 : token;
        }

        public void AfterDraw(CommandBuffer commandBuffer, int token)
        {
            if ((token & 2) != 0)
            {
                EndGpu(commandBuffer);
            }

            if ((token & 1) != 0)
            {
                EndCpu();
            }
        }
    }

    private static void Disable(Exception error)
    {
        Error = error.Message;
        Registered = false;
        Array.Clear(s_cpu);
        Array.Clear(s_gpu);
    }

    /// <summary>
    /// What the profiler holds for <paramref name="tag"/>: the time of its zones in the last complete frame and on
    /// average over the complete frames it keeps (about 300), added up per frame (a row under two parents, such as
    /// <see cref="CpuRow.Vt"/>, counts both), and the average of the whole frame on the same source, ms. Frames is
    /// 0 while the source has recorded nothing.
    /// </summary>
    public static (double Last, double Average, double FrameAverage, int Frames) Read(IProfilerSource source, ProfilerTag? tag)
    {
        if (tag is null)
        {
            return default;
        }

        ProfilerFrame[] frames = source.Frames;
        int last = source.LastCompleteFrameIndex;
        if (frames.Length == 0 || last < 0)
        {
            return default;
        }

        // The main thread's current frame is still being written; the GPU's newest frame is complete.
        int skip = ReferenceEquals(source, Profiler.MainThread) ? source.CurrentFrameIndex : -1;
        double lastMs = 0.0, sum = 0.0, frameSum = 0.0;
        int count = 0;
        for (int f = 0; f < frames.Length; f++)
        {
            if (f == skip)
            {
                continue;
            }

            ReadOnlySpan<Sample> samples = frames[f].IsValid ? frames[f].AsSpan() : default;
            if (samples.Length == 0)
            {
                continue;
            }

            long ticks = 0;
            foreach (Sample sample in samples)
            {
                if (sample.IdIndex == tag.Index)
                {
                    ticks += sample.Ticks;
                }
            }

            double ms = ProfilerWindowBase.TicksToMs(ticks);
            sum += ms;
            frameSum += ProfilerWindowBase.TicksToMs(samples[0].Ticks);
            count++;
            if (f == last)
            {
                lastMs = ms;
            }
        }

        return count == 0 ? default : (lastMs, sum / count, frameSum / count, count);
    }
}

/// <summary>An open main-thread zone of <see cref="GameProfiler"/> (or none); <see cref="Dispose"/> closes it.</summary>
public readonly struct CpuZone : IDisposable
{
    private readonly bool _open;

    internal CpuZone(bool open) => _open = open;

    /// <summary>Whether a zone was opened (the profiler is recording).</summary>
    public bool IsOpen => _open;

    /// <summary>Closes the zone if one was opened.</summary>
    public void Dispose()
    {
        if (_open)
        {
            GameProfiler.EndCpu();
        }
    }
}

/// <summary>An open GPU zone of <see cref="GameProfiler"/> (or none); <see cref="Dispose"/> closes it.</summary>
public readonly struct GpuZone : IDisposable
{
    private readonly CommandBuffer _commands;
    private readonly bool _open;

    internal GpuZone(CommandBuffer commands)
    {
        _commands = commands;
        _open = true;
    }

    /// <summary>Whether a zone was opened (the profiler is recording the GPU).</summary>
    public bool IsOpen => _open;

    /// <summary>Closes the zone if one was opened.</summary>
    public void Dispose()
    {
        if (_open)
        {
            GameProfiler.EndGpu(_commands);
        }
    }
}
