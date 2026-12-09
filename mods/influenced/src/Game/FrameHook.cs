using System;
using System.Reflection;
using HarmonyLib;
using KSA;

namespace MeowSci.Influenced.Game;

/// <summary>
/// Runs Influenced's per-frame work from the game's frame itself rather than from StarMap's GUI hooks.
/// </summary>
/// <remarks>
/// StarMap's <c>BeforeGui</c>/<c>AfterGui</c> run inside the game's <c>if (DrawUI)</c>: with the interface hidden
/// (F2, or a test run) they stop, and logos composed in them would freeze in place while the vessel moves on.
/// <c>Program.OnFrameViewports</c> runs every frame, after <c>PrepareImGui</c> (a new ImGui frame, and the cursor
/// position the place-mode ray uses) and before the frame is rendered, so a postfix there sees this frame's
/// camera and cursor and its draws reach this frame's decal pass.
/// </remarks>
internal static class FrameHook
{
    public static Action<double>? OnFrame;

    private static MethodInfo? _target;
    private static bool _faultLogged;

    public static void Apply(Harmony harmony)
    {
        _target = AccessTools.Method(typeof(Program), "OnFrameViewports", [typeof(double)])
                  ?? throw new MissingMethodException("KSA.Program.OnFrameViewports(double) not found");
        harmony.Patch(_target, postfix: new HarmonyMethod(typeof(FrameHook), nameof(AfterViewports)));
    }

    public static void Remove(Harmony harmony)
    {
        if (_target != null)
            harmony.Unpatch(_target, HarmonyPatchType.Postfix, harmony.Id);
        _target = null;
        OnFrame = null;
    }

    private static void AfterViewports(double dtPlayer)
    {
        try { OnFrame?.Invoke(dtPlayer); }
        catch (Exception ex)
        {
            if (_faultLogged)
                return;
            _faultLogged = true;
            Console.WriteLine($"influenced: frame update failed (logged once): {ex}");
        }
    }
}
