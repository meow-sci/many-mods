using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Numerics;
using System.Runtime.CompilerServices;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Drawing;

/// <summary>
/// Draws the site's pieces and props (docs/complex/integration.md, "Drawing"). The per-viewport call to
/// <c>Universe.UpdateRenderData(IViewport, int)</c> in <c>Program.UpdateRenderingResources</c> is wrapped so the site is
/// submitted immediately after native universe geometry, before instance uploads, in flight and in the editor. It culls
/// the scene for that viewport's camera (<see cref="ZoneCuller"/>: nothing beyond 60 km, pieces by sphere
/// against the frustum and their draw distance, props by 12 m cells) and hands each kept instance to the game's own
/// static object renderer with <c>StaticObject.UpdateRenderData(viewport, frameIndex, in matrixAsmb2Ego)</c>, the call the
/// game makes for a launch pad. Matrices are built as the game builds a pad's: rows (up, east, north, position) in the
/// camera-relative frame (Ego), the static object's asset frame being +X up, +Y east, +Z north, here turned by the
/// piece's yaw and scaled by a prop's scale. Allocates nothing per frame; counts what it drew and what it cost.
/// </summary>
internal sealed class SiteRenderer
{
    private const int FailuresBeforeOff = 3;

    private readonly LaunchComplexSystem _system;
    private readonly SceneFile _scene;
    private readonly ZoneCuller _culler;
    private readonly StaticObject?[] _pieceObjects;
    private readonly StaticObject?[] _propObjects;
    private int[][] _pieceCasters = [], _propCasters = [];
    // Per piece and per prop place: the asset axes and origin in the site frame (x east, y north, z up).
    private readonly double3[] _pieceEast, _pieceNorth, _pieceUp, _piecePos;
    private readonly double3[] _placeEast, _placeNorth, _placePos;
    private readonly double[] _placeScale;
    // Prop places not drawn: where a golf cart of the scene stands as a vehicle (Carts.CartFleet).
    private readonly bool[] _placeHidden;
    private readonly System.Numerics.Plane[] _planes = new System.Numerics.Plane[6];
    private readonly bool[] _drawn;
    // Pieces that ride the platform, put where the platform stands (MovingPose) whenever its rail distance changes.
    private readonly int[] _platformPieces;
    private PlatformPose? _platformPose;
    internal PlatformPose? MainPlatformPose { get; private set; }

    internal bool MeasureRenderAlignment { get; set; }
    internal double MaximumRenderOffset { get; private set; }
    internal double MaximumRenderTurn { get; private set; }
    internal int SecondaryRenderSamples { get; private set; }
    internal double WorstRenderDistance { get; private set; }
    internal double RenderedPlatformDistance { get; private set; } = double.NaN;
    internal (double Along, double Across, double Up, double Turn)? RenderedCraftOffset { get; private set; }
    // Pieces of the dish, turned by DishControl whenever its angles change.
    private readonly int[] _dishPieces;
    private readonly int _dishGlowPiece;
    private readonly Vector3? _dishBowlPivot;
    private double _dishAzimuth = double.NaN, _dishZenith = double.NaN;

    /// <summary>The site's lights, handed to the game's light system each frame.</summary>
    public SiteLights Lights { get; }
    private readonly ConditionalWeakTable<IViewport, SiteLights> _auxiliaryLights = new();
    private bool _resolved;

    /// <summary>Metres from the camera within which casting pieces out of view are handed over for their shadows.</summary>
    internal const float ShadowReach = 500f;
    private int _failures;

