using System.Numerics;
using System.Runtime.InteropServices;
using Brutal.Numerics;
using Brutal.VulkanApi;
using Core;
using KSA;
using KSA.Rendering;
using RenderCore;
using SkyFawkes.Gpu;
using SkyFawkes.Settings;

namespace SkyFawkes.Rendering;

/// <summary>
/// Draws the plasma of every glowing craft, on the GPU alone (docs/DESIGN.md, section 6). Each craft has a box of cells
/// aligned with the airflow. The craft's part meshes are voxelized into it, compute passes solve a compressible flow
/// round them, and each view marches the result; streamers and sparks start from surface points picked on the GPU.
/// Nothing is read back.
/// </summary>
/// <remarks>
/// Main thread only. In the order of a frame: <see cref="Gather"/> (<c>AerodynamicEffectsRenderer.GatherVoxelSources</c>
/// postfix), <see cref="BeginFrame"/>, <see cref="Submit"/> and <see cref="Plan"/> (<c>Program.OnFrameEditor</c> postfix),
/// <see cref="SubmitLights"/> (<c>Program.UpdateRenderingResources</c> prefix), <see cref="Compute"/>
/// (<c>AerodynamicEffectsRenderer.Voxelize</c> postfix), then <see cref="DrawBeforeGlass"/> and <see cref="Draw"/> in
/// each view. The first exception on the GPU's side latches <see cref="Failed"/>, and everything is then a no-op until
/// the game recompiles a shader.
/// </remarks>
internal sealed unsafe partial class PlasmaRenderer : IDisposable
{
    /// <summary>Craft with boxes of this many cells or more use the fine voxelizer.</summary>
    private const int FineCells = 64;

    /// <summary>Voxels along the longest side of a craft with a smaller box.</summary>
    private const int CoarseVoxels = 48;

    private const int MaxItems = 256;

    private readonly List<PlasmaDrawItem> _items = new(16);
    private readonly DetailRequest[] _requests = new DetailRequest[MaxItems];
    private readonly int[] _order = new int[MaxItems];

    /// <summary>Every craft with gas, glowing or just gone dark.</summary>
    private readonly List<CraftGas> _gases = new(16);

    /// <summary>The game's voxelizer starts with room for 16 craft, so fewer would save nothing.</summary>
    private readonly GasVoxels _fine = new(16), _coarse = new(DetailPlanner.MaxCraft);

    private QualityProfile _quality = QualityProfile.For(PlasmaQuality.Medium);
    private float _detail = 1f, _solverSpeed = 1f;
    private bool _alwaysSolve, _fineGlow;
    private int _sliceView;
    private double _seconds, _now;
    private bool _failed, _lightsFailed, _disposed;
    private int _windowLightsThisFrame;
    private bool _windowLightsRayTraced;
    private FrameCounters _current, _last;

    /// <summary>What one frame recorded, for diagnostics and tests.</summary>
    internal struct FrameCounters
    {
        /// <summary>Craft solved, boxes made, steps over all craft, and cells times steps.</summary>
        public int Solved, NewBoxes, Steps;

        public long CellSteps;
        public bool Voxelized;

        /// <summary>Craft marched, summed over the views, and streamers and sparks drawn.</summary>
        public int Marched, Streamers, Sparks;

        /// <summary>Of the marched, those of the main view from inside a craft, before the window glass.</summary>
        public int BeforeGlass;
    }

    public bool Failed => _failed;

    /// <summary>The most recent error message (also printed to the console once).</summary>
    public string? LastError { get; private set; }

    internal FrameCounters Last => _last;

    internal IReadOnlyList<CraftGas> Gases => _gases;

    internal long Voxelizations => _fine.Voxelized + _coarse.Voxelized;

    /// <summary>GPU memory of all boxes, MB.</summary>
    internal float Megabytes
    {
        get
        {
            float sum = 0f;
            foreach (CraftGas gas in _gases) sum += gas.Box?.Megabytes ?? 0f;
            return sum;
        }
    }

    /// <summary>Lights placed at the windows of a cabin seen from its seat in the previous frame
    /// (<see cref="AddWindowLights"/>), and whether they went to the game's ray tracer as well.</summary>
    public int WindowLightsLastFrame { get; private set; }

    public bool WindowLightsRayTracedLastFrame { get; private set; }

