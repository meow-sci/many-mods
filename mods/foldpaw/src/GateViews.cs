using Brutal.ImGuiApi;
using Brutal.Numerics;
using HarmonyLib;
using KSA;

namespace Foldpaw;

/// <summary>Each entrance borrows a secondary viewport looking out of the other gate.</summary>
internal static partial class GateViews
{
    private sealed class Lens(int index) : IViewportOwner
    {
        internal readonly int Index = index;
        internal Gate? Gate;
        internal IGameViewport? View;
        internal bool Posed;
        private float _originalFov;

        internal bool Owns(IViewport viewport) => ReferenceEquals(viewport, View)
            && ViewportRegistry.TryGetOwned(this, out var leased) && ReferenceEquals(leased, viewport);

        internal void Update(Gate? gate, bool paired)
        {
            if (Gate != gate)
                Posed = false;
            Gate = gate;
            if (!paired)
            {
                Release();
                return;
            }
            if (View != null && Owns(View))
                return;
            View = null;
            Posed = false;
            if (!ViewportRegistry.TryClaimSecondaryViewport(this, out var view))
                return;
            View = view;
            view.SetName(Index == 0 ? "Foldpaw pink" : "Foldpaw yellow");
            view.SetCameraMode(CameraMode.Fixed);
            view.SetResizeAllowed(true);
            var size = Program.MainViewport.Size;
            double scale = Math.Min(1, 960.0 / Math.Max(1, Math.Max(size.X, size.Y)));
            view.RequestResize(new int2(Math.Max(1, (int)(size.X * scale)), Math.Max(1, (int)(size.Y * scale))));
            _originalFov = view.BaseCamera.GetFieldOfView();
            view.BaseCamera.SetOrthographic(false);
        }

        internal void Release()
        {
            Posed = false;
            if (View == null)
                return;
            if (Owns(View))
            {
                var camera = View.BaseCamera;
                camera.AspectRatio = (float)View.Width / Math.Max(1, View.Height);
                camera.SetFieldOfView(_originalFov * (180f / MathF.PI));
                camera.Unfollow(changeControl: false);
            }
            View = null;
            ViewportRegistry.ReleaseSecondaryViewport(this);
        }

        internal void Pose()
        {
            if (View is not { } view || Gate is not { } source || Other(this).Gate is not { } exit || _body is not { } body)
                return;
            var main = Program.MainViewport.GetCamera();
            var rotation = body.GetCcf2Cce();
            var inverse = rotation.Inverse();
            var eye = body.GetPositionCce(main).Transform(inverse);
            var delta = (source.Center - eye).Transform(rotation);
            // Offscreen cameras still get OnFrame. Suspend their render until the aperture returns.
            Posed = false;
            if (main.IsSphereOutsideFrustum(delta, 1.15) || delta.LengthSquared() > 4_000_000)
            {
                view.SetVisible(false);
                return;
            }
            var camera = view.BaseCamera;
            if (!ReferenceEquals(camera.Following, body))
                camera.SetFollow(body, tidalLocking: false, changeControl: false, alert: false);
            camera.PositionCce = source.MapPoint(eye, exit).Transform(rotation);
            var look = source.MapDirection(main.GetForwardEcl().Transform(inverse), exit).Transform(rotation);
            var up = source.MapDirection(main.GetUpEcl().Transform(inverse), exit).Transform(rotation);
            camera.WorldRotation = Camera.LookAtRotation(look, up);
            // The view can have fewer pixels, but every normalized screen ray must correspond.
            camera.AspectRatio = main.AspectRatio;
            camera.SetFieldOfView(main.GetFieldOfView() * (180f / MathF.PI));
            camera.NearbyCelestial = body;
            camera.ClampCamera();
            double distance = camera.PositionCce.Length();
            camera.DistanceToNearbyCelestialKm = distance * .001;
            camera.DistanceToNearbyCelestialSurfaceMeanKm = (distance - body.MeanRadius) * .001;
            camera.NearbyCelestialTerrainHeight = body.GetTerrainHeight(camera) * .001;
            camera.CurrentAltitudeKm = camera.DistanceToNearbyCelestialSurfaceMeanKm - camera.NearbyCelestialTerrainHeight;
            view.SetVisible(true);
            Posed = true;
        }
    }

    private static readonly Lens Pink = new(0), Yellow = new(1);
    private static Lens Other(Lens lens) => lens == Pink ? Yellow : Pink;
    private static Celestial? _body;
    private static string _fault = "";
    internal static int LiveCount => (Pink.View != null ? 1 : 0) + (Yellow.View != null ? 1 : 0);
    internal static string Problem => _fault.Length > 0 ? _fault
        : Pink.Gate.HasValue && Yellow.Gate.HasValue && (Pink.View == null || Yellow.View == null)
            ? "Close an extra camera window to free a gate view." : "";

