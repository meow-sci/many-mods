using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.OutOfOptions.LaunchComplex.Complex.Drawing;
using MeowSci.OutOfOptions.LaunchComplex.Contracts;
using MeowSci.OutOfOptions.Contracts;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex;

/// <summary>Site cameras on Earth with an adjustable look direction. Changing the shot keeps its window and viewport.</summary>
internal static partial class SiteViews
{
    // Site metres, east/north/up. Use the deck, plaza and dish sight lines from the complex shot lists.
    private sealed record Shot(string Label, double3 Eye, double3 Target, float Fov)
    {
        internal readonly string Title = Label.ToUpperInvariant();
    }

    private static readonly Shot[] Shots =
    [
        new("Mission Control", new(-367.783, -96.839, 16.5), new(0, 0, 30), 40),
        new("Plaza", new(-280, -75, 1.6), new(-50, -45, 10), 60),
        new("LC-1", new(110, -60, 30), new(0, 0, 30), 52),
        new("Tower base", new(-12, -30, 9.7), new(0, 4, 31), 76),
        new("Parkes dish", new(-40, -250, 12), new(-85, -192, 18), 60),
        new("Jazzy Proving Grounds", new(-225, -230, 73), new(-320, -340, 1), 60),
        new("Simon’s Shed gallery", new(-348, -37, 10.5), new(-340, -20, 4), 80),
        new("Site overview", new(250, -650, 320), new(-170, -60, 20), 50),
    ];

    private static readonly Window[] Windows = Enumerable.Range(0, Shots.Length).Select(i => new Window(i)).ToArray();
    private static bool _installed;
    private static string? _fault;
    internal static CameraLayout Layout { get; set; } = null!;

    internal static int Count => Shots.Length;
    internal static string Label(int index) => Shots[index].Label;
    internal static bool IsOpen(int index) => Find(index) != null;
    internal static bool AnyOpen
    {
        get
        {
            foreach (var window in Windows)
                if (window.OwnsViewport) return true;
            return false;
        }
    }

    internal static bool CanOpen => TrySite(out _) && ViewportRegistry.AvailableSecondaryCount > 0;
    internal static string? Error => !_installed ? "Site cameras unavailable."
        : !TrySite(out _) ? "Cameras require the launch complex in flight."
        : ViewportRegistry.AvailableSecondaryCount == 0 ? "Camera limit reached. Close a view." : _fault;

    internal static void Install(Harmony harmony)
    {
        _installed = false;
        var frame = AccessTools.Method(typeof(GameViewport), nameof(GameViewport.OnFrame), [typeof(double)])
            ?? throw new MissingMethodException(nameof(GameViewport.OnFrame));
        var draw = AccessTools.Method(typeof(GameViewport), nameof(GameViewport.DrawImGui), [])
            ?? throw new MissingMethodException(nameof(GameViewport.DrawImGui));
        harmony.Patch(frame, prefix: new HarmonyMethod(typeof(SiteViews), nameof(BeforeFrame)));
        harmony.Patch(draw, prefix: new HarmonyMethod(typeof(SiteViews), nameof(BeforeDraw)));
        _installed = true;
    }

    private static bool TrySite(out SiteFrame site)
    {
        site = null!;
        return _installed && Program.DrawUI && Program.IsLoaded && !Program.IsEditorOpen && ComplexOptions.Draw
            && SiteRenderer.Current != null && LaunchComplexSystem.Current is { } system && system.TryGetSite(out site);
    }

    internal static void Clear()
    {
        foreach (var window in Windows) window.Close();
        Layout.Avoid(CameraGroup.Site, null);
        ViewportRegistry.ReleaseSecondaryViewport(OtherOwner);
        _fault = null;
    }

    private static Window? Find(int index)
    {
        foreach (var window in Windows)
            if (window.Index == index && window.OwnsViewport) return window;
        return null;
    }

    internal static void Toggle(int index)
    {
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual((uint)index, (uint)Count);
        _fault = null;
        if (Find(index) is { } active) { active.Close(); return; }
        if (!TrySite(out var site) || ViewportRegistry.AvailableSecondaryCount == 0) return;
        foreach (var window in Windows)
        {
            if (window.OwnsViewport) continue;
            try { window.Open(site, index); }
            catch (Exception ex) { Failed(window, ex); }
            return;
        }
    }

    internal static void Draw()
    {
        UpdateHudObstacle();
        foreach (var window in Windows)
        {
            if (!window.OwnsViewport) continue;
            try { window.Draw(); }
            catch (Exception ex) { Failed(window, ex); }
        }
    }

    private static void Failed(Window window, Exception ex)
    {
        window.Close();
        _fault = "Camera unavailable. See the log.";
        Console.WriteLine($"[ooo-launch-complex] launch-complex camera: {ex}");
    }

    // KSA runs this even with the UI hidden. Substituting only our own secondary's controller avoids
    // SetCameraMode's global alert and ClearHeldPlayerInput. Secondary viewports don't have game audio.
    private static bool BeforeFrame(GameViewport __instance, double __0)
    {
        foreach (var window in Windows)
        {
            if (!ReferenceEquals(window.Viewport, __instance)) continue;
            try
            {
                // Loading another save can unfollow every camera without replacing the solar system.
                if (!window.OwnsViewport || !__instance.Visible || __instance.Mode != CameraMode.Orbit
                    || !TrySite(out var site) || !ReferenceEquals(window.Site, site)
                    || !ReferenceEquals(__instance.BaseCamera.Following, site.Body))
                {
                    window.Close();
                    return true;
                }
                window.Frame(__instance.BaseCamera, site, __0);
            }
            catch (Exception ex) { Failed(window, ex); }
            return false;
        }
        return true;
    }

