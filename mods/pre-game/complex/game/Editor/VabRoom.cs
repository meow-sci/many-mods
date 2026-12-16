using System;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using KSA.Rendering.Lighting;
using MeowSci.PreGame.Complex.Drawing;

namespace MeowSci.PreGame.Complex.Editor;

/// <summary>
/// The vehicle editor inside our VAB (docs/complex/integration.md, "Launch and editor"; design "Building in the VAB"). The game
/// builds a new craft in a <c>VehicleEditingSpace</c> ten solar radii out, asmb +X up, and draws a lit box round it. Here the site
/// is drawn round that space instead: <see cref="TryFrame"/> gives the site renderer a stand-in site frame in which the craft's
/// lowest point stands on the platform's deck in the VAB, centred over the VAB landmark where a launch puts it, with asmb +X up,
/// +Y east and +Z north as the game's launch turns it (<c>Vehicle.ComputeBody2Cce</c>). The editing space is moved round the
/// sun once so that the sun stands under the hall's floor: no glare, and the hall is lit the same at every hour by its own lamps
/// and the fill light of StaticShader. The game draws no static object's colour for a camera without a nearby celestial (only its
/// depth, which makes black shapes), so for those calls the camera is given a body without air. The box is skipped while the room is
/// drawn; the orbit camera is kept inside the hall. Main thread. Any failure three times switches the room off and the game's
/// own room is back the next frame.
/// </summary>
internal static class VabRoom
{
    private const int FailuresBeforeOff = 3;
    private const double WallMargin = 3.0;

    private delegate void GhostRender(VehicleEditor editor, ref double4x4 matrixVehicleAsmb2Ego, IViewport viewport, int frameIndex);

    private static GhostRender? _ghost;
    private static VehicleEditor? _session;
    private static bool _eligible;
    private static double3 _anchorAsmb = new(-2, 0, 0);
    private static double3 _deckSite;
    private static int _frames;
    private static Celestial? _airless;
    private static int _failures;

    public static bool Installed { get; private set; }

    public static string? Problem { get; private set; }

    /// <summary>The room is drawn this frame.</summary>
    public static bool Active { get; private set; }

    /// <summary>Times the camera was pulled back into the hall (for the harness).</summary>
    public static long CameraClamps { get; private set; }

    /// <summary>The craft's anchor in asmb metres (its lowest point, centred), and the deck point in the site frame it stands on.</summary>
    public static double3 Anchor => _anchorAsmb;

    public static double3 Deck => _deckSite;

    public static void Install(Harmony harmony)
    {
        var build = AccessTools.Method(typeof(VehicleEditor), nameof(VehicleEditor.Build), [typeof(Vehicle), typeof(bool)])
            ?? throw new MissingMethodException("VehicleEditor.Build(Vehicle, bool) is gone");
        var render = AccessTools.Method(typeof(VehicleEditor), nameof(VehicleEditor.UpdateRenderData))
            ?? throw new MissingMethodException("VehicleEditor.UpdateRenderData is gone");
        var ghost = AccessTools.Method(typeof(VehicleEditor), "UpdateGhostRenderData")
            ?? throw new MissingMethodException("VehicleEditor.UpdateGhostRenderData is gone");
        var frame = AccessTools.Method(typeof(VehicleEditor), nameof(VehicleEditor.OnFrame))
            ?? throw new MissingMethodException("VehicleEditor.OnFrame is gone");
        var dispose = AccessTools.Method(typeof(VehicleEditor), nameof(VehicleEditor.Dispose))
            ?? throw new MissingMethodException("VehicleEditor.Dispose is gone");
        var colour = AccessTools.Method(typeof(StaticObjectRenderer), "WriteCommandsColor")
            ?? throw new MissingMethodException("StaticObjectRenderer.WriteCommandsColor is gone");
        _ghost = AccessTools.MethodDelegate<GhostRender>(ghost);
        harmony.Patch(colour, prefix: new HarmonyMethod(typeof(VabRoom), nameof(BeforeStaticColour)),
            finalizer: new HarmonyMethod(typeof(VabRoom), nameof(AfterStaticColour)));
        harmony.Patch(build, postfix: new HarmonyMethod(typeof(VabRoom), nameof(AfterBuild)));
        harmony.Patch(render, prefix: new HarmonyMethod(typeof(VabRoom), nameof(BeforeRenderData)));
        harmony.Patch(frame, postfix: new HarmonyMethod(typeof(VabRoom), nameof(AfterFrame)));
        harmony.Patch(dispose, postfix: new HarmonyMethod(typeof(VabRoom), nameof(AfterDispose)));
        Installed = true;
    }

