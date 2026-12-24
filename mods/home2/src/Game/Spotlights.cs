using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using KSA.Rendering.Lighting;
using MeowSci.Home2.Core;

namespace MeowSci.Home2.Game;

/// <summary>A lit searchlight.</summary>
internal readonly record struct LitHead(Vehicle Drum, Vehicle Target, SpotlightHead Head);

/// <summary>
/// The searchlights on the drum's axis: who is lit by which head, decided once a frame at the simulation point, and the game's lights
/// for them, made anew for every view of every frame. <see cref="SpotlightBeams"/> draws the light in the air.
/// </summary>
internal static class Spotlights
{
    /// <summary>What a head's light adds on its target, in the game's units: light intensity over squared distance.</summary>
    private const float TargetLight = 11f;

    /// <summary>The full light inside this part of the cone's angle; it falls to nothing at its edge.</summary>
    private const double Even = 0.7;

    /// <summary>The game fades a light out towards its range; over the beam's reach.</summary>
    private const double RangeOverReach = 1.6;

    private static readonly float3 Colour = new(0.90f, 0.96f, 1.0f);

    private static readonly Dictionary<Vehicle, SpotlightRota<Vehicle>> Rotas = [];
    private static readonly List<LitHead> Heads = [];
    private static string? _fault;

    private static SpotlightHead[]? _all;

    /// <summary>Every head, lit or not.</summary>
    public static SpotlightHead[] HeadsOf(DrumDims dims) => _all ??= SpotlightHeads.Places(dims);

    /// <summary>The way a head of a drum looks at its target, in the drum's frame; null when it is not lit.</summary>
    public static Vec3? AheadOf(Vehicle drum, int head)
    {
        if (!Rotas.TryGetValue(drum, out SpotlightRota<Vehicle>? rota)) return null;
        foreach (var (target, on) in rota.Lit)
            if (on == head && PlaceIn(drum, target) is { } at && (at - rota.Heads[head].Lamp).Length is > 0.1 and var far)
                return 1.0 / far * (at - rota.Heads[head].Lamp);
        return null;
    }

    /// <summary>Main thread, between two simulation points.</summary>
    public static IReadOnlyList<LitHead> Lit => Heads;

    public static void Apply(Harmony harmony)
    {
        // Lights are cleared at the start of the frame and packed in here: the last moment to add some.
        var target = AccessTools.DeclaredMethod(typeof(Program), nameof(Program.UpdateRenderingResources))
                     ?? throw new MissingMethodException("KSA.Program.UpdateRenderingResources not found");
        harmony.Patch(target, prefix: new HarmonyMethod(typeof(Spotlights), nameof(BeforeRenderingResources)));
    }

    /// <summary>At the simulation point: puts a light on something in a drum, or takes it off.</summary>
    /// <returns>Whether that changed anything.</returns>
    public static bool Switch(Vehicle target, bool on)
    {
        if (!on)
        {
            bool was = false;
            foreach (SpotlightRota<Vehicle> known in Rotas.Values) was |= known.Release(target);
            Collect();
            return was;
        }
        if (Mod.Dims is not { } dims) throw new InvalidOperationException("the mod did not start");
        Vehicle drum = DrumIndex.Vehicles.FirstOrDefault(d => d != target && PlaceIn(d, target) is { } at && SpotlightHeads.InDrum(dims, at))
                       ?? throw new ArgumentException($"{target.Id} is not in a drum");
        if (!Rotas.TryGetValue(drum, out SpotlightRota<Vehicle>? rota)) Rotas[drum] = rota = new SpotlightRota<Vehicle>(dims);
        bool changed = rota.Ask(target);
        Frame();
        return changed;
    }

    /// <summary>Asked for in a drum, but without a head now.</summary>
    public static IEnumerable<Vehicle> WaitingIn(Vehicle drum)
        => Rotas.TryGetValue(drum, out SpotlightRota<Vehicle>? rota) ? rota.Wanted.Where(t => !rota.Lit.ContainsKey(t)) : [];

    public static void Clear()
    {
        Rotas.Clear();
        Heads.Clear();
    }

    /// <summary>Once a frame at the simulation point.</summary>
    public static void Frame()
    {
        if (Rotas.Count == 0) return;
        foreach (Vehicle drum in Rotas.Keys.Where(d => d.IsDisposed || !DrumIndex.TryGet(d, out _)).ToArray()) Rotas.Remove(drum);
        foreach (var (drum, rota) in Rotas)
        {
            foreach (Vehicle gone in rota.Wanted.Where(t => HasGone(t, drum)).ToArray()) rota.Release(gone);
            rota.Update(target => PlaceIn(drum, target));
        }
        foreach (Vehicle drum in Rotas.Where(r => r.Value.Wanted.Count == 0).Select(r => r.Key).ToArray()) Rotas.Remove(drum);
        Collect();
    }

