using Brutal.ImGuiApi;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using KSA.Rendering;

namespace Stargato;

/// <summary>Each entrance borrows a secondary viewport looking out of the other gate.</summary>
internal static partial class GateViews
{
    private sealed class Lens(int index) : IViewportOwner
    {
        internal readonly int Index = index;
        internal Gate? Gate, Exit;
        internal Celestial Body = null!, ExitBody = null!;
        internal bool Solid;
        internal Lamp Color;
        internal float Scale, Reveal;
        internal bool Closing;
        internal IGameViewport? View;
        internal bool Posed, Reusing;
        private float _originalFov;
        private FeedMotion _motion;
        private RenderImage? _lastImage;
        private ulong _lastRender;
        private int _crossings;

        private void Invalidate()
        {
            Posed = Reusing = false;
            _lastImage = null;
            _motion = default;
        }

        // The main opaque pass runs after KSA rendered all visible secondaries.
        // Never reuse a skipped frame or an image from a previous lease/resize.
        internal bool CanSample(IGameViewport view, RenderImage image)
        {
            if (Reusing) return ReferenceEquals(image, _lastImage) && _lastRender + 1 == Program.FrameNumber;
            if (!view.Visible) return false;
            _lastImage = image;
            _lastRender = Program.FrameNumber;
            return true;
        }

        internal bool Owns(IViewport viewport) => ReferenceEquals(viewport, View)
            && ViewportRegistry.TryGetOwned(this, out var leased) && ReferenceEquals(leased, viewport);

        internal void Update(in Endpoint target)
        {
            if (Gate != target.Gate || Exit != target.Exit || Body != target.Body || ExitBody != target.ExitBody)
                Invalidate();
            (Gate, Exit, Body, Solid) = (target.Gate, target.Exit, target.Body, target.Solid);
            ExitBody = target.ExitBody;
            Color = target.Color;
            Scale = target.Scale;
            Reveal = target.Reveal;
            Closing = target.Closing;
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
            Invalidate();
            if (!ViewportRegistry.TryClaimSecondaryViewport(this, out var view))
                return;
            View = view;
            view.SetName($"Stargato {Index + 1}");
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
            Invalidate();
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
            var delta = (source.Center - eye).Transform(rotation);
            // Hidden cameras still get OnFrame. Keep their leases and the
            // wider two-sided mist. The fallback crossing copy needs its pose.
            if (main.IsSphereOutsideFrustum(delta, CullRadius(Scale)) ||
                (ClipShaders.Ready && (source.Depth(eye) < -1e-6 || OutsideImage(main, source, delta, rotation))))
            {
                Invalidate();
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
            Reusing = false;
            if (Options.AlternateViews && NativeReady && ClipShaders.Ready && Reveal == 1 && !Closing &&
                _crossings == Mod.Crossings && ReferenceEquals(_lastImage, view.OffscreenTarget.ColorImage) &&
                _lastImage != null)
            {
                bool still = _motion.Update(eye, look, up, main.GetFieldOfView(), main.AspectRatio);
                if (still && _lastRender + 1 == Program.FrameNumber && ((Program.FrameNumber + (ulong)Index) & 1) == 0)
                {
                    Reusing = true;
                    view.SetVisible(false);
                    return;
                }
            }
            else _motion = default;
            _crossings = Mod.Crossings;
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

    private readonly record struct Endpoint(Celestial Body, Gate Gate, Celestial ExitBody, Gate? Exit, bool Solid, Lamp Color, float Scale, float Reveal, bool Closing, double Score, bool Preferred = false);
    private static readonly List<Endpoint> Targets = [];
    private static readonly List<Lens> Lenses = [];
    private static string _fault = "";
    internal static int LiveCount { get; private set; }
    internal static string Problem => _fault.Length > 0 ? _fault
        : LiveCount < _paired ? "Live views prioritize nearby gates." : "";
    private static int _paired;

    private static bool OutsideImage(Camera main, in Gate gate, double3 delta, doubleQuat rotation) =>
        Aperture.Outside(main.FrustumPlanesEgo, delta,
            gate.Right.Transform(rotation) * (RadiusX * gate.Scale),
            gate.Up.Transform(rotation) * (RadiusY * gate.Scale));

    internal static (int Visible, int Reused) FeedCounts()
    {
        int visible = 0, reused = 0;
        foreach (var lens in Lenses)
        {
            if (!lens.Posed) continue;
            visible++;
            if (lens.Reusing) reused++;
        }
        return (visible, reused);
    }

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
                int start = Targets.Count;
                var solid = pair.Solid?.Resolve();
                var dashed = pair.Dashed?.Resolve();
                if (pair.Solid is { } a) Add(solid, dashed, true, a.Scale, a.Reveal, pair.Channel);
                if (pair.Dashed is { } b) Add(dashed, solid, false, b.Scale, b.Reveal, pair.Channel);
                // Give each visible link one feed before spending spare views on
                // the opposite face of a link that already has a camera.
                if (Targets.Count == start + 2)
                {
                    int best = Targets[start].Score <= Targets[start + 1].Score ? start : start + 1;
                    if (Targets[best].Score < double.MaxValue)
                        Targets[best] = Targets[best] with { Preferred = true };
                }
            }
            foreach (var shot in Mod.Closing)
                Add(shot.Mount.Resolve(), shot.Exit?.Resolve(), shot.Solid, shot.Scale, shot.Mount.Reveal, shot.Channel, closing: true);
        }
        // Only the feeds are scarce. Give nearby, visible entrances first choice.
        // Reuse the same leases as the priority changes. Every rim still draws.
        Targets.Sort(static (a, b) =>
        {
            if (a.Exit.HasValue != b.Exit.HasValue) return a.Exit.HasValue ? -1 : 1;
            if (a.Closing != b.Closing) return a.Closing ? 1 : -1;
            if (a.Preferred != b.Preferred) return a.Preferred ? -1 : 1;
            return a.Score.CompareTo(b.Score);
        });
        while (Lenses.Count > Targets.Count)
        {
            Lenses[^1].Release();
            Lenses.RemoveAt(Lenses.Count - 1);
        }
        LiveCount = 0;
        var targets = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(Targets);
        for (int i = 0; i < targets.Length; ++i)
        {
            if (i == Lenses.Count) Lenses.Add(new Lens(i));
            Lenses[i].Update(in targets[i]);
            if (!targets[i].Closing && Lenses[i].View != null) LiveCount++;
        }
        if (Targets.Count != 0) PreparePass();

