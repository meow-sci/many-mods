using System;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;
using Brutal.VulkanApi;
using KSA;

namespace MeowSci.GameProfiler;

/// <summary>
/// One mod's rows in KSA's own profiler (View &gt; Profiler): main-thread rows and GPU rows, given by name. The game
/// records only while that window is open, and so do these rows: with it closed a zone reads one flag of the game's
/// profiler and touches nothing else. Zones are main-thread only (the thread that called <see cref="Register"/>); a
/// zone opened on another thread is skipped. Name main-thread rows as the game names its own (<c>Type.Step</c>) and
/// GPU rows in words, as the game's are. Any error from the profiler turns the rows off and is kept in
/// <see cref="Error"/>: profiling never takes a mod down.
/// </summary>
internal sealed class ProfilerRows
{
    private readonly string[] _cpuNames;
    private readonly string[] _gpuNames;
    private ProfilerTag?[] _cpu;
    private ProfilerTag?[] _gpu;
    private int _mainThread = -1;

    /// <param name="cpuNames">The main-thread rows, indexed as the mod's own enum of them.</param>
    /// <param name="gpuNames">The GPU rows, indexed likewise.</param>
    internal ProfilerRows(string[] cpuNames, string[] gpuNames)
    {
        _cpuNames = cpuNames;
        _gpuNames = gpuNames;
        _cpu = new ProfilerTag?[cpuNames.Length];
        _gpu = new ProfilerTag?[gpuNames.Length];
    }

    /// <summary>True once the rows are registered with the game's profiler.</summary>
    internal bool Registered { get; private set; }

    /// <summary>Why the rows are missing (registration failed, or the profiler refused a zone), or null.</summary>
    internal string? Error { get; private set; }

    internal int CpuCount => _cpuNames.Length;

    internal int GpuCount => _gpuNames.Length;

    internal string CpuName(int row) => _cpuNames[row];

    internal string GpuName(int row) => _gpuNames[row];

    internal ProfilerTag? CpuTag(int row) => _cpu[row];

    internal ProfilerTag? GpuTag(int row) => _gpu[row];

    /// <summary>
    /// Registers the rows once, on the main thread (mod load); that thread becomes the one zones are recorded on.
    /// On failure the mod runs without them and <see cref="Error"/> says why.
    /// </summary>
    internal void Register()
    {
        if (Registered)
            return;
        try
        {
            // GetOrRegisterTag hands back an existing tag of the same name (a mod reload) rather than throwing as the
            // constructor does.
            var cpu = new ProfilerTag?[_cpuNames.Length];
            for (var i = 0; i < cpu.Length; i++)
                cpu[i] = Profiler.GetOrRegisterTag(_cpuNames[i]);
            var gpu = new ProfilerTag?[_gpuNames.Length];
            for (var i = 0; i < gpu.Length; i++)
                gpu[i] = Profiler.GetOrRegisterTag(_gpuNames[i]);
            (_cpu, _gpu) = (cpu, gpu);
            _mainThread = Environment.CurrentManagedThreadId;
            Error = null;
            Registered = true;
        }
        catch (Exception error)
        {
            Disable(error);
        }
    }

    /// <summary>Forgets the rows (mod unload). The game keeps the tags; a later <see cref="Register"/> gets them back.</summary>
    internal void Unregister()
    {
        Registered = false;
        _mainThread = -1;
        Array.Clear(_cpu);
        Array.Clear(_gpu);
    }

    /// <summary>
    /// Opens a main-thread zone for <paramref name="row"/> while the profiler records; dispose it (a <c>using</c>) to
    /// close it, since the game's profiler throws at the end of its frame when a zone is left open.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal CpuZone Cpu(int row) => Registered && Profiler.MainThread.IsActive ? BeginCpu(row) : default;

    /// <summary>
    /// Opens a GPU zone for <paramref name="row"/> in <paramref name="commands"/> (a timestamp) while the profiler
    /// records the GPU; dispose it after the commands it measures were recorded into the same command buffer.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal GpuZone Gpu(int row, CommandBuffer commands)
        => Registered && Profiler.Gpu.IsActive ? BeginGpu(row, commands) : default;

    private CpuZone BeginCpu(int row)
    {
        if (_cpu[row] is not { } tag || Environment.CurrentManagedThreadId != _mainThread)
            return default;
        try
        {
            // A no-op, matched by a no-op End, when the profiler is paused or between frames.
            Profiler.MainThread.Begin(tag);
            return new CpuZone(this);
        }
        catch (Exception error)
        {
            Disable(error);
            return default;
        }
    }

    private GpuZone BeginGpu(int row, CommandBuffer commands)
    {
        if (_gpu[row] is not { } tag || Environment.CurrentManagedThreadId != _mainThread)
            return default;
        try
        {
            Profiler.Gpu.Begin(tag, commands);
            return new GpuZone(this, commands);
        }
        catch (Exception error)
        {
            Disable(error);
            return default;
        }
    }

    internal void EndCpu()
    {
        try { Profiler.MainThread.End(); }
        catch (Exception error) { Disable(error); }
    }

    internal void EndGpu(CommandBuffer commands)
    {
        try { Profiler.Gpu.End(commands); }
        catch (Exception error) { Disable(error); }
    }

