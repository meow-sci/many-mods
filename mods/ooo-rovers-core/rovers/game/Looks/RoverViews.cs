using System.Numerics;
using Brutal.Numerics;
using KSA;
using MeowSci.OutOfOptions.Contracts;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>One set of cameras for the rover that owns the HUD. All state is on the main thread.</summary>
internal static partial class RoverViews
{
    private static RoverInstance? _rover;
    private static RoverSolver? _solver;
    private static string? _error;
    internal static RoverView[] Choices { get; private set; } = [];
    internal static bool Available;
    internal static CameraLayout Layout { get; set; } = null!;
    internal static string? Error => _error;
    internal const string Limit = "Camera limit reached. Close a view.";

    internal static void Clear()
    {
        foreach (var view in Choices) view.Close();
        Choices = [];
        _rover = null;
        _solver = null;
        _error = null;
        PopupVisible = false;
    }

    // At the solver join, including frames where DrawUI is skipped. ResetPhysics replaces the solver
    // while retaining the same rig. Part loss and rebuilds likewise invalidate the mounts.
    internal static void Update()
    {
        if (!Program.DrawUI || RoverControl.Showing == null) Layout.Avoid(CameraGroup.Rover, null);
        if (_rover == null) return;
        if (!ReferenceEquals(RoverControl.Showing?.Rover, _rover) || !ReferenceEquals(_rover.Solver, _solver)
            || !CanInspect(_rover))
        {
            Clear();
            return;
        }
        foreach (var view in Choices)
            if (view.Viewport is { } viewport && (!view.Owns(viewport) || !viewport.Visible || viewport.Mode != CameraMode.Fixed))
                view.Close();
        if (_error == Limit && ViewportRegistry.AvailableSecondaryCount > 0) _error = null;
    }

    private static bool CanInspect(RoverInstance rover) => Available && Program.DrawUI && !Program.IsEditorOpen
        && ReferenceEquals(rover.Vehicle, Program.ControlledVehicle) && !rover.Vehicle.IsDisposed
        && rover.CanSolve && !rover.Recovery.AwaitingPlayer;

    private static void Prepare(RoverInstance rover)
    {
        if (ReferenceEquals(_rover, rover) && ReferenceEquals(_solver, rover.Solver)) return;
        Clear();
        if (!CanInspect(rover) || rover.Rig == null || rover.RigLayout == null) return;
        var mounts = InspectionView.Build(rover.Rig, rover.RigLayout, rover.RigCentreOfMass);
        Choices = mounts.Select(mount => new RoverView(mount)).ToArray();
        _rover = rover;
        _solver = rover.Solver;
    }

    internal static void Toggle(RoverView view)
    {
        if (_rover == null || !CanInspect(_rover)) return;
        _error = null;
        if (view.Viewport != null) view.Close();
        else
        {
            try
            {
                int slot = 0;
                while (Choices.Any(other => other.Viewport != null && other.Slot == slot)) slot++;
                if (!view.Open(_rover.Vehicle, slot)) _error = Limit;
            }
            catch (Exception ex) { Failed(view, ex); }
        }
    }

    internal static void Failed(RoverView view, Exception ex)
    {
        view.Close();
        _error = "Camera unavailable. See the log.";
        RoverControl.Fault(ex);
    }

    private static void Cycle(RoverView view, int direction)
    {
        int index = Array.IndexOf(Choices, view);
        if (index < 0 || view.Viewport is not { } viewport || !view.Owns(viewport)) return;
        for (int next = (index + direction + Choices.Length) % Choices.Length;
             next != index; next = (next + direction + Choices.Length) % Choices.Length)
        {
            var nextView = Choices[next];
            if (nextView.Viewport != null) continue;
            // Keep the same owner, window ID and lease. The picker stays in mount order.
            view.ExchangeMount(nextView, viewport);
            (Choices[index], Choices[next]) = (nextView, view);
            return;
        }
    }

    private static RoverView? Owned(IViewport viewport)
    {
        foreach (var view in Choices)
            if (view.Owns(viewport)) return view;
        return null;
    }

    // KSA's own window and FixedController remain untouched for all other owners, even on same-frame reuse.
    internal static bool BeforeDraw(GameViewport __instance) => Owned(__instance) == null;

    internal static bool BeforeFixed(IViewport __0)
    {
        if (Owned(__0) is not { } view || _rover == null) return true;
        try
        {
            if (_rover.Vehicle.IsDisposed || !ReferenceEquals(Program.ControlledVehicle, _rover.Vehicle)) view.Close();
            else view.Pose(_rover.Vehicle);
        }
        catch (Exception ex) { Failed(view, ex); }
        return false;
    }
}

