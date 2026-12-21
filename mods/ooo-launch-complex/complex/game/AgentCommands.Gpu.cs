using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using KSA;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex;

/// <summary>Reads the game's calibrated Vulkan timestamps. Only the test harness enables sampling.</summary>
internal static class GpuAgentCommands
{
    [AgentCommand("complex.gpu",
        Summary = "Reports recent frame, static opaque, shadow and volumetric particle GPU timings, and main CPU timings from the KSA profiler.",
        Params = ["active:boolean - enable or disable Vulkan profiling", "cpuActive:boolean - enable or disable main-thread profiling", "frames:integer - recent frames to summarize (default 180)"])]
    internal static string Read(string parameters)
    {
        using var document = JsonDocument.Parse(string.IsNullOrWhiteSpace(parameters) ? "{}" : parameters);
        var arguments = document.RootElement;
        var gpu = Profiler.Gpu;
        var cpu = Profiler.MainThread;
        if (arguments.TryGetProperty("active", out var active)) gpu.IsActive = active.GetBoolean();
        if (arguments.TryGetProperty("cpuActive", out var cpuActive)) cpu.IsActive = cpuActive.GetBoolean();
        int requested = arguments.TryGetProperty("frames", out var frames) ? frames.GetInt32() : 180;
        var history = gpu.Frames;
        int count = Math.Clamp(requested, 0, history.Length);
        var frameTimes = new List<double>(count);
        var staticTimes = new List<double>(count);
        var shadowTimes = new List<double>(count);
        var particleTimes = new List<double>(count);
        var updateParticleTimes = new List<double>(count);
        var trailTimes = new List<double>(count);
        var trailPreprocessTimes = new List<double>(count);
        var trailRaymarchTimes = new List<double>(count);
        int last = gpu.LastCompleteFrameIndex;
        if (last >= 0)
        {
            for (int age = 0; age < count; age++)
            {
                var frame = history[(last - age + history.Length) % history.Length];
                if (!frame.IsValid || frame.SampleCount == 0) break;
                var samples = frame.AsSpan();
                frameTimes.Add(Milliseconds(samples[0].Ticks));
                AddTag(samples, Profiler.GpuTag.StaticObjects.Index, staticTimes);
                AddTag(samples, Profiler.GpuTag.CascadedShadows.Index, shadowTimes);
                AddTag(samples, Profiler.GpuTag.ScreenspaceParticles.Index, particleTimes);
                AddTag(samples, Profiler.GpuTag.UpdateParticles.Index, updateParticleTimes);
                AddTag(samples, Profiler.GpuTag.VolumetricTrails.Index, trailTimes);
                AddTag(samples, Profiler.GpuTag.TrailPreProcessing.Index, trailPreprocessTimes);
                AddTag(samples, Profiler.GpuTag.TrailRaymarching.Index, trailRaymarchTimes);
            }
        }
        var cpuHistory = cpu.Frames;
        int cpuCount = Math.Clamp(requested, 0, cpuHistory.Length);
        var cpuTimes = new List<double>(cpuCount);
        var spawnTimes = new List<double>(cpuCount);
        var cpuTrailTimes = new List<double>(cpuCount);
        int lastCpu = cpu.LastCompleteFrameIndex;
        if (lastCpu >= 0)
        {
            for (int age = 0; age < cpuCount; age++)
            {
                var frame = cpuHistory[(lastCpu - age + cpuHistory.Length) % cpuHistory.Length];
                if (!frame.IsValid || frame.SampleCount == 0) break;
                var samples = frame.AsSpan();
                cpuTimes.Add(Milliseconds(samples[0].Ticks));
                AddTag(samples, Profiler.Tag.SpawnParticles.Index, spawnTimes);
                AddTag(samples, Profiler.Tag.VolumetricTrails.Index, cpuTrailTimes);
            }
        }
        return new JsonObject
        {
            ["supported"] = gpu.IsSupported,
            ["active"] = gpu.IsActive,
            ["frames"] = frameTimes.Count,
            ["frame"] = Summarize(frameTimes),
            ["staticOpaque"] = Summarize(staticTimes),
            ["cascadedShadows"] = Summarize(shadowTimes),
            ["screenspaceParticles"] = Summarize(particleTimes),
            ["updateParticles"] = Summarize(updateParticleTimes),
            ["volumetricTrails"] = Summarize(trailTimes),
            ["trailPreProcessing"] = Summarize(trailPreprocessTimes),
            ["trailRaymarching"] = Summarize(trailRaymarchTimes),
            ["cpuActive"] = cpu.IsActive,
            ["cpuFrame"] = Summarize(cpuTimes),
            ["cpuSpawnParticles"] = Summarize(spawnTimes),
            ["cpuVolumetricTrails"] = Summarize(cpuTrailTimes),
            ["droppedZones"] = gpu.DroppedZones,
            ["droppedFrames"] = gpu.DroppedFrames,
        }.ToJsonString();
    }

    private static void AddTag(ReadOnlySpan<Sample> samples, int index, List<double> values)
    {
        long ticks = 0;
        bool found = false;
        foreach (var sample in samples)
        {
            if (sample.IdIndex != index) continue;
            ticks += sample.Ticks;
            found = true;
        }
        if (found) values.Add(Milliseconds(ticks));
    }

    private static double Milliseconds(long ticks) => ticks * (1000.0 / Stopwatch.Frequency);

    private static JsonObject? Summarize(List<double> values)
    {
        if (values.Count == 0) return null;
        values.Sort();
        return new JsonObject
        {
            ["frames"] = values.Count,
            ["meanMs"] = Math.Round(values.Average(), 3),
            ["medianMs"] = Math.Round(values[values.Count / 2], 3),
            ["p95Ms"] = Math.Round(values[(int)Math.Ceiling(values.Count * 0.95) - 1], 3),
        };
    }
}