    private void Disable(Exception error)
    {
        Error = error.Message;
        Registered = false;
        Array.Clear(_cpu);
        Array.Clear(_gpu);
    }

    /// <summary>
    /// The rows for an agent or a test: whether they are registered, whether the game records the main thread and the
    /// GPU (while View &gt; Profiler is open), and per row (keyed by <paramref name="cpuKeys"/> and
    /// <paramref name="gpuKeys"/>, in row order) its name and what <see cref="Read"/> returns, in ms.
    /// </summary>
    internal JsonObject Report(ReadOnlySpan<string> cpuKeys, ReadOnlySpan<string> gpuKeys)
    {
        var cpu = new JsonObject();
        for (var i = 0; i < cpuKeys.Length && i < _cpuNames.Length; i++)
            cpu[cpuKeys[i]] = Row(Profiler.MainThread, _cpuNames[i], _cpu[i]);
        var gpu = new JsonObject();
        for (var i = 0; i < gpuKeys.Length && i < _gpuNames.Length; i++)
            gpu[gpuKeys[i]] = Row(Profiler.Gpu, _gpuNames[i], _gpu[i]);
        return new JsonObject
        {
            ["registered"] = Registered,
            ["error"] = Error,
            ["recordingMainThread"] = Profiler.MainThread.IsActive,
            ["recordingGpu"] = Profiler.Gpu.IsActive && Profiler.Gpu.IsSupported,
            ["cpu"] = cpu,
            ["gpu"] = gpu,
        };

        static JsonObject Row(IProfilerSource source, string name, ProfilerTag? tag)
        {
            var (last, average, frameAverage, frames, allocBytes) = Read(source, tag);
            return new JsonObject
            {
                ["name"] = name,
                ["last"] = Math.Round(last, 4),
                ["average"] = Math.Round(average, 4),
                ["frameAverage"] = Math.Round(frameAverage, 3),
                ["frames"] = frames,
                ["allocBytesPerFrame"] = Math.Round(allocBytes, 1),
            };
        }
    }

    /// <summary>
    /// What the profiler holds for <paramref name="tag"/>: the time of its zones in the last complete frame and on
    /// average over the complete frames it keeps (about 300), added up per frame (a row under two parents counts
    /// both), and the average of the whole frame on the same source, ms. Frames is 0 while the source has recorded
    /// nothing. AllocBytes is the managed memory the row's zones allocated on average per frame (the game counts it per
    /// thread with <c>GC.GetAllocatedBytesForCurrentThread</c>; always 0 on the GPU). The Statistics tab's Alloc
    /// column is the total over the frames it keeps, not a per-frame figure.
    /// </summary>
    internal static (double Last, double Average, double FrameAverage, int Frames, double AllocBytes) Read(IProfilerSource source,
        ProfilerTag? tag)
    {
        if (tag is null)
            return default;
        var frames = source.Frames;
        var last = source.LastCompleteFrameIndex;
        if (frames.Length == 0 || last < 0)
            return default;

        // The main thread's current frame is still being written; the GPU's newest frame is complete.
        var skip = ReferenceEquals(source, Profiler.MainThread) ? source.CurrentFrameIndex : -1;
        double lastMs = 0.0, sum = 0.0, frameSum = 0.0, allocSum = 0.0;
        var count = 0;
        for (var f = 0; f < frames.Length; f++)
        {
            if (f == skip)
                continue;
            ReadOnlySpan<Sample> samples = frames[f].IsValid ? frames[f].AsSpan() : default;
            if (samples.Length == 0)
                continue;
            long ticks = 0;
            ulong alloc = 0;
            foreach (var sample in samples)
            {
                if (sample.IdIndex != tag.Index)
                    continue;
                ticks += sample.Ticks;
                alloc += sample.AllocatedBytes;
            }
            allocSum += alloc;

            var ms = ProfilerWindowBase.TicksToMs(ticks);
            sum += ms;
            frameSum += ProfilerWindowBase.TicksToMs(samples[0].Ticks);
            count++;
            if (f == last)
                lastMs = ms;
        }

        return count == 0 ? default : (lastMs, sum / count, frameSum / count, count, allocSum / count);
    }
}

/// <summary>An open main-thread zone of <see cref="ProfilerRows"/> (or none); <see cref="Dispose"/> closes it.</summary>
internal readonly struct CpuZone : IDisposable
{
    private readonly ProfilerRows? _rows;

    internal CpuZone(ProfilerRows rows) => _rows = rows;

    /// <summary>Whether a zone was opened (the profiler is recording).</summary>
    internal bool IsOpen => _rows != null;

    public void Dispose() => _rows?.EndCpu();
}

/// <summary>An open GPU zone of <see cref="ProfilerRows"/> (or none); <see cref="Dispose"/> closes it.</summary>
internal readonly struct GpuZone : IDisposable
{
    private readonly ProfilerRows? _rows;
    private readonly CommandBuffer _commands;

    internal GpuZone(ProfilerRows rows, CommandBuffer commands)
    {
        _rows = rows;
        _commands = commands;
    }

    /// <summary>Whether a zone was opened (the profiler is recording the GPU).</summary>
    internal bool IsOpen => _rows != null;

    public void Dispose() => _rows?.EndGpu(_commands);
}