/// <summary>A single selectable camera and its KSA secondary viewport while open.</summary>
internal sealed partial class RoverView(InspectionView mount) : IViewportOwner
{
    internal InspectionView Mount { get; private set; } = mount;
    private string _title = ((mount.Suspension ? "Suspension   " : "") + mount.Label).ToUpperInvariant();
    internal IGameViewport? Viewport { get; private set; }
    internal int Slot { get; private set; }
    internal float Yaw, Pitch;
    internal int Frames;
    private float _previousFov;
    private bool _orthographic;

    internal bool Owns(IViewport viewport) => ReferenceEquals(viewport, Viewport)
        && ViewportRegistry.TryGetOwned(this, out var owned) && ReferenceEquals(owned, viewport);

    internal void ExchangeMount(RoverView other, IGameViewport viewport)
    {
        viewport.SetName(other._title);
        (Mount, other.Mount) = (other.Mount, Mount);
        (_title, other._title) = (other._title, _title);
        (Button, other.Button) = (other.Button, Button);
        Yaw = Pitch = 0;
    }

    internal bool Open(Vehicle vehicle, int slot)
    {
        if (!ViewportRegistry.TryClaimSecondaryViewport(this, out var viewport)) return false;
        Viewport = viewport;
        Slot = slot;
        Frames = 0;
        Yaw = Pitch = 0;
        _stableFrames = 0;
        _justOpened = true;
        var camera = viewport.BaseCamera;
        _previousFov = camera.GetFieldOfView() * (180f / MathF.PI);
        _orthographic = camera.Orthographic;
        viewport.SetName(_title);
        viewport.SetCameraMode(CameraMode.Fixed);
        viewport.SetResizeAllowed(true);
        camera.SetOrthographic(false);
        camera.SetFieldOfView(InspectionView.FieldOfView);
        camera.SetFollow(vehicle, tidalLocking: true, changeControl: false, alert: false);
        viewport.SetVisible(true);
        // Opening is after OnFrameViewports. Bake the new pose before the first visible frame.
        viewport.OnFrame(0);
        return true;
    }

    internal void Close()
    {
        if (Viewport is not { } viewport) return;
        try
        {
            if (!Owns(viewport)) return;
            var camera = viewport.BaseCamera;
            camera.NearbyCelestial = null;
            camera.SetFieldOfView(_previousFov);
            camera.SetOrthographic(_orthographic);
            // Give the recycled camera KSA's ordinary fallback without a "Following Sol" alert.
            if (Universe.WorldSun is { } sun)
                camera.SetFollow(sun, tidalLocking: false, changeControl: false, alert: false);
            else camera.Unfollow(changeControl: false);
        }
        catch (Exception ex) { RoverControl.Fault(ex); }
        finally
        {
            Viewport = null;
            RoverViews.Layout.Release(this);
            try { ViewportRegistry.ReleaseSecondaryViewport(this); }
            catch (Exception ex) { RoverControl.Fault(ex); }
        }
    }

    internal void Pose(Vehicle vehicle)
    {
        static double3 D(Vector3 v) => new(v.X, v.Y, v.Z);
        var camera = Viewport!.BaseCamera;
        var reference = Program.MainViewport.GetCamera();
        var matrix = vehicle.GetMatrixAsmb2Ego(reference);
        var (forward, up) = Mount.Look(Yaw, Pitch);
        var eye = double3.Transform(D(Mount.Eye), matrix);
        if (!double.IsFinite(eye.LengthSquared())) throw new InvalidOperationException("Invalid rover camera transform");
        camera.PositionEcl = reference.EgoToEcl(eye);
        camera.ClampCamera();
        camera.WorldRotation = Camera.LookAtRotation(double3.TransformNormal(D(forward), matrix),
            double3.TransformNormal(D(up), matrix));
        // KSA refreshes these for its main camera only. The secondary terrain and atmosphere need them too.
        var body = Program.FindNearbyCelestial(camera);
        camera.NearbyCelestial = body;
        if (body != null)
        {
            var point = body.GetPositionCce(camera);
            var distance = point.Length();
            camera.DistanceToNearbyCelestialKm = distance * .001;
            camera.DistanceToNearbyCelestialSurfaceMeanKm = (distance - body.MeanRadius) * .001;
            camera.NearbyCelestialTerrainHeight = body.GetTerrainHeight(camera) * .001;
            camera.CurrentAltitudeKm = (distance - body.MeanRadius - body.GetTerrainHeightFromDirCce(point.Normalized())) * .001;
        }
        Frames++;
    }
}
