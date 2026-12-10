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
/// <c>ViewportRegistry.TryClaimSecondaryViewport</c>), keeps KSA's own window for it, puts it in Fixed mode
/// following the pod's vessel and marks it inside a vehicle so cabins are drawn. A prefix on
/// <c>FixedController.OnFrame</c> writes the pose for this viewport only, from the pod part's transform in the same
/// frame as the render camera (unscience's Hot Pursuit does the same for its part cameras). Closing KSA's window
/// releases the lease; the window's switch follows. Main thread only.
/// </summary>
internal sealed class CabinViewport : IDisposable
{
    public const string WindowName = "Floaty Cabin View";

    private sealed class Owner : IViewportOwner;

    private static CabinViewport? _instance;
    private static MethodInfo? _target;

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

    /// <summary>Frames left in which the window moves KSA's view window beside itself (KSA opens it at the top
    /// right, over this window); a few, as KSA draws the view window first the frame after it opens.</summary>
    public int PlaceFrames { get; set; }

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
        harmony.Patch(_target, prefix: new HarmonyMethod(typeof(CabinViewport), nameof(BeforeFixedFrame)));
        _instance = this;
    }

    public void Remove(Harmony harmony)
    {
        Hide();
        if (_target != null)
            harmony.Unpatch(_target, HarmonyPatchType.Prefix, harmony.Id);
        _target = null;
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
            PlaceFrames = 3;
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
    }

    public void Next() => Select(Index + 1);

    public void Previous() => Select(Index - 1);

    /// <summary>Every frame: lets go when KSA's window was closed (that releases the lease) or the pod is gone.</summary>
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