        static void Add(Surface? source, Surface? exit, bool solid, float scale, float reveal, int channel, bool closing = false)
        {
            if (source is not { } surface) return;
            var body = surface.Body;
            var gate = surface.Gate;
            var camera = Program.MainViewport.GetCamera();
            var rotation = body.GetCcf2Cce();
            var delta = gate.Center.Transform(rotation) - body.GetPositionCce(camera);
            double score = double.PositiveInfinity;
            if (exit.HasValue)
            {
                bool hidden = double3.Dot(delta, gate.Normal.Transform(rotation)) >= 0 ||
                    (ClipShaders.Ready ? OutsideImage(camera, gate, delta, rotation)
                        : camera.IsSphereOutsideFrustum(delta, CullRadius(scale)));
                score = hidden ? double.MaxValue : delta.LengthSquared();
                if (!closing && score < double.MaxValue) _paired++;
            }
            Targets.Add(new(body, gate, exit?.Body ?? body, exit?.Gate, solid, Lamp.For(channel), scale, reveal, closing, score));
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
        using var zone = Performance.Measure(Performance.Cpu.Camera);
        try { lens.Pose(); }
        catch (Exception ex)
        {
            lens.Posed = lens.Reusing = false;
            inViewport.SetVisible(false);
            Report("camera", ex);
        }
        return false;
    }

    private static void Report(string stage, Exception ex)
    {
        string fault = $"Gate {stage}: {ex.Message}";
        if (_fault != fault)
            Console.WriteLine($"stargato: {stage}: {ex}");
        _fault = fault;
    }

    // A lighter screen-space approximation only if the native pipelines failed.
    internal static void Draw()
    {
        if (Lenses.Count == 0 || NativeReady) return;
        foreach (var lens in Lenses) DrawOverlay(lens);
    }