    private static bool BeforeDraw(GameViewport __instance) => Owned(__instance) == null;

    private static Window? Owned(IViewport viewport)
    {
        foreach (var window in Windows)
            if (ReferenceEquals(window.Viewport, viewport) && window.OwnsViewport) return window;
        return null;
    }

    internal static SiteLights? LightsFor(IViewport viewport) => Owned(viewport)?.Lights;

    private sealed partial class Window(int slot) : IViewportOwner
    {
        internal IGameViewport? Viewport { get; private set; }
        internal SiteFrame? Site { get; private set; }
        internal SiteLights? Lights { get; private set; }
        internal int Index { get; private set; }
        internal int Frames { get; private set; }
        internal float Yaw { get; private set; }
        internal float Pitch { get; private set; }
        private double _heading, _elevation;
        private const float MaxPitch = 85;
        private float _previousFov;
        private bool _orthographic;
        internal bool OwnsViewport => Viewport != null && ViewportRegistry.TryGetOwned(this, out var owned)
            && ReferenceEquals(owned, Viewport);

        internal void Open(SiteFrame site, int index)
        {
            if (!ViewportRegistry.TryClaimSecondaryViewport(this, out var viewport)) return;
            Site = site;
            Viewport = viewport;
            _justOpened = true;
            _stableFrames = 0;
            var camera = viewport.BaseCamera;
            _previousFov = camera.GetFieldOfView() * (180f / MathF.PI);
            _orthographic = camera.Orthographic;
            Lights = SiteRenderer.Current?.Lights.ForCamera();
            viewport.SetResizeAllowed(true);
            camera.SetOrthographic(false);
            camera.SetFollow(site.Body, tidalLocking: true, changeControl: false, alert: false);
            viewport.SetVisible(true);
            Select(index);
        }

        private void Select(int index)
        {
            Index = index;
            Frames = 0;
            Yaw = Pitch = 0;
            Lights?.Clear();
            var shot = Shots[index];
            var forward = (shot.Target - shot.Eye).Normalized();
            _heading = Math.Atan2(forward.Y, forward.X);
            _elevation = Math.Asin(forward.Z);
            var viewport = Viewport!;
            viewport.SetName(shot.Title);
            viewport.BaseCamera.SetFieldOfView(shot.Fov);
            // A menu click happens after the viewport pass. Update the matrices before this frame renders.
            Frame(viewport.BaseCamera, Site!, 0);
        }

        private void Cycle(int step)
        {
            for (int i = (Index + step + Count) % Count; i != Index; i = (i + step + Count) % Count)
            {
                if (IsOpen(i)) continue;
                Select(i);
                return;
            }
        }

        internal void Frame(Camera camera, SiteFrame site, double delta)
        {
            var shot = Shots[Index];
            var rotation = site.Body.GetCcf2Cce();
            const double radians = Math.PI / 180;
            var (sy, cy) = Math.SinCos(_heading - Yaw * radians);
            var (sp, cp) = Math.SinCos(_elevation + Pitch * radians);
            var forward = site.DirectionToCcf(new double3(cy * cp, sy * cp, sp)).Transform(rotation);
            camera.PositionCce = site.ToCce(shot.Eye);
            camera.WorldRotation = Camera.LookAtRotation(forward, site.UpCcf.Transform(rotation));
            camera.NearbyCelestial = site.Body;
            camera.OnFrame(delta);
            // OnFrameCelestials supplies atmosphere and terrain distances only for KSA's main view.
            var distance = camera.PositionCce.Length();
            camera.DistanceToNearbyCelestialKm = distance * .001;
            camera.DistanceToNearbyCelestialSurfaceMeanKm = (distance - site.Body.MeanRadius) * .001;
            camera.NearbyCelestialTerrainHeight = site.Body.GetTerrainHeight(camera) * .001;
            camera.CurrentAltitudeKm = camera.DistanceToNearbyCelestialSurfaceMeanKm - camera.NearbyCelestialTerrainHeight;
            Frames++;
        }

        private void Turn(float2 delta)
        {
            Yaw = MathF.IEEERemainder(Yaw + delta.X, 360);
            float basePitch = (float)(_elevation * (180 / Math.PI));
            Pitch = Math.Clamp(basePitch + Pitch - delta.Y, -MaxPitch, MaxPitch) - basePitch;
        }

        internal void Close()
        {
            if (Viewport == null) return;
            try
            {
                if (!OwnsViewport) return;
                var camera = Viewport.BaseCamera;
                camera.NearbyCelestial = null;
                camera.SetFieldOfView(_previousFov);
                camera.SetOrthographic(_orthographic);
                if (Universe.WorldSun is { } sun)
                    camera.SetFollow(sun, tidalLocking: false, changeControl: false, alert: false);
                else camera.Unfollow(changeControl: false);
            }
            catch (Exception ex) { Console.WriteLine($"[ooo-launch-complex] restoring camera: {ex}"); }
            finally
            {
                Site = null;
                Lights = null;
                Viewport = null;
                Layout.Release(this);
                // Release by owner, so a camera reclaimed between frames stays with its new owner.
                try { ViewportRegistry.ReleaseSecondaryViewport(this); }
                catch (Exception ex) { Console.WriteLine($"[ooo-launch-complex] releasing camera: {ex}"); }
            }
        }
    }
}
