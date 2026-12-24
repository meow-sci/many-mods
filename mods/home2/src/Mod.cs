using System;
using System.IO;
using HarmonyLib;
using MeowSci.Home2.Core;
using MeowSci.Home2.Game;
using StarMap.API;

namespace MeowSci.Home2;

/// <summary>
/// StarMap entry point: reads the drum's dimensions and installs the physics patches that let a craft at rest in the
/// turning drum stay there under time warp. Without the code the drum still spins and carries what touches it.
/// </summary>
[StarMapMod]
public sealed class Mod
{
    internal const string HarmonyId = "meow.sci.home2";

    private Harmony? _harmony;

    public bool ImmediateUnload => false;

    internal static DrumDims? Dims { get; private set; }

    /// <summary>What can be put into the drum, and where.</summary>
    internal static SpawnList? Spawns { get; private set; }

    /// <summary>Why startup failed, for the harness and the log.</summary>
    internal static string? StartupError { get; private set; }

    /// <summary>The mod's installed folder.</summary>
    internal static string Folder => Path.GetDirectoryName(typeof(Mod).Assembly.Location) ?? AppContext.BaseDirectory;

    [StarMapAllModsLoaded]
    public void OnFullyLoaded()
    {
        try
        {
            Dims = DrumDims.Parse(File.ReadAllText(Path.Combine(Folder, "home2-dims.json")));
            Spawns = SpawnList.Parse(File.ReadAllText(Path.Combine(Folder, "home2-spawn.json")));
            _harmony = new Harmony(HarmonyId);
            SimPoint.Apply(_harmony);
            ParkPatches.Apply(_harmony);
            CameraPatch.Apply(_harmony);
        }
        catch (Exception ex)
        {
            StartupError = ex.Message;
            _harmony?.UnpatchAll(HarmonyId);
            Console.WriteLine($"home2: initialization: {ex}");
        }
    }

    [StarMapUnload]
    public void Unload()
    {
        _harmony?.UnpatchAll(HarmonyId);
        _harmony = null;
        DrumIndex.Clear();
        ParkRegistry.ClearViews();
        Trace.Clear();
    }
}
