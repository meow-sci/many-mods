using System;
using System.Reflection;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.FloatyMcFloatface.Core;

namespace MeowSci.FloatyMcFloatface.Game;

/// <summary>
/// The cabin view: a camera window looking around a Floaty cabin from one of <see cref="CabinViews.All"/>, without
/// leaving the main view. It leases one of KSA's spare secondary viewports (the windows View > Add Camera opens;
/// <c>ViewportRegistry.TryClaimSecondaryViewport</c>), puts it in Fixed mode following the pod's vessel and marks it
/// inside a vehicle so cabins are drawn. A prefix on <c>FixedController.OnFrame</c> writes the pose for this viewport
/// only, from the pod part's transform in the same frame as the render camera (unscience's Hot Pursuit does the same
/// for its part cameras). A prefix on <c>GameViewport.DrawImGui</c> skips KSA's own window for it: the mod's
/// console-style <see cref="Ui.CabinViewWindow"/> draws the picture instead, with the view buttons under it and
/// drag-to-look. Main thread only.
/// </summary>
/// <remarks>KSA renders secondary viewports without the main view's light and shadow passes
/// (<c>Program.RenderViewport</c> against the main frame's cascaded shadows, light compute and cloud shadows), so
/// the cabin is lit as if the hull let all the sun in. Nothing a mod can sensibly change. Re-checked on KSA
/// 2026.12.16.6121: secondary viewports still draw forward (<c>Program.RenderViewport</c>), without the main view's
/// deferred g-buffer, ambient occlusion, shadow pre-pass or screen space shadows.</remarks>
internal sealed class CabinViewport : IDisposable
{
    public const string WindowName = "Floaty Cabin View";

    private sealed class Owner : IViewportOwner;

    /// <summary>How far drag-to-look may tilt the view up or down from its vantage point's, in degrees.</summary>
    public const double MaxPitch = 85.0;

    private static CabinViewport? _instance;
    private static MethodInfo? _target;
    private static MethodInfo? _drawTarget;

    private readonly Owner _owner = new();
    private IGameViewport? _viewport;
    private Vehicle? _pod;

    /// <summary>Whether the prefix is in.</summary>
    public static bool IsAvailable => _instance != null;

    /// <summary>The view shown, 0 to 9 (the window's buttons are numbered from 1).</summary>
    public int Index { get; private set; }

    /// <summary>Whether the view window is open.</summary>
    public bool Shown => _viewport != null;

    /// <summary>The vessel it looks into, or null.</summary>
    public Vehicle? Pod => _viewport != null ? _pod : null;

    /// <summary>Set when the view opens; the cabin view window places itself beside the Floaty window and clears it.</summary>
    public bool JustOpened { get; set; }

    /// <summary>Drag-to-look: how far the view is turned right (yaw) and up (pitch) from the vantage point's
    /// direction, in degrees, about the vantage point's up and right. Picking a view sets both back to 0.</summary>
    public double Yaw { get; private set; }

    public double Pitch { get; private set; }

    /// <summary>The leased viewport while the view is open, for the window to draw.</summary>
    public IGameViewport? Viewport => _viewport;

    /// <summary>Why it could not open, or empty.</summary>
    public string Problem { get; private set; } = "";

    /// <summary>A vantage point the harness set in place of the numbered one, until the next pick.</summary>
    public CabinView? Override { get; set; }

    public CabinView View => Override ?? CabinViews.All[Index];

    /// <summary>The view window's picture as KSA last laid it out, for the harness.</summary>
    public int2 Size => _viewport?.Size ?? int2.Zero;

    public void Apply(Harmony harmony)
    {
        _target = AccessTools.Method(typeof(FixedController), nameof(FixedController.OnFrame),
                      new[] { typeof(IViewport), typeof(double) })
                  ?? throw new MissingMethodException("KSA.FixedController.OnFrame not found");
        _drawTarget = AccessTools.Method(typeof(GameViewport), nameof(GameViewport.DrawImGui))
                      ?? throw new MissingMethodException("KSA.GameViewport.DrawImGui not found");
        harmony.Patch(_target, prefix: new HarmonyMethod(typeof(CabinViewport), nameof(BeforeFixedFrame)));
        harmony.Patch(_drawTarget, prefix: new HarmonyMethod(typeof(CabinViewport), nameof(BeforeDrawImGui)));
        _instance = this;
    }

