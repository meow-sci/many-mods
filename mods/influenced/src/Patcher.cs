using System;
using HarmonyLib;
using MeowSci.Influenced.Game;
using MeowSci.KsaAbstractions;
using MeowSci.ProjectedDecals;

namespace MeowSci.Influenced;

/// <summary>Every Harmony patch Influenced applies, under one id, and their removal.</summary>
internal static class Patcher
{
    private static Harmony? _harmony;

    /// <param name="runtime">The running mod.</param>
    /// <param name="beforeGameDispose">Called as the game shuts down, before it disposes its renderer.</param>
    public static void Patch(InfluencedRuntime runtime, Action beforeGameDispose)
    {
        _harmony = new Harmony("MeowSci.Influenced");
        try
        {
            // Typing a brand name must not fire game hotkeys.
            HotkeyGuard.Patch(_harmony);
            DecalPassHook.Apply(_harmony, "influenced", runtime.Layer.RecordPass);
            InputHooks.Apply(_harmony);
            LaunchHooks.Apply(_harmony);
            DesignHooks.Apply(_harmony);
            SaveHooks.Apply(_harmony);
            FrameHook.OnFrame = runtime.Update;
            FrameHook.Apply(_harmony);
            ShutdownHook.Apply(_harmony, beforeGameDispose);
        }
        catch
        {
            Unload();
            throw;
        }
    }

    public static void Unload()
    {
        if (_harmony == null)
            return;
        var harmony = _harmony;
        _harmony = null;
        Try(() => ShutdownHook.Remove(harmony), "shutdown hook");
        Try(() => FrameHook.Remove(harmony), "frame hook");
        Try(() => SaveHooks.Remove(harmony), "save hooks");
        Try(() => DesignHooks.Remove(harmony), "design hooks");
        Try(() => LaunchHooks.Remove(harmony), "launch hooks");
        Try(() => InputHooks.Remove(harmony), "input hooks");
        Try(() => DecalPassHook.Remove(harmony), "render pass");
        Try(() => HotkeyGuard.Unpatch(harmony), "hotkey guard");
        Try(() => harmony.UnpatchAll(harmony.Id), "remaining patches");
    }

    private static void Try(Action action, string what)
    {
        try { action(); }
        catch (Exception ex) { Console.WriteLine($"influenced: unpatch {what}: {ex.Message}"); }
    }
}