    internal static void Apply(Harmony harmony)
    {
        harmony.Patch(AccessTools.Method(typeof(FixedController), nameof(FixedController.OnFrame),
            [typeof(IViewport), typeof(double)]), prefix: new HarmonyMethod(typeof(GateViews), nameof(BeforePose)));
        harmony.Patch(AccessTools.Method(typeof(GameViewport), nameof(GameViewport.DrawImGui)),
            prefix: new HarmonyMethod(typeof(GateViews), nameof(BeforeWindow)));
        harmony.Patch(AccessTools.DeclaredMethod(typeof(Program), nameof(Program.Dispose)),
            prefix: new HarmonyMethod(typeof(GateViews), nameof(Clear)));
        InstallPass(harmony);
    }

    internal static void Update(Celestial? body, Gate? pink, Gate? yellow)
    {
        if (Program.Editor != null || body == null || Program.MainViewport.Mode == CameraMode.Map)
            pink = yellow = null;
        _body = body;
        bool paired = pink.HasValue && yellow.HasValue;
        Pink.Update(pink, paired);
        Yellow.Update(yellow, paired);
        if (paired)
            PreparePass();
    }

    internal static void Clear()
    {
        _body = null;
        Pink.Update(null, false);
        Yellow.Update(null, false);
        ReleasePass();
    }

    private static bool BeforeWindow(GameViewport __instance) => !Pink.Owns(__instance) && !Yellow.Owns(__instance);

    private static bool BeforePose(IViewport inViewport)
    {
        var lens = Pink.Owns(inViewport) ? Pink : Yellow.Owns(inViewport) ? Yellow : null;
        if (lens == null)
            return true;
        try { lens.Pose(); }
        catch (Exception ex)
        {
            lens.Posed = false;
            inViewport.SetVisible(false);
            Report("camera", ex);
        }
        return false;
    }

    private static void Report(string stage, Exception ex)
    {
        string fault = $"Gate {stage}: {ex.Message}";
        if (_fault != fault)
            Console.WriteLine($"foldpaw: {stage}: {ex}");
        _fault = fault;
    }

    // A single unpaired marker and fallback when a renderer or spare viewport is unavailable.
    internal static void Draw()
    {
        DrawOverlay(Pink);
        DrawOverlay(Yellow);
    }

    private static void DrawOverlay(Lens lens)
    {
        if (_body == null || lens.Gate is not { } gate || (lens.Posed && NativeReady))
            return;
        var camera = Program.MainViewport.GetCamera();
        var rotation = _body.GetCcf2Cce();
        var center = gate.Center.Transform(rotation) - _body.GetPositionCce(camera);
        if (camera.IsSphereOutsideFrustum(center, 1.15))
            return;
        var right = gate.Right.Transform(rotation) * Gate.HalfWidth;
        var up = gate.Up.Transform(rotation) * Gate.HalfHeight;
        Span<double3> corners = [center - right + up, center + right + up, center + right - up, center - right - up];
        Span<float2> p = stackalloc float2[4], uv = stackalloc float2[4];
        var screen = ImGui.GetMainViewport();
        for (int i = 0; i < 4; i++)
        {
            var clip = camera.EgoToClipDouble(corners[i]);
            if (clip.W < .01)
                return;
            uv[i] = new float2((float)(clip.X / clip.W * .5 + .5), (float)(clip.Y / clip.W * .5 + .5));
            p[i] = screen.Pos + uv[i] * screen.Size;
        }
        var draw = ImGui.GetBackgroundDrawList(screen);
        if (lens.Posed && lens.View is { } view && lens.Owns(view) && double3.Dot(center, gate.Normal.Transform(rotation)) < 0)
            draw.AddImageQuad(view.ImGuiTexture, p[0], p[1], p[2], p[3], uv[0], uv[1], uv[2], uv[3]);
        else if (!lens.Posed)
            draw.AddQuadFilled(p[0], p[1], p[2], p[3], new ImColor8(21, 12, 34, 115));
        ImColor8 Tint(byte alpha) => lens == Pink ? new(255, 23, 141, alpha) : new(255, 219, 2, alpha);
        draw.AddQuad(p[0], p[1], p[2], p[3], Tint(50), 11f);
        draw.AddQuad(p[0], p[1], p[2], p[3], Tint(255), 4f);
        draw.AddQuad(p[0], p[1], p[2], p[3], ImColor8.White, 1f);
    }
}