    private static void DrawOverlay(Lens lens)
    {
        if (lens.Gate is not { } gate)
            return;
        var camera = Program.MainViewport.GetCamera();
        var rotation = lens.Body.GetCcf2Cce();
        var center = gate.Center.Transform(rotation) - lens.Body.GetPositionCce(camera);
        if (camera.IsSphereOutsideFrustum(center, CullRadius(lens.Scale))) return;
        var right = gate.Right.Transform(rotation) * (RadiusX * lens.Scale);
        var up = gate.Up.Transform(rotation) * (RadiusY * lens.Scale);
        var screen = ImGui.GetMainViewport();
        var draw = ImGui.GetBackgroundDrawList(screen);
        var reveal = lens.Reveal;
        bool Project(double x, double y, out float2 point, out float2 uv)
        {
            var clip = camera.EgoToClipDouble(center + right * x + up * y);
            point = uv = default;
            if (clip.W < .01) return false;
            uv = new float2((float)(clip.X / clip.W * .5 + .5), (float)(clip.Y / clip.W * .5 + .5));
            point = screen.Pos + uv * screen.Size;
            return true;
        }

        // Project the intersections with the stationary sides. UVs always follow screen rays.
        Span<float2> p = stackalloc float2[4], uv = stackalloc float2[4];
        for (int i = 0; i < 4; i++)
        {
            double y = i < 2 ? reveal : -reveal;
            double x = (i is 0 or 3 ? -1 : 1) * (1.1 - .1 * y);
            if (!Project(x, y, out p[i], out uv[i])) return;
        }
        if (reveal > 0 && lens.Posed && lens.View is { } view && lens.Owns(view) && double3.Dot(center, gate.Normal.Transform(rotation)) < 0)
            draw.AddImageQuad(view.ImGuiTexture, p[0], p[1], p[2], p[3], uv[0], uv[1], uv[2], uv[3]);

        float width = Math.Clamp((p[1] - p[0]).Length() * .048f, 1.6f, 38.4f);
        void Glow(float2 a, float2 b, bool bar)
        {
            void Stroke(float thickness, byte alpha)
            {
                var color = lens.Color.Tint(alpha);
                draw.AddLine(a, b, color, thickness);
                if (bar || lens.Solid) return;
                draw.AddCircleFilled(a, thickness * .5f, color);
                draw.AddCircleFilled(b, thickness * .5f, color);
            }
            Stroke(width * 2.3f, 24);
            Stroke(width, 95);
            Stroke(width * .42f, bar ? (byte)255 : (byte)190);
        }
        if (reveal < 1)
        {
            void Bar(double y)
            {
                if (Project(-1.44, y, out var a, out _) && Project(1.44, y, out var b, out _)) Glow(a, b, true);
            }
            Bar(reveal);
            if (reveal == 0) return;
            Bar(-reveal);
        }
        // Same fixed dash spacing as Mist.vert, clipped to the reveal
        // before projection so a dragged or foreshortened gate keeps its pattern.
        void Edge(bool vertical, int sign)
        {
            int periods = vertical ? 4 : 3;
            double clip = vertical ? reveal : 1;
            bool Point(double u, out float2 pt) => vertical
                ? Project(sign * (1.1 - .1 * u), u, out pt, out _)
                : Project(u * (1.1 - .1 * sign), sign, out pt, out _);
            for (int i = 0; i <= periods; i++)
            {
                double a = lens.Solid ? -clip : Math.Max(-clip, 2 * (i - .245) / periods - 1);
                double b = lens.Solid ? clip : Math.Min(clip, 2 * (i + .245) / periods - 1);
                if (a < b && Point(a, out var start) && Point(b, out var end)) Glow(start, end, false);
                if (lens.Solid) break;
            }
        }
        for (int sign = -1; sign <= 1; sign += 2)
        {
            if (reveal >= 1) Edge(false, sign);
            Edge(true, sign);
        }

        float t = (float)ImGui.GetTime() * (lens.Solid ? 1 : -1);
        for (int i = 0; i < 64; i++)
        {
            double f = (i % 16) / 8.0 - 1;
            double x = (i / 16) switch { 0 => f, 1 => 1, 2 => -f, _ => -1 };
            double y = (i / 16) switch { 0 => 1, 1 => -f, 2 => -1, _ => f };
            float age = (float.Abs(t) * .79f + i * .618f) % 1;
            x = x * (1.1 - .1 * y) + Math.Cos(i + t) * age * .128;
            y += (Math.Sin(i + t) + .5) * age * .096;
            if (reveal < 1 && Math.Abs(y) > reveal) continue;
            if (Project(x, y, out var point, out _))
                draw.AddCircleFilled(point, Math.Max(1, width * .08f), lens.Color.Tint((byte)(220 * (1 - age))), 6);
        }
    }
}