    /// <summary>
    /// The stand-in site frame for the editor's camera: the site's origin in Ego and its axes in Ecl directions. False when the
    /// room is not drawn (no editor, an edited craft in flight, switched off, failed): the renderer then uses the real site.
    /// </summary>
    public static bool TryFrame(Camera camera, out double3 origin, out double3 east, out double3 north, out double3 up)
    {
        origin = east = north = up = default;
        if (!Active || Program.Editor is not { } editor || !ReferenceEquals(editor, _session)) return false;
        var space = editor.EditingSpace;
        up = double3.UnitX.Transform(space.Asmb2Ecl);
        east = double3.UnitY.Transform(space.Asmb2Ecl);
        north = double3.UnitZ.Transform(space.Asmb2Ecl);
        double3 anchorEgo = camera.GetPositionEgo(space) + _anchorAsmb.Transform(space.Asmb2Ecl);
        origin = anchorEgo - east * _deckSite.X - north * _deckSite.Y - up * _deckSite.Z;
        return true;
    }

    /// <summary>
    /// <c>WriteCommandsColor</c> returns at once when the camera has no nearby celestial, as in the editing space. It reads from
    /// the body only whether it has air (no: our shader then knows the editor's hall) and its texture set for terrain pieces.
    /// </summary>
    private static void BeforeStaticColour(IViewport viewport, out Camera? __state)
    {
        __state = null;
        if (!Active || _airless == null || viewport.GetCamera() is not { NearbyCelestial: null } camera) return;
        camera.NearbyCelestial = _airless;
        __state = camera;
    }

    private static void AfterStaticColour(Camera? __state)
    {
        if (__state != null) __state.NearbyCelestial = null;
    }

    private static Celestial? FindAirless()
    {
        if (Universe.CurrentSystem is not { } system) return null;
        foreach (Astronomical body in system.All.AsSpan())
            if (body is Celestial celestial && celestial.GetAtmosphereReference() == null) return celestial;
        return null;
    }

    private static bool Wanted(LaunchComplexSystem system)
    {
        if (!ComplexOptions.EditorRoom || !ComplexOptions.Draw || _failures >= FailuresBeforeOff || !_eligible) return false;
        if (Program.Editor is not { } editor || !ReferenceEquals(editor, _session) || SiteRenderer.Current == null) return false;
        if (!system.TryGetSite(out _)) return false;
        if (ComplexOptions.EditorRoomEverywhere || Launch.EditorVisit.Opener != null) return true;
        return Launch.LaunchLocations.ChosenLocation() is { } key && LaunchComplexSystem.IsOurs(key);
    }

