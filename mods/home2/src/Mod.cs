using System;
using System.IO;
using HarmonyLib;
using MeowSci.Home2.Core;
using MeowSci.Home2.Game;
using MeowSci.Home2.Ui;
using StarMap.API;
using StarMap.API.Services;

namespace MeowSci.Home2;

/// <summary>
/// StarMap entry point: reads the drum's dimensions and installs the physics patches that let a craft at rest in the
/// turning drum stay there under time warp, adds the Mods menu entry and draws the window behind it. Without the code the
/// drum still spins and carries what touches it.
/// </summary>
[StarMapMod]
public sealed class Mod
{
    internal const string HarmonyId = "meow.sci.home2";

    private const string MenuLabel = "HOME2";

    private readonly IModMenuService _menu;
    private Harmony? _harmony;
    private IDisposable? _menuItem;

    public Mod(IModMenuService menu) => _menu = menu;

    public bool ImmediateUnload => false;

    internal static Home2Window? Window { get; private set; }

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
            Spawns = SpawnList.Parse(File.ReadAllText(Path.Combine(Folder, "home2-spawn.json")), Dims);
            _harmony = new Harmony(HarmonyId);
            SimPoint.Apply(_harmony);
            ParkPatches.Apply(_harmony);
            CabinBodies.Apply(_harmony);
            WakePatch.Apply(_harmony);
            AttitudeControl.Apply(_harmony);
            CameraPatch.Apply(_harmony);
            PathLines.Apply(_harmony);
            BallStrength.Apply(_harmony);
            Spotlights.Apply(_harmony);
            SpotlightBeams.Apply(_harmony);
        }
        catch (Exception ex)
        {
            StartupError = ex.Message;
            _harmony?.UnpatchAll(HarmonyId);
            Console.WriteLine($"home2: initialization: {ex}");
        }
        EditorRoom.Apply();

        Window = new Home2Window();
        try { _menuItem = _menu.AddModMenuItem(MenuLabel, () => Window?.Toggle()); }
        catch (Exception ex) { Console.WriteLine($"home2: Mods menu: {ex}"); }
    }

    [StarMapAfterGui]
    public void OnAfterUi(double dt)
    {
        try { Window?.Draw(); }
        catch (Exception ex) { Console.WriteLine($"home2: window: {ex}"); }
    }

    [StarMapUnload]
    public void Unload()
    {
        try { _menuItem?.Dispose(); }
        catch (Exception ex) { Console.WriteLine($"home2: Mods menu cleanup: {ex}"); }
        _menuItem = null;
        Window = null;
        _harmony?.UnpatchAll(HarmonyId);
        _harmony = null;
        EditorRoom.Remove();
        DrumIndex.Clear();
        ParkRegistry.ClearViews();
        SpinControl.Clear();
        AttitudeControl.Clear();
        BalanceControl.Reset();
        Fittings.Reset();
        ElevatorControl.Reset();
        Daylight.Reset();
        SledControl.Reset();
        Trace.Clear();
        SwayMeter.Clear();
        PopUps.Clear();
        Spotlights.Clear();
        DiscoShow.Reset();
        SpotlightBeams.Release();
    }
}
