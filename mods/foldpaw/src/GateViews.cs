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
        internal Gate? Gate, Exit;
        internal Celestial Body = null!, ExitBody = null!;
        internal bool Pink;
        internal Lamp Color;
        internal float Scale;
        internal IGameViewport? View;
        internal bool Posed;
        private float _originalFov;

        internal bool Owns(IViewport viewport) => ReferenceEquals(viewport, View)
            && ViewportRegistry.TryGetOwned(this, out var leased) && ReferenceEquals(leased, viewport);

        internal void Update(Endpoint target)
        {
            if (Gate != target.Gate || Exit != target.Exit || Body != target.Body || ExitBody != target.ExitBody) Posed = false;
            (Gate, Exit, Body, Pink) = (target.Gate, target.Exit, target.Body, target.Pink);
            ExitBody = target.ExitBody;
            Color = target.Color;
            Scale = target.Scale;
            // The descriptor ring is indexed by lens within a retired resource frame.
            // Channels may supply more endpoints than KSA has viewport slots.
            if (Exit == null || Index >= ViewportRegistry.MAX_VIEWPORTS)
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
            view.SetName($"Foldpaw {Index + 1}");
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
            if (View is not { } view || Gate is not { } source || Exit is not { } exit)
                return;
            var body = Body;
            var main = Program.MainViewport.GetCamera();
            var rotation = body.GetCcf2Cce();
            var inverse = rotation.Inverse();
            var eye = body.GetPositionCce(main).Transform(inverse);
            var delta = (source.Visual(Scale).Center - eye).Transform(rotation);
            // Offscreen cameras still get OnFrame. Suspend their render until the aperture returns.
            Posed = false;
            if (main.IsSphereOutsideFrustum(delta, CullRadius(Scale)))
            {
                view.SetVisible(false);
                return;
            }
            var camera = view.BaseCamera;
            var remote = ExitBody;
            var remoteRotation = remote.GetCcf2Cce();
            if (!ReferenceEquals(camera.Following, remote))
                camera.SetFollow(remote, tidalLocking: false, changeControl: false, alert: false);
            var mapped = source.MapPoint(eye, exit);
            // A virtual eye behind a wall would see its back or the inside of the
            // vehicle. Move it to the open side of the face.
            if (exit.StandOff > 0 && exit.Depth(mapped) < 0)
                mapped = exit.Center + exit.Normal * .02;
            camera.PositionCce = mapped.Transform(remoteRotation);
            var look = source.MapDirection(main.GetForwardEcl().Transform(inverse), exit).Transform(remoteRotation);
            var up = source.MapDirection(main.GetUpEcl().Transform(inverse), exit).Transform(remoteRotation);
            camera.WorldRotation = Camera.LookAtRotation(look, up);
            // The view can have fewer pixels, but every normalized screen ray must correspond.
            camera.AspectRatio = main.AspectRatio;
            camera.SetFieldOfView(main.GetFieldOfView() * (180f / MathF.PI));
            camera.NearbyCelestial = remote;
            camera.ClampCamera();
            double distance = camera.PositionCce.Length();
            camera.DistanceToNearbyCelestialKm = distance * .001;
            camera.DistanceToNearbyCelestialSurfaceMeanKm = (distance - remote.MeanRadius) * .001;
            camera.NearbyCelestialTerrainHeight = remote.GetTerrainHeight(camera) * .001;
            camera.CurrentAltitudeKm = camera.DistanceToNearbyCelestialSurfaceMeanKm - camera.NearbyCelestialTerrainHeight;
            view.SetVisible(true);
            Posed = true;
        }
    }

    private readonly record struct Endpoint(Celestial Body, Gate Gate, Celestial ExitBody, Gate? Exit, bool Pink, Lamp Color, float Scale, double Score);
    private static readonly List<Endpoint> Targets = [];
    private static readonly List<Lens> Lenses = [];
    private static string _fault = "";
    internal static int LiveCount { get; private set; }
    internal static string Problem => _fault.Length > 0 ? _fault
        : LiveCount < _paired ? "Live views prioritize nearby gates." : "";
    private static int _paired;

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

    internal static void Update()
    {
        Targets.Clear();
        _paired = 0;
        if (Program.Editor == null && Program.MainViewport.Mode != CameraMode.Map)
        {
            foreach (var pair in Mod.Pairs.Values)
            {
                float scale = Mod.SizeFor(pair.Channel);
                var pink = pair.Pink?.Resolve();
                var yellow = pair.Yellow?.Resolve();
                Add(pink, yellow, true, scale, pair.Channel);
                Add(yellow, pink, false, scale, pair.Channel);
            }
        }
        // Only the feeds are scarce. Give nearby, visible entrances first choice.
        // Reuse the same leases as the priority changes. Every rim still draws.
        Targets.Sort(static (a, b) => a.Score.CompareTo(b.Score));
        while (Lenses.Count > Targets.Count)
        {
            Lenses[^1].Release();
            Lenses.RemoveAt(Lenses.Count - 1);
        }
        LiveCount = 0;
        for (int i = 0; i < Targets.Count; ++i)
        {
            if (i == Lenses.Count) Lenses.Add(new Lens(i));
            Lenses[i].Update(Targets[i]);
            if (Lenses[i].View != null) LiveCount++;
        }
        if (Targets.Count != 0) PreparePass();

        static void Add(Surface? source, Surface? exit, bool pink, float scale, int channel)
        {
            if (source is not { } surface) return;
            var body = surface.Body;
            var gate = surface.Gate;
            var camera = Program.MainViewport.GetCamera();
            var rotation = body.GetCcf2Cce();
            var delta = gate.Visual(scale).Center.Transform(rotation) - body.GetPositionCce(camera);
            double score = double.PositiveInfinity;
            if (exit.HasValue)
            {
                _paired++;
                score = camera.IsSphereOutsideFrustum(delta, CullRadius(scale)) || double3.Dot(delta, gate.Normal.Transform(rotation)) >= 0
                    ? double.MaxValue : delta.LengthSquared();
            }
            Targets.Add(new(body, gate, exit?.Body ?? body, exit?.Gate, pink, Lamp.For(channel, pink), scale, score));
        }
    }

    internal static void ReleaseViews()
    {
        foreach (var lens in Lenses) lens.Release();
        Lenses.Clear();
        Targets.Clear();
        LiveCount = _paired = 0;
    }

    internal static void Clear()
    {
        ReleaseViews();
        ReleasePass();
    }

    private static Lens? Find(IViewport viewport)
    {
        foreach (var lens in Lenses)
            if (lens.Owns(viewport)) return lens;
        return null;
    }

    private static bool BeforeWindow(GameViewport __instance) => Find(__instance) == null;

    private static bool BeforePose(IViewport inViewport)
    {
        var lens = Find(inViewport);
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

    // A lighter screen-space approximation only if the native pipelines failed.
    internal static void Draw()
    {
        foreach (var lens in Lenses) DrawOverlay(lens);
    }

    private static void DrawOverlay(Lens lens)
    {
        if (lens.Gate is not { } gate || NativeReady)
            return;
        var camera = Program.MainViewport.GetCamera();
        var rotation = lens.Body.GetCcf2Cce();
        var center = gate.Visual(lens.Scale).Center.Transform(rotation) - lens.Body.GetPositionCce(camera);
        if (camera.IsSphereOutsideFrustum(center, CullRadius(lens.Scale))) return;
        var right = gate.Right.Transform(rotation) * (RadiusX * lens.Scale);
        var up = gate.Up.Transform(rotation) * (RadiusY * lens.Scale);
        const int count = 64;
        Span<float2> p = stackalloc float2[count + 1], uv = stackalloc float2[count + 1];
        var screen = ImGui.GetMainViewport();
        for (int i = 0; i <= count; i++)
        {
            var (sin, cos) = Math.SinCos(Math.Tau * i / count);
            var clip = camera.EgoToClipDouble(i == count ? center : center + right * cos + up * sin);
            if (clip.W < .01) return;
            uv[i] = new float2((float)(clip.X / clip.W * .5 + .5), (float)(clip.Y / clip.W * .5 + .5));
            p[i] = screen.Pos + uv[i] * screen.Size;
        }

        var draw = ImGui.GetBackgroundDrawList(screen);
        if (lens.Posed && lens.View is { } view && lens.Owns(view) && double3.Dot(center, gate.Normal.Transform(rotation)) < 0)
        {
            // Each textured quad spans two adjacent triangles of the fan.
            for (int i = 0; i < count; i += 2)
            {
                int j = (i + 2) % count;
                draw.AddImageQuad(view.ImGuiTexture, p[count], p[i], p[i+1], p[j], uv[count], uv[i], uv[i+1], uv[j]);
            }
        }
        ImColor8 Tint(byte alpha) => lens.Color.Tint(alpha);
        float t = (float)ImGui.GetTime() * (lens.Pink ? 1 : -1);
        float width = Math.Clamp((p[16] - p[48]).Length() * .055f, 2f, 48f);
        for (int i = 0; i < count; i++)
        {
            float phase = i * MathF.Tau / count;
            float size = width * (1f + .21f * MathF.Sin(phase * 7 - t * 4));
            var next = p[(i + 1) % count];
            draw.AddLine(p[i], next, Tint(22), size * 2.3f);
            draw.AddLine(p[i], next, Tint(80), size);
            draw.AddLine(p[i], next, Tint(178), size * .42f);
            float age = (float.Abs(t) * .79f + i * .618f) % 1;
            var drift = new float2(MathF.Cos(phase + t), MathF.Sin(phase + t) - .5f);
            draw.AddCircleFilled(p[i] + drift * (size * age * 1.6f), Math.Max(1, size * .08f), Tint((byte)(220 * (1 - age))), 6);
        }
    }
}