    private static void AfterBuild(VehicleEditor __instance, Vehicle? existingVehicle, bool newVehicle)
    {
        try
        {
            _session = __instance;
            _frames = 0;
            _anchorAsmb = new double3(-2, 0, 0);
            // An edited craft in flight keeps the game's frame: only a new craft is built in the hall.
            _eligible = existingVehicle == null || newVehicle;
            if (!_eligible || LaunchComplexSystem.Current is not { } system || !system.TryGetSite(out SiteFrame site) || system.Layout is not { } layout)
            {
                _eligible = false;
                return;
            }
            var earth = site.Body;
            if (earth.GetLocation(LaunchComplexSystem.VabLandmark) is { } vab)
            {
                vab.GetAxesCcf(out double3 vabUp, out _, out _);
                double3 p = site.FromCcf(vabUp * (earth.MeanRadius + site.OriginHeight));
                _deckSite = new double3(p.X, p.Y, layout.DeckZ);
            }
            else _deckSite = new double3(layout.Vab.Centre.X, layout.Vab.Centre.Y, layout.DeckZ);
            _airless = FindAirless();
            if (_airless == null)
            {
                _eligible = false; // nothing to draw the hall with: the game's own room
                return;
            }
            if (ComplexOptions.EditorRoom) PutSunUnderFloor(__instance);
        }
        catch (Exception ex)
        {
            Fail("the editor room could not be set up: " + ex.Message);
        }
    }

    /// <summary>
    /// Moves the editing space to 130 solar radii (0.6 AU, clear of the planets' 80,000 km) with the sun under the hall's floor and
    /// a little to one side (asmb +X is up). At the game's own 10 radii the sun's glare covers the whole picture.
    /// </summary>
    private static void PutSunUnderFloor(VehicleEditor editor)
    {
        var sun = Universe.CurrentSystem?.GetWorldSun();
        if (sun == null) return;
        var space = editor.EditingSpace;
        double3 toSunEcl = new double3(-0.8, -0.45, -0.4).Normalized().Transform(space.Asmb2Ecl);
        space.PositionEcl = sun.GetPositionEcl() - toSunEcl * (130.0 * sun.MeanRadius);
    }

    private static bool BeforeRenderData(VehicleEditor __instance, ref double4x4 matrixVehicleAsmb2Ego, IViewport viewport, int frameIndex)
    {
        if (!Active || !ReferenceEquals(__instance, _session) || _ghost == null) return true;
        try
        {
            // The game's own method draws the held part's ghost, then the box and its six lamps: the ghost and the lamps here.
            _ghost(__instance, ref matrixVehicleAsmb2Ego, viewport, frameIndex);
            LightCraft(matrixVehicleAsmb2Ego.Translation, viewport);
            return false;
        }
        catch (Exception ex)
        {
            Fail("the editor's own drawing failed in the hall: " + ex.Message);
            return true;
        }
    }

    /// <summary>The craft's light as in the game's own room: six wide lamps round it (<c>VehicleEditor.UpdateRenderData</c>), all white here.</summary>
    private static void LightCraft(double3 centre, IViewport viewport)
    {
        var colour = new float3(0.95f, 0.95f, 1f);
        for (int i = 0; i < 6; i++)
        {
            double sign = (i & 1) == 0 ? 1.0 : -1.0;
            double3 axis = (i >> 1) switch { 0 => new double3(sign, 0, 0), 1 => new double3(0, sign, 0), _ => new double3(0, 0, sign) };
            Program.LightSystem.CreateLightInstance(Light.CreateSpotLight(centre + axis * 130.0, -axis, 380f, 0.8f, 0.4f, colour, 5000f), viewport);
        }
    }

    private static void AfterFrame(VehicleEditor __instance, IGameViewport inViewport)
    {
        if (!ReferenceEquals(__instance, _session) || LaunchComplexSystem.Current is not { } system)
        {
            Active = false;
            return;
        }
        try
        {
            Active = Wanted(system);
            if (!Active) return;
            if (_frames++ % 15 == 0) UpdateAnchor(__instance);
            if (system.Layout is { } layout && inViewport.GetCamera() is { } camera) KeepCameraInside(__instance, camera, layout);
        }
        catch (Exception ex)
        {
            Fail("the editor room failed: " + ex.Message);
        }
    }