    /// <summary>Empties the draw list. Once a frame, before any <see cref="Submit"/>.</summary>
    public void BeginFrame()
    {
        if (_disposed) return;
        WindowLightsLastFrame = _windowLightsThisFrame;
        WindowLightsRayTracedLastFrame = _windowLightsRayTraced;
        _windowLightsThisFrame = 0;
        _windowLightsRayTraced = false;
        _last = _current;
        _current = default;
        _items.Clear();
        if (_failed && ShadersChanged()) _failed = false;
    }

    /// <summary>Takes the settings the gas is solved and drawn with.</summary>
    public void Configure(SkyFawkesSettings settings)
    {
        _quality = settings.QualityProfile;
        _detail = settings.Detail;
        _solverSpeed = settings.SolverSpeed;
        _alwaysSolve = settings.AlwaysSolve;
        _fineGlow = settings.FineGlow;
        _sliceView = settings.SliceView;
    }

    /// <summary>The gas of a craft that starts to glow. <see cref="Release"/> it when the craft is gone or cold.</summary>
    public CraftGas CreateGas(Vehicle vehicle)
    {
        var gas = new CraftGas(vehicle);
        _gases.Add(gas);
        return gas;
    }

    public void Release(CraftGas? gas)
    {
        if (gas is null || !_gases.Remove(gas)) return;
        gas.Voxels?.Remove(gas);
        DropBox(gas);
    }

    private static void DropBox(CraftGas gas)
    {
        if (gas.Box is { } box) RetiredResourceQueue.Retire(box);
        gas.Box = null;
    }

    /// <summary>Queues one vehicle for this frame's lights and draws. No allocation once the list has grown.</summary>
    public void Submit(in PlasmaDrawItem item)
    {
        if (_disposed || _failed || _items.Count >= MaxItems) return;
        _items.Add(item);
    }

    /// <summary>Gives every submitted craft the size of its box for this frame, from its size on the screen.</summary>
    /// <param name="seconds">Real time since the last frame: the gas settles at the same pace whatever the game's speed.</param>
    public void Plan(double seconds)
    {
        if (_disposed || _failed) return;
        _seconds = seconds;
        _now += seconds;
        Span<PlasmaDrawItem> items = CollectionsMarshal.AsSpan(_items);
        Span<DetailRequest> requests = _requests.AsSpan(0, items.Length);
        for (int i = 0; i < items.Length; i++)
        {
            CraftGas gas = items[i].Gas;
            gas.Pixels = PixelsOnScreen(in items[i]);
            gas.Haste.Observe(items[i].Frame.FlowDirection, seconds);
            requests[i] = new DetailRequest { Pixels = gas.Pixels, Current = gas.WantedCells, Pace = gas.Haste.Pace };
        }

        DetailPlanner.Plan(requests, _order.AsSpan(0, items.Length), in _quality, _detail);
        // Largest on the screen first, so that those get the fine voxels.
        for (int k = 0; k < items.Length; k++)
        {
            int i = _order[k];
            CraftGas gas = items[i].Gas;
            gas.Frame = Program.FrameNumber;
            gas.Mach = items[i].Mach;
            int cells = requests[i].Cells;
            gas.Pace = requests[i].PaceGiven;
            if (cells >= FineCells && !ReferenceEquals(gas.Voxels, _fine) && !_fine.TryAdd(gas)) cells = DetailPlanner.Below(FineCells);
            if (cells is > 0 and < FineCells && !ReferenceEquals(gas.Voxels, _coarse) && !_coarse.TryAdd(gas)) cells = 0;
            gas.WantedCells = cells;
            if (cells == 0) DropBox(gas);
        }
    }

    /// <summary>The body's radius in pixels of the view that shows it largest; a quarter of that when no view has the
    /// craft or its trail in sight, so that its plasma is there when the camera turns to it.</summary>
    private static float PixelsOnScreen(in PlasmaDrawItem item)
    {
        if (item.Vehicle is not { IsDisposed: false } vehicle) return 0f;
        float most = 0f;
        double radius = Math.Max(item.Frame.BodyRadius, 0.35f * item.HalfExtents.Length());
        double reach = item.HalfExtents.Length() + Math.Max(item.Frame.TrailLength, item.Frame.StreamerLength);
        foreach (IViewport viewport in ViewportRegistry.Views)
        {
            if (!IsPlasmaView(viewport) || viewport.OffscreenTarget is not { } target) continue;
            Camera camera = viewport.GetCamera();
            double3 ego = TransformPoint(item.Centre, vehicle.GetMatrixAsmb2Ego(camera));
            if (!IsFinite(ego)) continue;
            double distance = Math.Max(ego.Length(), radius);
            float pixels = (float)(radius / distance) * FocalPixels(camera, target);
            if (camera.IsSphereOutsideFrustum(ego, reach)) pixels *= 0.25f;
            most = MathF.Max(most, pixels);
        }

        return float.IsFinite(most) ? most : 0f;
    }

