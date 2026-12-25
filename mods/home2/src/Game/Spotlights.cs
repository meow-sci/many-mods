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
/// <param name="Target">What it follows, or null in the disco, where it looks <paramref name="Ahead"/>, in the drum's frame.</param>
internal readonly record struct LitHead(Vehicle Drum, Vehicle? Target, SpotlightHead Head, int Index, Vec3 Ahead, float3 Colour);

/// <summary>
/// The searchlights on the drum's axis: who is lit by which head, decided once a frame at the simulation point, and the game's lights
/// for them, made anew for every view of every frame. <see cref="SpotlightBeams"/> draws the light in the air.
/// </summary>
internal static class Spotlights
{
    /// <summary>What a head's light adds on its target, in the game's units: light intensity over squared distance.</summary>
    private const float TargetLight = 11f;

    /// <summary>The same for the disco, on the floor.</summary>
    private const float DiscoLight = 14f;

    /// <summary>Radius of a light of the disco on the floor straight below it, m.</summary>
    private const double DiscoRadiusM = 9.0;

    /// <summary>So many of the disco's lights throw shadows, the ones nearest to the camera: the game keeps few maps for them, and searchlights
    /// on targets come first.</summary>
    private const int DiscoShadows = 6;

    /// <summary>No disco in a drum further from what is watched than this, m.</summary>
    private const double DiscoSeenM = 5000.0;

    /// <summary>The full light inside this part of the cone's angle; it falls to nothing at its edge.</summary>
    private const double Even = 0.7;

    /// <summary>The game fades a light out towards its range; over the beam's reach.</summary>
    private const double RangeOverReach = 1.6;

    private static readonly float3 Colour = new(0.90f, 0.96f, 1.0f);

    private static readonly Dictionary<Vehicle, SpotlightRota<Vehicle>> Rotas = [];
    private static readonly List<LitHead> Heads = [];
    private static readonly List<(float3 Colour, SpotlightAim Aim, double4x4 Drum2Ego, double Away)> Wanderers = [];
    private static string? _fault;

    private static SpotlightHead[]? _all;

    /// <summary>Every head, lit or not.</summary>
    public static SpotlightHead[] HeadsOf(DrumDims dims) => _all ??= SpotlightHeads.Places(dims);

    /// <summary>The way a head of a drum looks, in the drum's frame; null when it is not lit.</summary>
    public static Vec3? AheadOf(Vehicle drum, int head)
    {
        foreach (LitHead lit in Heads)
        {
            if (lit.Drum != drum || lit.Index != head) continue;
            if (lit.Target is not { } target) return lit.Ahead;
            return PlaceIn(drum, target) is { } at && (at - lit.Head.Lamp).Length is > 0.1 and var far ? 1.0 / far * (at - lit.Head.Lamp) : null;
        }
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
        if (Rotas.Count == 0 && !DiscoShow.IsOn)
        {
            Heads.Clear();
            return;
        }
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
            foreach (var (target, head) in rota.Lit) Heads.Add(new LitHead(drum, target, rota.Heads[head], head, Vec3.Zero, Colour));
        if (!DiscoShow.IsOn || Mod.Dims is not { } dims) return;
        SpotlightHead[] all = HeadsOf(dims);
        foreach (Vehicle drum in DrumIndex.Vehicles.Where(IsNear))
            for (int i = 0; i < all.Length; i++)
                if (!(Rotas.TryGetValue(drum, out SpotlightRota<Vehicle>? rota) && rota.Lit.Values.Contains(i)) && DiscoShow.Of(all, i) is { } show)
                    Heads.Add(new LitHead(drum, null, all[i], i, show.Ahead, new float3((float)show.Colour.R, (float)show.Colour.G, (float)show.Colour.B)));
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
        if (lit.Drum.IsDisposed || lit.Target is { IsDisposed: true } || Mod.Dims is not { } dims || !DrumIndex.TryGet(lit.Drum, out DrumInfo info)) return null;
        drum2Ego = info.ToEgo(lit.Drum, camera);
        if (lit.Target is not { } followed) return SpotlightAim.Along(dims, lit.Head, lit.Ahead, DiscoRadiusM);
        if (!double4x4.Invert(drum2Ego, out double4x4 ego2Drum)) return null;
        Vec3 target = camera.GetPositionEgo(followed).Transform(ego2Drum).ToVec3();
        return double.IsFinite(target.LengthSquared) ? SpotlightAim.At(dims, lit.Head, target, followed.BoundingSphereRadiusBody) : null;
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
                Wanderers.Clear();
                foreach (LitHead lit in Heads)
                {
                    if (AimIn(camera, in lit, out double4x4 drum2Ego) is not { } aim) continue;
                    if (lit.Target != null) Submit(view, in aim, in drum2Ego, lit.Colour, TargetLight, shadows: true);
                    else Wanderers.Add((lit.Colour, aim, drum2Ego, (aim.Lamp + aim.Reach * aim.Direction).ToDouble3().Transform(drum2Ego).Length()));
                }
                Wanderers.Sort(static (a, b) => a.Away.CompareTo(b.Away));
                for (int i = 0; i < Wanderers.Count; i++)
                {
                    var (colour, aim, drum2Ego, _) = Wanderers[i];
                    Submit(view, in aim, in drum2Ego, colour, DiscoLight, shadows: i < DiscoShadows);
                }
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

    private static bool IsNear(Vehicle drum)
    {
        foreach (IGameViewport view in ViewportRegistry.GameViews)
            if (view.BaseCamera.GetPositionEgo(drum).Length() < DiscoSeenM) return true;
        return false;
    }

    private static void Submit(IViewport view, in SpotlightAim aim, in double4x4 drum2Ego, float3 colour, float bright, bool shadows)
    {
        double range = RangeOverReach * aim.Reach, part = aim.Distance / range;
        // As bright on every target, near or far, against the game's fall-off (LightPrePass.comp).
        double intensity = bright * aim.Distance * aim.Distance / (1.0 - part * part * part * part);
        double3 lamp = aim.Lamp.ToDouble3().Transform(drum2Ego), ahead = (aim.Lamp + aim.Direction).ToDouble3().Transform(drum2Ego);
        Light light = Light.CreateSpotLight(lamp, ahead - lamp, (float)range, (float)aim.HalfAngle, (float)(Even * aim.HalfAngle), colour,
            (float)intensity, shadows ? ELightFlags.CastsShadows | ELightFlags.SoftShadows : ELightFlags.None);
        Program.LightSystem.CreateLightInstance(light, view);
    }
}