    /// <summary>The craft's lowest point stands on the deck, centred over the landmark; an empty editor holds the first part 2 m up.</summary>
    private static void UpdateAnchor(VehicleEditor editor)
    {
        var parts = editor.EditingSpace.Parts;
        if (parts == null)
        {
            _anchorAsmb = new double3(-2, 0, 0);
            return;
        }
        var (min, max) = parts.ComputeBoundingBoxAsmb();
        if (!(min.X <= max.X) || !double.IsFinite(min.X) || !double.IsFinite(max.X)) return;
        _anchorAsmb = new double3(min.X, (min.Y + max.Y) * 0.5, (min.Z + max.Z) * 0.5);
    }

    /// <summary>
    /// The orbit camera stays in the hall: the egg of layout.json <c>vab</c> less a wall margin, over the VAB's floor. Its target
    /// is kept over the floor, and its distance is shortened where the line from the target would leave the hall.
    /// </summary>
    private static void KeepCameraInside(VehicleEditor editor, Camera camera, Core.SiteLayout layout)
    {
        if (Program.MainViewport.Mode == CameraMode.Free || !TryFrame(camera, out double3 origin, out double3 east, out double3 north, out double3 up)) return;
        var space = editor.EditingSpace;
        double3 targetEgo = camera.GetPositionEgo(space) + editor.CameraOffset;
        double3 target = ToSite(targetEgo, origin, east, north, up);
        double floor = layout.FloorZ + 1.0;
        if (target.Z < floor)
        {
            editor.CameraOffset += up * (floor - target.Z);
            target = new double3(target.X, target.Y, floor);
        }
        double3 cam = ToSite(double3.Zero, origin, east, north, up);
        double3 d = cam - target;
        double length = d.Length();
        if (length < 1e-6) return;
        double3 dir = d / length;
        double wanted = space.OrbitView.DistancePower; // the editing space's radius is 1 m: the power is metres
        if (Inside(target + dir * wanted, layout)) return;
        double lo = 0, hi = wanted;
        for (int i = 0; i < 24; i++)
        {
            double mid = (lo + hi) * 0.5;
            if (Inside(target + dir * mid, layout)) lo = mid; else hi = mid;
        }
        space.OrbitView.DistancePower = Math.Max(lo, 2.0);
        CameraClamps++;
    }

    private static double3 ToSite(double3 ego, double3 origin, double3 east, double3 north, double3 up)
    {
        double3 d = ego - origin;
        return new double3(double3.Dot(d, east), double3.Dot(d, north), double3.Dot(d, up));
    }

    /// <summary>Inside the VAB's egg (round to its bulge, then an ellipse to the top) less <see cref="WallMargin"/>, over its floor.</summary>
    internal static bool Inside(double3 p, Core.SiteLayout layout)
    {
        var vab = layout.Vab;
        double z = p.Z;
        if (z < layout.FloorZ + 0.5 || z > vab.TopZ - WallMargin * 2) return false;
        double radius = z <= vab.BulgeZ
            ? vab.BaseRadius + (vab.BulgeRadius - vab.BaseRadius) * Math.Max(0, z) / vab.BulgeZ
            : vab.BulgeRadius * Math.Sqrt(Math.Max(0, 1 - Math.Pow((z - vab.BulgeZ) / (vab.TopZ - vab.BulgeZ), 2)));
        double dx = p.X - vab.Centre.X, dy = p.Y - vab.Centre.Y;
        return dx * dx + dy * dy <= Math.Pow(Math.Max(0, radius - WallMargin), 2);
    }

    private static void AfterDispose(VehicleEditor __instance)
    {
        if (!ReferenceEquals(__instance, _session)) return;
        _session = null;
        _eligible = false;
        Active = false;
    }

    private static void Fail(string why)
    {
        _failures++;
        Active = false;
        Console.WriteLine("pre-game: launch-complex: " + why);
        if (_failures >= FailuresBeforeOff)
        {
            Problem = "the VAB round the vehicle editor is off after three failures: " + why;
            Console.WriteLine("pre-game: launch-complex: " + Problem);
        }
    }
}