    private static void Collect()
    {
        Heads.Clear();
        foreach (var (drum, rota) in Rotas)
            foreach (var (target, head) in rota.Lit) Heads.Add(new LitHead(drum, target, rota.Heads[head]));
    }

    private static bool HasGone(Vehicle target, Vehicle drum)
        => target.IsDisposed || InsideSpawner.Worker(target).Bubble is { } bubble && bubble != InsideSpawner.Worker(drum).Bubble;

    /// <summary>Null when the two are not in one frame just now.</summary>
    private static Vec3? PlaceIn(Vehicle drum, Vehicle target)
    {
        if (target.IsDisposed || InsideSpawner.Worker(target).Bubble is not { } bubble || bubble != InsideSpawner.Worker(drum).Bubble
            || !DrumIndex.TryGet(drum, out DrumInfo info)) return null;
        ReadOnlyPhysicsStates b = target.GetPhysicsStates(), d = drum.GetPhysicsStates();
        if (b.Origin.BubFrame != d.Origin.BubFrame || b.Origin.Parent != d.Origin.Parent) return null;
        double3 from = b.Kinematic.PositionPhys - d.Kinematic.PositionPhys + (b.Origin.PositionBub - d.Origin.PositionBub);
        return (from.Transform(d.Kinematic.Body2Phys.Inverse()) - info.CentreBody).Transform(info.Drum2Body.Inverse()).ToVec3();
    }

    /// <summary>
    /// A lit head's beam as a camera draws it: from the places at which this view shows drum and target, which are not quite those of the
    /// simulation point.
    /// </summary>
    public static SpotlightAim? AimIn(Camera camera, in LitHead lit, out double4x4 drum2Ego)
    {
        drum2Ego = double4x4.Identity;
        if (lit.Drum.IsDisposed || lit.Target.IsDisposed || Mod.Dims is not { } dims || !DrumIndex.TryGet(lit.Drum, out DrumInfo info)) return null;
        drum2Ego = info.ToEgo(lit.Drum, camera);
        if (!double4x4.Invert(drum2Ego, out double4x4 ego2Drum)) return null;
        Vec3 target = camera.GetPositionEgo(lit.Target).Transform(ego2Drum).ToVec3();
        return double.IsFinite(target.LengthSquared) ? SpotlightAim.At(dims, lit.Head, target, lit.Target.BoundingSphereRadiusBody) : null;
    }

    private static void BeforeRenderingResources()
    {
        Hits.Count(ref Hits.SpotlightFrame);
        if (DrumIndex.IsEmpty) return;
        try
        {
            foreach (IViewport view in ViewportRegistry.Views)
            {
                if (!view.Visible || view.LightMode == ViewportLightMode.None) continue;
                Camera camera = view.GetCamera();
                Daylight.Submit(view, camera);
                Fittings.Submit(view, camera);
                foreach (LitHead lit in Heads)
                    if (AimIn(camera, in lit, out double4x4 drum2Ego) is { } aim) Submit(view, in aim, in drum2Ego);
            }
        }
        catch (Exception ex)
        {
            if (ex.Message == _fault) return;
            _fault = ex.Message;
            Hits.Fault(ex);
            Console.WriteLine($"home2: searchlights: {ex}");
        }
    }

    private static void Submit(IViewport view, in SpotlightAim aim, in double4x4 drum2Ego)
    {
        double range = RangeOverReach * aim.Reach, part = aim.Distance / range;
        // As bright on every target, near or far, against the game's fall-off (LightPrePass.comp).
        double intensity = TargetLight * aim.Distance * aim.Distance / (1.0 - part * part * part * part);
        double3 lamp = aim.Lamp.ToDouble3().Transform(drum2Ego), ahead = (aim.Lamp + aim.Direction).ToDouble3().Transform(drum2Ego);
        Light light = Light.CreateSpotLight(lamp, ahead - lamp, (float)range, (float)aim.HalfAngle, (float)(Even * aim.HalfAngle), Colour,
            (float)intensity, ELightFlags.CastsShadows | ELightFlags.SoftShadows);
        Program.LightSystem.CreateLightInstance(light, view);
    }
}