    /// <summary>Pixels a metre covers at clip w = 1.</summary>
    private static float FocalPixels(Camera camera, RenderTarget target)
    {
        ViewProjection mvp = camera.MVP;
        return MathF.Abs(mvp.projection.M22) * 0.5f * target.Extent.Height;
    }

    /// <summary>Collects the part meshes of craft that changed. The game collects for its own volumes at the same point of
    /// the frame: after the parts' derived state is flushed and before the solvers start.</summary>
    public void Gather()
    {
        if (_disposed || _failed || _gases.Count == 0) return;
        try
        {
            _fine.Gather(_now);
            _coarse.Gather(_now);
        }
        catch (Exception ex)
        {
            Fail("collecting part meshes", ex);
        }
    }

    /// <summary>Drops the gas of every craft (another world).</summary>
    public void Clear()
    {
        _items.Clear();
        for (int i = _gases.Count - 1; i >= 0; i--) Release(_gases[i]);
    }

    /// <summary>Starts every craft's gas over, from undisturbed air.</summary>
    public void RestartGas()
    {
        foreach (CraftGas gas in _gases) DropBox(gas);
    }

    /// <summary>
    /// Called from a prefix on <c>Program.Dispose()</c>, before the game destroys the device: waits for the device to idle
    /// and destroys everything. Idempotent.
    /// </summary>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _items.Clear();
        try
        {
            if (Program.GetRenderer() is { } renderer) ReleaseGpuObjects(renderer);
        }
        catch (Exception ex)
        {
            Fail("disposal", ex);
        }
    }

    private static bool IsPlasmaView(IViewport viewport) =>
        viewport.Visible
        && !Program.EditorFlag
        && viewport.Type is ViewportType.Main or ViewportType.Secondary
        && viewport.HasAny(ViewportOptionFlags.RenderVehicles);

    private void Fail(string operation, Exception error)
    {
        _failed = true;
        _items.Clear();
        Report(operation, error);
    }

    private void Report(string operation, Exception error)
    {
        string message = $"{operation} failed: {error.GetType().Name}: {error.Message}";
        if (message != LastError) Console.WriteLine($"[sky-fawkes] {message}\n{error.StackTrace}");
        LastError = message;
    }

    private static Vector3 FlowOrDefault(Vector3 flow)
    {
        float length = flow.Length();
        return length > 1e-6f && float.IsFinite(length) ? flow / length : Vector3.UnitZ;
    }

    /// <summary>Row-vector point transform, <c>(p, 1) * m</c>, in double.</summary>
    private static double3 TransformPoint(double3 p, in double4x4 m) =>
        m.X.XYZ * p.X + m.Y.XYZ * p.Y + m.Z.XYZ * p.Z + m.Translation;

    private static double3 TransformPoint(Vector3 p, in double4x4 m) =>
        m.X.XYZ * p.X + m.Y.XYZ * p.Y + m.Z.XYZ * p.Z + m.Translation;

    /// <summary>Inverse of a rotation followed by a translation, for row vectors.</summary>
    private static double4x4 Inverse(in double4x4 m)
    {
        double3 x = m.X.XYZ, y = m.Y.XYZ, z = m.Z.XYZ, t = m.Translation;
        return new double4x4(
            x.X, y.X, z.X, 0.0,
            x.Y, y.Y, z.Y, 0.0,
            x.Z, y.Z, z.Z, 0.0,
            -double3.Dot(t, x), -double3.Dot(t, y), -double3.Dot(t, z), 1.0);
    }

    private static Vector3 ToVector(float3 v) => new(v.X, v.Y, v.Z);

    private static Vector3 ToVector(double3 v) => new((float)v.X, (float)v.Y, (float)v.Z);

    private static float Peak(Vector3 value) => NonNegative(MathF.Max(value.X, MathF.Max(value.Y, value.Z)));

    private static float NonNegative(float value) => float.IsFinite(value) ? MathF.Max(value, 0f) : 0f;

    private static bool IsFinite(double3 value) =>
        double.IsFinite(value.X) && double.IsFinite(value.Y) && double.IsFinite(value.Z);
}