    public void Remove(Harmony harmony)
    {
        Hide();
        if (_target != null)
            harmony.Unpatch(_target, HarmonyPatchType.Prefix, harmony.Id);
        if (_drawTarget != null)
            harmony.Unpatch(_drawTarget, HarmonyPatchType.Prefix, harmony.Id);
        _target = null;
        _drawTarget = null;
        if (ReferenceEquals(_instance, this))
            _instance = null;
    }

    /// <summary>Opens the view window into <paramref name="pod"/>'s cabin (or moves it there).</summary>
    public bool Show(Vehicle pod)
    {
        Problem = "";
        if (!IsAvailable)
        {
            Problem = "The cabin view is unavailable (see the log).";
            return false;
        }
        if (Program.Editor != null)
        {
            Problem = "Open the cabin view in flight.";
            return false;
        }
        if (Pods.FindPod(pod) == null)
        {
            Problem = $"{pod.Id} has no Floaty pod.";
            return false;
        }
        _pod = pod;
        if (_viewport == null)
        {
            if (!ViewportRegistry.TryClaimSecondaryViewport(_owner, out var viewport))
            {
                Problem = "All of KSA's camera windows are in use: close one (View > cameras).";
                return false;
            }
            _viewport = viewport;
            Configure(viewport);
            JustOpened = true;
        }
        else
        {
            Follow(_viewport);
        }
        return true;
    }

    public void Hide()
    {
        if (_viewport is { } viewport)
            Forget(viewport);
        _viewport = null;
        try { ViewportRegistry.ReleaseSecondaryViewport(_owner); }
        catch (Exception ex) { Console.WriteLine($"floaty-mcfloatface: cabin view release: {ex.Message}"); }
    }

    public bool Toggle(Vehicle? pod)
    {
        if (Shown)
        {
            Hide();
            return true;
        }
        if (pod != null)
            return Show(pod);
        Problem = "No Floaty pod in flight.";
        return false;
    }

    public void Select(int index)
    {
        Index = CabinViews.Wrap(index);
        Override = null;
        Yaw = 0;
        Pitch = 0;
    }

    /// <summary>Turns the view by a drag: <paramref name="right"/> and <paramref name="up"/> degrees.</summary>
    public void Look(double right, double up)
    {
        Yaw = Math.IEEERemainder(Yaw + right, 360.0);
        Pitch = Math.Clamp(Pitch + up, -MaxPitch, MaxPitch);
    }

    /// <summary>Sets the drag-to-look turn outright (the harness).</summary>
    public void SetLook(double yaw, double pitch)
    {
        Yaw = 0;
        Pitch = 0;
        Look(yaw, pitch);
    }

    public void Next() => Select(Index + 1);

    public void Previous() => Select(Index - 1);

    /// <summary>Every frame: lets go when the lease was taken back or the pod is gone.</summary>
    public void Update()
    {
        if (_viewport == null)
            return;
        if (!ViewportRegistry.TryGetOwned(_owner, out var owned) || !ReferenceEquals(owned, _viewport))
        {
            Forget(_viewport);
            _viewport = null;
            return;
        }
        if (_pod is not { IsDisposed: false } pod || Pods.FindPod(pod) == null)
        {
            Hide();
            Problem = "The cabin view's vessel is gone.";
            return;
        }
        if (!_viewport.Visible)
            _viewport.SetVisible(true);
    }

    public void Dispose() => Hide();

    private void Configure(IGameViewport viewport)
    {
        viewport.SetName(WindowName);
        viewport.SetCameraMode(CameraMode.Fixed);
        viewport.SetResizeAllowed(true);
        viewport.RequestResize(new int2(CabinViews.Width, CabinViews.Height));
        viewport.SetInsideVehicle(true);
        viewport.BaseCamera.SetFieldOfView(CabinViews.FieldOfView);
        Follow(viewport);
        viewport.SetVisible(true);
    }

    private void Follow(IGameViewport viewport)
    {
        if (_pod != null && !ReferenceEquals(viewport.BaseCamera.Following, _pod))
            viewport.BaseCamera.SetFollow(_pod, tidalLocking: true, changeControl: false, alert: false);
    }