    public SiteRenderer(LaunchComplexSystem system, SceneFile scene, ZoneCuller culler)
    {
        _system = system;
        _scene = scene;
        _culler = culler;
        int n = scene.Pieces.Count;
        _pieceObjects = new StaticObject?[n];
        _drawn = new bool[n];
        Lights = new SiteLights(scene);
        _pieceEast = new double3[n];
        _pieceNorth = new double3[n];
        _pieceUp = new double3[n];
        _piecePos = new double3[n];
        _dishGlowPiece = -1;
        for (int i = 0; i < n; i++)
        {
            var piece = scene.Pieces[i];
            if (piece.Object == "PreGameComplex_Dish_Glow") _dishGlowPiece = i;
            if (piece.Moves == "dish-bowl") _dishBowlPivot = piece.Pivot;
            Axes(piece.Yaw, 1, out _pieceEast[i], out _pieceNorth[i]);
            _pieceUp[i] = new double3(0, 0, 1);
            _piecePos[i] = new double3(piece.Position.X, piece.Position.Y, piece.Position.Z);
        }
        _platformPieces = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Where(System.Linq.Enumerable.Range(0, n),
            i => scene.Pieces[i].Moves == "platform"));
        _dishPieces = System.Linq.Enumerable.ToArray(System.Linq.Enumerable.Where(System.Linq.Enumerable.Range(0, n),
            i => scene.Pieces[i].Moves is "dish-turret" or "dish-bowl"));
        var places = culler.Places;
        _propObjects = new StaticObject?[scene.Props.Count];
        _placeEast = new double3[places.Length];
        _placeNorth = new double3[places.Length];
        _placePos = new double3[places.Length];
        _placeScale = new double[places.Length];
        _placeHidden = new bool[places.Length];
        for (int i = 0; i < places.Length; i++)
        {
            var place = places[i];
            Axes(place.Yaw, place.Scale, out _placeEast[i], out _placeNorth[i]);
            _placePos[i] = new double3(place.Position.X, place.Position.Y, place.Position.Z);
            _placeScale[i] = place.Scale;
        }
    }

    /// <summary>Every prop place is drawn again.</summary>
    internal void ShowAllProps() => Array.Clear(_placeHidden);

    /// <summary>Places of these static objects within a metre of (x, y) are not drawn.</summary>
    internal void HideProps(System.Collections.Generic.IReadOnlyList<string> objects, double x, double y)
    {
        var cells = _culler.AllCells;
        foreach (var cell in cells)
        {
            bool named = false;
            foreach (string o in objects) named |= o == _scene.Props[cell.Group].Object;
            if (!named) continue;
            for (int k = cell.Start; k < cell.Start + cell.Count; k++)
            {
                double dx = _placePos[k].X - x, dy = _placePos[k].Y - y;
                if (dx * dx + dy * dy < 1) _placeHidden[k] = true;
            }
        }
    }

    /// <summary>The renderer of the running system, or null; set by the system.</summary>
    internal static SiteRenderer? Current { get; set; }

    /// <summary>Why drawing is off after a failure, or null.</summary>
    internal static string? Problem { get; private set; }

    public int PiecesDrawn { get; private set; }

    public int PropsDrawn { get; private set; }

    /// <summary>Pieces out of view handed over only for their shadows, last frame.</summary>
    public int ShadowOnlyPieces { get; private set; }

    public int CellsVisible { get; private set; }

    public bool PropCellsReused { get; private set; }

    public int MissingObjects { get; private set; }

    public string? FirstMissing { get; private set; }

    public double CameraDistance { get; private set; }

    /// <summary>Frames drawn, their summed CPU time in stopwatch ticks and bytes allocated, since the last reset.</summary>
    public long Frames { get; private set; }

    public long Ticks { get; private set; }

    public long AllocatedBytes { get; private set; }

    public long MaxTicks { get; private set; }

    public void ResetCounters()
    {
        Frames = 0;
        Ticks = 0;
        AllocatedBytes = 0;
        MaxTicks = 0;
    }

    internal void ResetRenderAlignment()
    {
        MaximumRenderOffset = 0;
        MaximumRenderTurn = 0;
        SecondaryRenderSamples = 0;
        WorstRenderDistance = 0;
        RenderedCraftOffset = null;
    }

    internal static void Install(Harmony harmony)
    {
        var target = AccessTools.DeclaredMethod(typeof(Program), nameof(Program.UpdateRenderingResources), [typeof(int)])
            ?? throw new MissingMethodException("Program.UpdateRenderingResources(int) is gone");
        harmony.Patch(target, transpiler: new HarmonyMethod(typeof(SiteRenderer), nameof(InsertSiteSubmission)));
    }

    private static IEnumerable<CodeInstruction> InsertSiteSubmission(IEnumerable<CodeInstruction> instructions)
    {
        // Universe.UpdateRenderData is a tiny forwarding method. If another mod (such as purr2d2)
        // patches the frame caller first, its compiled copy can inline that forwarder before our
        // postfix is installed. Rewrite the call in the caller itself, independent of patch order.
        var universe = AccessTools.DeclaredMethod(typeof(Universe), nameof(Universe.UpdateRenderData), [typeof(IViewport), typeof(int)])
            ?? throw new MissingMethodException("Universe.UpdateRenderData(IViewport, int) is gone");
        var upload = AccessTools.DeclaredMethod(typeof(StaticObjectRenderer), nameof(StaticObjectRenderer.UpdateRenderData), [typeof(IViewport), typeof(int)])
            ?? throw new MissingMethodException("StaticObjectRenderer.UpdateRenderData(IViewport, int) is gone");
        var wrapper = AccessTools.DeclaredMethod(typeof(SiteRenderer), nameof(UpdateUniverseAndSite))
            ?? throw new MissingMethodException(nameof(UpdateUniverseAndSite));
        var codes = new List<CodeInstruction>(instructions);
        int call = codes.FindIndex(c => c.Calls(universe));
        int write = codes.FindIndex(c => c.Calls(upload));
        if (call < 0 || codes.FindLastIndex(c => c.Calls(universe)) != call
            || write <= call || codes.FindLastIndex(c => c.Calls(upload)) != write)
            throw new InvalidOperationException("The per-viewport universe submission before static-object upload has moved or is ambiguous.");

        // The wrapper consumes the same arguments and returns void, preserving the native call,
        // the surrounding branch labels and exception boundaries, and any other caller patches.
        codes[call] = new CodeInstruction(codes[call]) { operand = wrapper };
        return codes;
    }

    private static void UpdateUniverseAndSite(IViewport viewport, int frameIndex)
    {
        Universe.UpdateRenderData(viewport, frameIndex);
        StaticShader.ApplyPending();
        if (!ComplexOptions.Draw || Current is not { } renderer) return;
        renderer.Draw(viewport, frameIndex);
    }

    private void Draw(IViewport viewport, int frameIndex)
    {
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        long start = Stopwatch.GetTimestamp();
        bool collect = false;
        try
        {
            if (!_system.TryGetSite(out SiteFrame site)) return;
            if (!_resolved) Resolve();
            var camera = viewport.GetCamera();
            if (_system.Moving is { } moving && _system.Run != null)
            {
                // In the editor the platform waits where a VAB launch puts it. In flight the render pose
                // follows the displayed craft, which can be a step behind the physical deck.
                var (distance, pose) = Editor.VabRoom.Active
                    ? (0.0, moving.AtDistance(0)) : Platform.PlatformCarrier.DrawnPose(_system, site, camera, MeasureRenderAlignment);
                if (pose != _platformPose) PlacePlatform(moving, pose);
                bool main = viewport.IsMain();
                if (main) MainPlatformPose = pose;
                if (MeasureRenderAlignment)
                {
                    var sampled = Platform.PlatformCarrier.RenderedOffset(site, camera, pose);
                    if (main)
                    {
                        RenderedPlatformDistance = distance;
                        RenderedCraftOffset = sampled;
                    }
                    if (sampled is { } offset)
                    {
                        if (!main) SecondaryRenderSamples++;
                        double error = Math.Sqrt(offset.Along * offset.Along + offset.Across * offset.Across + offset.Up * offset.Up);
                        if (error > MaximumRenderOffset)
                        {
                            MaximumRenderOffset = error;
                            WorstRenderDistance = distance;
                        }
                        MaximumRenderTurn = Math.Max(MaximumRenderTurn, Math.Abs(offset.Turn));
                    }
                }
            }
            var dish = _system.Dish.Motion;
            if (dish.Azimuth != _dishAzimuth || dish.Zenith != _dishZenith) PlaceDish();
            var body = site.Body;
            doubleQuat ccf2cce = body.GetCcf2Cce();
            doubleQuat cce2ccf = body.GetCce2Ccf();
            double3 east, north, up, origin, cameraSite, forward, cameraUp;
            if (Editor.VabRoom.TryFrame(camera, out origin, out east, out north, out up))
            {
                // The vehicle editor's stand-in frame round its craft (axes in Ecl directions, origin in Ego).
                cameraSite = new double3(-double3.Dot(origin, east), -double3.Dot(origin, north), -double3.Dot(origin, up));
                double3 f = camera.GetForwardEcl(), u = camera.GetUpEcl();
                forward = new double3(double3.Dot(f, east), double3.Dot(f, north), double3.Dot(f, up));
                cameraUp = new double3(double3.Dot(u, east), double3.Dot(u, north), double3.Dot(u, up));
            }
            else
            {
                east = site.EastCcf.Transform(ccf2cce); north = site.NorthCcf.Transform(ccf2cce); up = site.UpCcf.Transform(ccf2cce);
                origin = site.ToEgo(double3.Zero, camera);
                // The camera in the site frame: the Ego frame's origin is the camera.
                cameraSite = site.FromEgo(double3.Zero, camera);
                forward = site.DirectionFromCcf(camera.GetForwardEcl().Transform(cce2ccf));
                cameraUp = site.DirectionFromCcf(camera.GetUpEcl().Transform(cce2ccf));
            }
            CameraDistance = cameraSite.Length();
            var cameraPos = new Vector3((float)cameraSite.X, (float)cameraSite.Y, (float)cameraSite.Z);
            var forwardF = Vector3.Normalize(new Vector3((float)forward.X, (float)forward.Y, (float)forward.Z));
            var upF = Vector3.Normalize(new Vector3((float)cameraUp.X, (float)cameraUp.Y, (float)cameraUp.Z));
            float fov = camera.GetFieldOfView(); // radians (SetFieldOfView takes degrees)
            float aspect = camera.AspectRatio > 0 ? camera.AspectRatio : 16f / 9f;
            SiteFrustum.FromCamera(cameraPos, forwardF, upF, fov, aspect, camera.NearPlane, ZoneCuller.SiteRange, _planes);
            _culler.Cull(cameraPos, forwardF, _planes);

            collect = RenderDiagnostics.BeginGeometry(viewport);
            bool filtering = RenderDiagnostics.HideGlass || RenderDiagnostics.HiddenZone != null;
            bool shadows = ComplexOptions.Shadows && SiteShadows.Installed && !RenderDiagnostics.HideShadows;
            bool dishLights = _system.Dish.LightsEnabled;
            var shadowBounds = shadows ? SiteShadows.NoteSite(viewport, frameIndex, origin, east, north, up) : null;

            int pieces = 0;
            foreach (int i in _culler.Pieces)
            {
                _drawn[i] = true;
                if (!dishLights && i == _dishGlowPiece) continue;
                if (_pieceObjects[i] is not { } so) continue;
                var piece = _scene.Pieces[i];
                if (filtering && RenderDiagnostics.Hidden(so, piece.Zone)) continue;
                var m = Matrix(origin, east, north, up, _pieceEast[i], _pieceNorth[i], _pieceUp[i], 1, _piecePos[i]);
                so.UpdateRenderData(viewport, frameIndex, in m);
                if (collect) RenderDiagnostics.AddGeometry(so, piece.Zone, offscreen: false);
                if (shadowBounds != null)
                    SiteShadows.AddBounds(shadowBounds, _pieceCasters[i], _culler.PieceCentre(i), piece.SphereRadius);
                pieces++;
            }

            // KSA uploads offscreen casters to the depth and colour passes too. Keep nearby casting pieces
            // whenever their shadow can reach the view, including those upstream of the cascade's near plane.
            int casters = 0;
            if (shadows)
            {
                bool testRay = SiteShadows.TryShadowRay(viewport, frameIndex, out var ray, out float padding);
                var all = _scene.Pieces;
                for (int i = 0; i < all.Count; i++)
                {
                    if (_drawn[i] || !all[i].Shadow || _pieceObjects[i] is not { } so) continue;
                    if (!dishLights && i == _dishGlowPiece) continue;
                    var c = _culler.PieceCentre(i);
                    if (Vector3.Distance(c, cameraPos) - all[i].SphereRadius > ShadowReach) continue;
                    if (testRay && !SiteFrustum.CanCastInto(_planes, c, all[i].SphereRadius + padding, ray)) continue;
                    if (filtering && RenderDiagnostics.Hidden(so, all[i].Zone)) continue;
                    var m = Matrix(origin, east, north, up, _pieceEast[i], _pieceNorth[i], _pieceUp[i], 1, _piecePos[i]);
                    so.UpdateRenderData(viewport, frameIndex, in m);
                    if (collect) RenderDiagnostics.AddGeometry(so, all[i].Zone, offscreen: true);
                    if (shadowBounds != null)
                        SiteShadows.AddBounds(shadowBounds, _pieceCasters[i], c, all[i].SphereRadius);
                    casters++;
                }
            }
            foreach (int i in _culler.Pieces) _drawn[i] = false;
            ShadowOnlyPieces = casters;

            var lights = LightsFor(viewport);
            if (ComplexOptions.Lights && !RenderDiagnostics.HideLights && CameraDistance < SiteLights.FadeEnd)
                lights.Add(viewport, camera, cameraSite, origin, east, north, up, dishLights);
            else lights.Clear();

            int props = 0;
            var cells = _culler.AllCells;
            foreach (int c in _culler.Cells)
            {
                var cell = cells[c];
                if (_propObjects[cell.Group] is not { } so) continue;
                var group = _scene.Props[cell.Group];
                if (filtering && RenderDiagnostics.Hidden(so, group.Zone)) continue;
                for (int k = cell.Start; k < cell.Start + cell.Count; k++)
                {
                    if (_placeHidden[k]) continue;
                    var m = Matrix(origin, east, north, up, _placeEast[k], _placeNorth[k], new double3(0, 0, 1), _placeScale[k], _placePos[k]);
                    so.UpdateRenderData(viewport, frameIndex, in m);
                    if (collect) RenderDiagnostics.AddGeometry(so, group.Zone, offscreen: false);
                    if (shadowBounds != null)
                        SiteShadows.AddBounds(shadowBounds, _propCasters[cell.Group], _culler.Places[k].Position,
                            group.Sphere * _culler.Places[k].Scale);
                    props++;
                }
            }
            PiecesDrawn = pieces;
            PropsDrawn = props;
            CellsVisible = _culler.Cells.Length;
            PropCellsReused = _culler.PropCellsReused;
        }
        catch (Exception ex)
        {
            if (++_failures >= FailuresBeforeOff)
            {
                ComplexOptions.Draw = false;
                Problem = "drawing switched off after three failures: " + ex.Message;
                Console.WriteLine("ooo-launch-complex: launch-complex: " + Problem + " " + ex);
            }
        }
        finally
        {
            if (!collect)
            {
                long ticks = Stopwatch.GetTimestamp() - start;
                Frames++;
                Ticks += ticks;
                if (ticks > MaxTicks) MaxTicks = ticks;
                AllocatedBytes += GC.GetAllocatedBytesForCurrentThread() - allocated;
            }
        }
    }

    private SiteLights LightsFor(IViewport viewport)
    {
        if (viewport.IsMain()) return Lights;
        if (SiteViews.LightsFor(viewport) is { } siteLights) return siteLights;
        // Wheel cameras, crew portraits and other game viewports must not share the main view's
        // fade history or clear its selected lights. Allocate a history only once per live viewport.
        if (_auxiliaryLights.TryGetValue(viewport, out var lights)) return lights;
        lights = Lights.ForCamera();
        _auxiliaryLights.Add(viewport, lights);
        return lights;
    }

    /// <summary>Puts the platform's pieces at a rail distance (scene.json gives them at rest in the VAB, distance 0).</summary>
    private void PlacePlatform(MovingPose moving, PlatformPose pose)
    {
        _platformPose = pose;
        foreach (int i in _platformPieces)
        {
            var piece = _scene.Pieces[i];
            moving.Platform(pose, piece.Position, piece.Yaw, piece.Pivot, out double x, out double y, out double z, out double yaw);
            Axes((float)yaw, 1, out _pieceEast[i], out _pieceNorth[i]);
            _piecePos[i] = new double3(x, y, z);
            _culler.MovePiece(i, moving.PlatformPoint(pose, piece.SphereCentre));
        }
        if (Lights is { } lights) lights.PlacePlatform(moving, pose);
    }

    /// <summary>The dish's turret and bowl at its current angles, turned about their pivots (scene.json gives them at rest).</summary>
    private void PlaceDish()
    {
        var dish = _system.Dish;
        _dishAzimuth = dish.Motion.Azimuth;
        _dishZenith = dish.Motion.Zenith;
        foreach (int i in _dishPieces)
        {
            var piece = _scene.Pieces[i];
            dish.Rotation(piece.Moves == "dish-bowl", out double3 e, out double3 n, out double3 u);
            double3 Turn(double3 v) => e * v.X + n * v.Y + u * v.Z;
            var pivot = new double3(piece.Pivot.X, piece.Pivot.Y, piece.Pivot.Z);
            Axes(piece.Yaw, 1, out double3 restEast, out double3 restNorth);
            _pieceEast[i] = Turn(restEast);
            _pieceNorth[i] = Turn(restNorth);
            _pieceUp[i] = Turn(new double3(0, 0, 1));
            _piecePos[i] = pivot + Turn(new double3(piece.Position.X, piece.Position.Y, piece.Position.Z) - pivot);
            var c = pivot + Turn(new double3(piece.SphereCentre.X, piece.SphereCentre.Y, piece.SphereCentre.Z) - pivot);
            _culler.MovePiece(i, new Vector3((float)c.X, (float)c.Y, (float)c.Z));
        }
        if (_dishBowlPivot is { } bowlPivot)
            Lights.PlaceDish(dish, new double3(bowlPivot.X, bowlPivot.Y, bowlPivot.Z));
    }

    // Static objects are resolved by the game after the mods load; looked up once, at the first frame.
    private void Resolve()
    {
        _resolved = true;
        int missing = 0;
        for (int i = 0; i < _pieceObjects.Length; i++)
        {
            _pieceObjects[i] = StaticObject.Find(_scene.Pieces[i].Object);
            if (_pieceObjects[i] == null) { missing++; FirstMissing ??= _scene.Pieces[i].Object; }
        }
        for (int g = 0; g < _propObjects.Length; g++)
        {
            _propObjects[g] = StaticObject.Find(_scene.Props[g].Object);
            if (_propObjects[g] == null) { missing++; FirstMissing ??= _scene.Props[g].Object; }
        }
        MissingObjects = missing;
        SiteShadows.ResolveModels(_scene, _pieceObjects, _propObjects, out _pieceCasters, out _propCasters);
        if (missing > 0) Console.WriteLine($"ooo-launch-complex: launch-complex: {missing} static objects of scene.json are not loaded, first {FirstMissing}");
    }

    /// <summary>The asset's east (+Y) and north (+Z) axes in the site frame for a yaw counter-clockwise from east.</summary>
    private static void Axes(float yaw, float scale, out double3 east, out double3 north)
    {
        double c = Math.Cos(yaw) * scale, s = Math.Sin(yaw) * scale;
        east = new double3(c, s, 0);
        north = new double3(-s, c, 0);
    }

    private static double4x4 Matrix(double3 origin, double3 east, double3 north, double3 up, double3 assetEast, double3 assetNorth, double3 assetUp,
        double scale, double3 pos)
    {
        // Asset axes: +X up, +Y east, +Z north, each given in the site frame (scaled for props).
        double3 x = (east * assetUp.X + north * assetUp.Y + up * assetUp.Z) * scale;
        double3 y = east * assetEast.X + north * assetEast.Y + up * assetEast.Z;
        double3 z = east * assetNorth.X + north * assetNorth.Y + up * assetNorth.Z;
        double3 p = origin + east * pos.X + north * pos.Y + up * pos.Z;
        return new double4x4(x.X, x.Y, x.Z, 0, y.X, y.Y, y.Z, 0, z.X, z.Y, z.Z, 0, p.X, p.Y, p.Z, 1);
    }
}
