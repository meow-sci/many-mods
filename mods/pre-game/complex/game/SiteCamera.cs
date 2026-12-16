using System;
using Brutal.Numerics;
using HarmonyLib;
using KSA;

namespace MeowSci.PreGame.Complex;

/// <summary>
/// A fixed camera given in site coordinates, for pictures that stay comparable while the site changes (harness command
/// <c>complex.camera</c>, shot list <c>complex</c>). While held, a postfix on <c>OrbitController.OnFrame</c>, after the
/// game has placed the main camera for the frame, puts it at the site position looking at the site target, with the
/// site's up as up. Released, the game's camera takes over again where it was; the field of view is given back.
/// </summary>
internal static class SiteCamera
{
    private static bool _held;
    private static double3 _position, _target;
    private static float? _fovBefore;

    internal static bool Held => _held;

    internal static void Install(Harmony harmony)
    {
        var target = AccessTools.Method(typeof(OrbitController), nameof(OrbitController.OnFrame), [typeof(IViewport), typeof(double)])
            ?? throw new MissingMethodException("OrbitController.OnFrame(IViewport, double) is gone");
        harmony.Patch(target, postfix: new HarmonyMethod(typeof(SiteCamera), nameof(AfterOrbitFrame)));
        // The joint walk makes and moves kittens: at the simulation's safe point (where the agent bridge runs commands), not in drawing.
        var input = AccessTools.Method(typeof(InputEvents), nameof(InputEvents.ApplyInputEvents))
            ?? throw new MissingMethodException("InputEvents.ApplyInputEvents is gone");
        harmony.Patch(input, postfix: new HarmonyMethod(typeof(SiteCamera), nameof(AfterInputEvents)));
    }

    private static void AfterInputEvents()
    {
        try { JointWalk.Tick(); }
        catch (Exception ex) { JointWalk.Fail(ex.Message); }
        try { Carts.CartFleet.Tick(); }
        catch (Exception ex) { Carts.CartFleet.Failed(ex); }
    }

    internal static void Hold(double3 position, double3 target, float? fov)
    {
        if ((target - position).Length() < 1e-3) throw new ArgumentException("the camera and what it looks at are in the same place");
        var camera = Program.GetMainCamera();
        if (fov is { } degrees)
        {
            _fovBefore ??= camera.GetFieldOfView() * 180f / MathF.PI; // read in radians, set in degrees
            camera.SetFieldOfView(degrees);
        }
        _position = position;
        _target = target;
        _held = true;
        Apply(camera);
    }

    internal static void Release()
    {
        _held = false;
        if (_fovBefore is { } before) Program.GetMainCamera().SetFieldOfView(before);
        _fovBefore = null;
    }

    private static void AfterOrbitFrame(IViewport inViewport)
    {
        SiteSun.Tick();
        if (LaunchComplexSystem.Current is { } system) Physics.SiteColliders.Refresh(system);
        PhysicsAgentCommands.Frame();
        KittenWalker.Tick();
        Launch.LaunchLocations.Tick();
        if (!_held) return;
        var camera = Program.GetMainCamera();
        if (!ReferenceEquals(inViewport.GetCamera(), camera)) return;
        Apply(camera);
    }

    private static void Apply(Camera camera)
    {
        if (LaunchComplexSystem.Current is not { } system || !system.TryGetSite(out SiteFrame site)) return;
        var cce2Ecl = site.Body.GetCcf2Cce();
        double3 forward = site.DirectionToCcf((_target - _position).Normalized()).Transform(cce2Ecl);
        double3 up = site.UpCcf.Transform(cce2Ecl);
        camera.PositionEcl = site.ToEcl(_position);
        camera.WorldRotation = Camera.LookAtRotation(forward, up);
    }
}