    private static void Forget(IGameViewport viewport)
    {
        try
        {
            viewport.SetInsideVehicle(false);
            viewport.BaseCamera.NearbyCelestial = null;
        }
        catch (Exception ex) { Console.WriteLine($"floaty-mcfloatface: cabin view reset: {ex.Message}"); }
    }

    /// <summary>Before KSA draws a secondary viewport's own window: skipped for the cabin view's (the mod draws it).</summary>
    private static bool BeforeDrawImGui(GameViewport __instance)
    {
        var view = _instance;
        return view?._viewport is not { } ours || !ReferenceEquals(ours, __instance);
    }

    /// <summary>Before KSA's Fixed camera moves a viewport: for the cabin view's, writes the pose and skips the stock
    /// update (GameViewport still bakes the camera's matrices right after).</summary>
    private static bool BeforeFixedFrame(IViewport inViewport)
    {
        var view = _instance;
        if (view?._viewport is not { } ours || !ReferenceEquals(ours, inViewport))
            return true;
        try
        {
            view.Pose(ours);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"floaty-mcfloatface: cabin view pose: {ex.Message}");
        }
        return false;
    }

    private void Pose(IGameViewport viewport)
    {
        if (_pod is not { IsDisposed: false } vehicle || Pods.FindPod(vehicle) is not { } podPart)
            return;
        Follow(viewport);
        var view = View;
        var reference = Program.MainViewport.GetCamera();
        var vehicleMatrix = vehicle.GetMatrixAsmb2Ego(reference);
        var podMatrix = podPart.MatrixAsmb2Ego(in vehicleMatrix);
        var at = double3.Transform(new double3(view.At.X, view.At.Y, view.At.Z), podMatrix);
        var look = double3.Transform(new double3(view.Look.X, view.Look.Y, view.Look.Z), podMatrix);
        var forward = (look - at).Normalized();
        var up = double3.TransformNormal(new double3(view.Up.X, view.Up.Y, view.Up.Z), podMatrix);
        up -= forward * double3.Dot(up, forward);
        if (up.LengthSquared() < 1e-12)
            return;
        up = up.Normalized();
        if (Yaw != 0 || Pitch != 0)
        {
            // The camera's right is forward x up (Camera.LookAtRotation). Turn right about up, then up about the new right.
            var right = double3.Cross(forward, up).Normalized();
            var yaw = Yaw * Math.PI / 180.0;
            forward = (forward * Math.Cos(yaw) + right * Math.Sin(yaw)).Normalized();
            right = double3.Cross(forward, up).Normalized();
            var pitch = Pitch * Math.PI / 180.0;
            var tilted = (forward * Math.Cos(pitch) + up * Math.Sin(pitch)).Normalized();
            up = double3.Cross(right, tilted).Normalized();
            forward = tilted;
        }

        var camera = viewport.BaseCamera;
        camera.PositionEcl = reference.EgoToEcl(at);
        camera.ClampCamera();
        SynchronizeCelestial(camera);
        camera.WorldRotation = Camera.LookAtRotation(forward, up);
        camera.SetFieldOfView(CabinViews.FieldOfView);
    }

    /// <summary>KSA updates only the main camera's nearby body; terrain, atmosphere and lighting read it. The same
    /// rule as the main camera (within 80,000 km of the surface), as Hot Pursuit does.</summary>
    private static void SynchronizeCelestial(Camera camera)
    {
        var nearby = Program.FindNearbyCelestial(camera);
        if (nearby == null)
        {
            camera.NearbyCelestial = null;
            return;
        }
        var distanceKm = camera.DistanceTo(nearby.GetPositionEcl()) * 0.001;
        var surfaceKm = distanceKm - nearby.MeanRadius * 0.001;
        if (surfaceKm > 80000.0)
        {
            camera.NearbyCelestial = null;
            return;
        }
        camera.NearbyCelestial = nearby;
        camera.DistanceToNearbyCelestialKm = distanceKm;
        camera.DistanceToNearbyCelestialSurfaceMeanKm = surfaceKm;
        camera.NearbyCelestialTerrainHeight = nearby.GetTerrainHeight(camera) * 0.001;
        var positionCce = nearby.GetPositionCce(camera);
        var terrainRadius = nearby.MeanRadius + nearby.GetTerrainHeightFromDirCce(positionCce.Normalized());
        camera.CurrentAltitudeKm = (positionCce.Length() - terrainRadius) * 0.001;
    }
}
