using Brutal;
using Brutal.Numerics;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using Core;
using KSA;
using purrTTY.GameMod.InWorld.Settings;
using RenderCore;

namespace purrTTY.GameMod.InWorld.Display;

/// <summary>
///     Where an in-world terminal is: the live model / MVP of its unit quad (local corners
///     -0.5..0.5, scaled to the record's width and height in metres) and the ego-space ray pick
///     that maps a cursor hit to the panel's UV. The terminal grid is drawn onto this quad.
///     <para>
///         Two anchor modes, selected per frame from <see cref="InWorldTerminalRecord"/>:
///         <list type="bullet">
///             <item><b>Part</b>: ego-space MVP anchored to a Part/SubPart pose (rotation +
///                   position, excluding the part's own scale), depth-tested against the scene.</item>
///             <item><b>Billboard</b>: a view-space MVP (camera-locked HUD panel), always on top or
///                   depth-tested per <see cref="InWorldTerminalRecord.BillboardAlwaysOnTop"/>.</item>
///         </list>
///     </para>
///     <para>
///         Main thread only. It reads the record live each frame, so editing the placement updates
///         the panel instantly. It owns no GPU object.
///     </para>
/// </summary>
public sealed class InWorldQuad
{
    private readonly InWorldTerminalRecord _settings;

    // Part-follow tracking: once a specifically-targeted part resolves, hold the Part
    // object and follow it by identity so the anchor survives a vessel decouple/dock —
    // KSA moves the same Part instance into the new vehicle. Session-only (the object is
    // per-run; a fresh run re-resolves from the persisted vehicle/part id), and invalidated
    // when the target ids change (live edit in the Configure panel). See gotcha 31.
    private Part? _anchoredPart;
    private string? _anchoredForVehicleId;
    private string? _anchoredForPartId;
    private int _anchoredForPartIndex;
    private string? _anchoredForSubPartId;

    /// <summary>
    ///     True when the live model matrix can be composed this frame. Billboard mode
    ///     needs only a camera; part mode also needs a controlled vessel and a
    ///     resolvable anchor part.
    /// </summary>
    public bool IsAnchored => TryComputeModel(out _, out _);

    public InWorldQuad(InWorldTerminalRecord settings)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _settings = settings;
    }

    /// <summary>
    ///     The quad's local-to-clip matrix this frame (row-vector convention) and whether it draws
    ///     on top of the scene. False when it cannot be placed (no camera, or part mode with no
    ///     anchor part).
    /// </summary>
    public bool TryComputeMvp(out float4x4 mvp, out bool onTop)
    {
        mvp = float4x4.Identity;
        if (!TryComputeModel(out float4x4 model, out onTop))
        {
            return false;
        }

        var camera = Program.GetMainCamera();
        if (camera == null)
        {
            return false;
        }

        // Part mode: model is in ego space, multiply by view*projection. Billboard mode: model is
        // already in view space, multiply by projection.
        mvp = _settings.IsBillboard
            ? model * camera.MVP.projection
            : model * camera.MVP.viewProjection;
        return true;
    }

    /// <summary>
    ///     Ego-space ray vs. quad pick (click-to-focus + app-mouse mapping). Works in both
    ///     anchor modes: part mode is already ego-space; billboard mode composes its
    ///     view-space model and folds the inverse-view rotation (<c>VPInv.view</c>) so the
    ///     panel is tested in the same ego space as <c>Cursor.GetEgoRay(viewport)</c>. The local
    ///     corners MUST match the grid-to-local mapping in <c>InWorldTerminalInstance.RecordDraw</c>
    ///     (local -0.5..0.5, grid top-left at (-0.5, +0.5)).
    /// </summary>
    public bool TryRaycast(Ray ray, out double t, out float2 uv)
    {
        t = double.MaxValue;
        uv = default;
        if (!TryComputeEgoModel(out float4x4 modelEgo)) return false;

        float3 v0Local = new float3(-0.5f, -0.5f, 0f);
        float3 v1Local = new float3( 0.5f, -0.5f, 0f);
        float3 v2Local = new float3( 0.5f,  0.5f, 0f);
        float3 v3Local = new float3(-0.5f,  0.5f, 0f);

        double3 v0 = ToDouble3(float3.Transform(v0Local, modelEgo));
        double3 v1 = ToDouble3(float3.Transform(v1Local, modelEgo));
        double3 v2 = ToDouble3(float3.Transform(v2Local, modelEgo));
        double3 v3 = ToDouble3(float3.Transform(v3Local, modelEgo));

        bool any = false;
        if (ray.RaycastMollerTrumbore(v0, v1, v2, out double t0))
        {
            t = t0;
            any = true;
        }
        if (ray.RaycastMollerTrumbore(v0, v2, v3, out double t1))
        {
            if (!any || t1 < t)
            {
                t = t1;
            }
            any = true;
        }

        if (!any)
        {
            return false;
        }

        // Texture UV of the hit: project the hit point onto the quad's two edge
        // vectors. v0 = local(-0.5,-0.5) with uv(0,1); the +X edge (v0→v1) runs
        // u 0→1, the +Y edge (v0→v3) runs v 1→0 (V flipped: grid row 0 is the top edge).
        double3 hit = new double3(
            ray.Origin.X + t * ray.Direction.X,
            ray.Origin.Y + t * ray.Direction.Y,
            ray.Origin.Z + t * ray.Direction.Z);
        double3 ex = v1 - v0;
        double3 ey = v3 - v0;
        double3 d = hit - v0;
        double s = double3.Dot(d, ex) / double3.Dot(ex, ex);
        double w = double3.Dot(d, ey) / double3.Dot(ey, ey);
        uv = new float2(
            (float)Math.Clamp(s, 0.0, 1.0),
            (float)Math.Clamp(1.0 - w, 0.0, 1.0));
        return true;
    }

    /// <summary>
    ///     Composes the model matrix for the active anchor mode. Returns false when it
    ///     cannot be composed this frame. <paramref name="useNoDepth"/> selects the
    ///     always-on-top pipeline variant.
    /// </summary>
    private bool TryComputeModel(out float4x4 model, out bool useNoDepth)
    {
        model = float4x4.Identity;
        useNoDepth = false;

        var camera = Program.GetMainCamera();
        if (camera == null) return false;

        if (_settings.IsBillboard)
        {
            return TryComputeBillboardModel(out model, out useNoDepth);
        }

        // Part mode is always depth-tested (it lives in the scene; the vessel occludes it).
        return TryComputePartModel(camera, out model);
    }

    /// <summary>
    ///     Composes the model matrix in <b>ego</b> space for both anchor modes, for
    ///     ray-picking against the ego-space <c>Cursor.GetEgoRay(viewport)</c>. Part mode is already
    ///     ego-space; billboard mode builds its view-space model and right-multiplies the
    ///     inverse-view rotation (<c>VPInv.view</c>, view→ego) — exact because the view
    ///     matrix is a pure rotation about the ego origin. Returns false when no model can
    ///     be composed this frame.
    /// </summary>
    private bool TryComputeEgoModel(out float4x4 modelEgo)
    {
        modelEgo = float4x4.Identity;

        var camera = Program.GetMainCamera();
        if (camera == null) return false;

        if (_settings.IsBillboard)
        {
            if (!TryComputeBillboardModel(out float4x4 modelView, out _)) return false;

            // model maps local→view; VPInv.view maps view→ego. Row-vector convention, so
            // chain local→view→ego is model * VPInv.view (matches RecordDraw's basis).
            modelEgo = modelView * camera.VPInv.view;
            return true;
        }

        return TryComputePartModel(camera, out modelEgo);
    }

    private bool TryComputePartModel(Camera camera, out float4x4 model)
    {
        model = float4x4.Identity;

        // A live edit of the anchor (Configure panel) must take effect: drop a stale tracked
        // part when any target id changed since it was cached.
        if (_anchoredPart != null && (
                !string.Equals(_anchoredForVehicleId, _settings.TargetVehicleId, StringComparison.Ordinal) ||
                !string.Equals(_anchoredForPartId, _settings.TargetPartId, StringComparison.Ordinal) ||
                _anchoredForPartIndex != _settings.TargetPartIndex ||
                !string.Equals(_anchoredForSubPartId, _settings.TargetSubPartId, StringComparison.Ordinal)))
        {
            _anchoredPart = null;
        }

        // Follow a specifically-targeted part by object identity so the anchor tracks it
        // when its vessel decouples/docks (KSA moves the same Part into the new vehicle).
        // The current owning vehicle (found by the search) drives the transform below, so a
        // decoupled part is placed in its new vessel's frame automatically.
        if (_anchoredPart != null && !string.IsNullOrEmpty(_settings.TargetPartId))
        {
            Vehicle? owner = VehicleLookup.FindContaining(_anchoredPart);
            if (owner != null)
            {
                return ComputePartTransform(camera, owner, _anchoredPart, out model);
            }

            // The tracked part is gone from every vehicle (destroyed) — drop it, re-resolve.
            _anchoredPart = null;
        }

        Vehicle? vehicle = VehicleLookup.Resolve(_settings.TargetVehicleId);
        if (vehicle == null) return false;

        Part? part = ResolvePart(vehicle);
        if (part == null) return false;

        // Cache for follow-tracking only when a specific part was targeted; the empty-target
        // "first part" default keeps re-resolving so it stays with the controlled/target
        // vehicle rather than chasing a decoupled chunk.
        if (!string.IsNullOrEmpty(_settings.TargetPartId))
        {
            _anchoredPart = part;
            _anchoredForVehicleId = _settings.TargetVehicleId;
            _anchoredForPartId = _settings.TargetPartId;
            _anchoredForPartIndex = _settings.TargetPartIndex;
            _anchoredForSubPartId = _settings.TargetSubPartId;
        }

        return ComputePartTransform(camera, vehicle, part, out model);
    }

    private bool ComputePartTransform(Camera camera, Vehicle vehicle, Part part, out float4x4 model)
    {
        // Fitted to a purrTTY screen: re-seat on it every frame, so the panel follows the part's
        // scale (vehicle editor) and keeps the screen's orientation (top = the red marker).
        if (_settings.FitScreen && TerminalScreen.IsScreen(part))
        {
            TerminalScreen.Fit(_settings, part);
        }

        // Pull the part's ego-space rotation + position separately rather than its
        // combined MatrixAsmb2Ego: the combined matrix bakes in the part's own scale,
        // which we exclude so Width/Height are the sole size source. The transform flows
        // through whichever vehicle currently owns the part.
        double4x4 vehMat    = vehicle.GetMatrixAsmb2Ego(camera);
        double3   partPos   = part.PositionEgo(in vehMat);
        doubleQuat partRotD = part.Asmb2Ego(vehicle.Asmb2Ego);

        float4x4 partRotMat   = float4x4.CreateFromQuaternion(floatQuat.Pack(in partRotD));
        float4x4 partTransMat = float4x4.CreateTranslation(float3.Pack(in partPos));
        // Row-vector convention (mvp = model * viewProjection): rotate first, then
        // translate — places verts at the part's origin in ego space.
        float4x4 partEgo = partRotMat * partTransMat;

        const float deg2rad = MathF.PI / 180f;
        float4x4 userRot = float4x4.CreateRotationX(_settings.PartRotationX * deg2rad)
                         * float4x4.CreateRotationY(_settings.PartRotationY * deg2rad)
                         * float4x4.CreateRotationZ(_settings.PartRotationZ * deg2rad);
        float4x4 userTrans = float4x4.CreateTranslation(
            new float3(_settings.PartOffsetX, _settings.PartOffsetY, _settings.PartOffsetZ));
        float4x4 scaleMat = float4x4.CreateScale(_settings.PartWidthMeters, _settings.PartHeightMeters, 1f);

        // v_local → scale → userRot → userTrans → partEgo → ego
        model = scaleMat * userRot * userTrans * partEgo;
        return true;
    }

    private bool TryComputeBillboardModel(out float4x4 model, out bool useNoDepth)
    {
        // View space: the camera sits at the origin looking down its forward axis.
        // Place the quad `distance` in front (offset in screen X/Y), so mvp =
        // model * projection (skip view) keeps it pinned in the camera's frame.
        //
        // NOTE: the forward-axis sign (-distance) is the single most likely first-run
        // surprise — if the panel renders behind the camera, flip the sign.
        float4x4 scaleMat = float4x4.CreateScale(_settings.BillboardWidthMeters, _settings.BillboardHeightMeters, 1f);

        // User rotation about the panel's own centre (degrees), applied before it is
        // pushed to `distance` so the panel pivots in place — projection then renders
        // the tilt as perspective distortion. Mirrors the part-mode user rotation.
        const float deg2rad = MathF.PI / 180f;
        float4x4 userRot = float4x4.CreateRotationX(_settings.BillboardRotationX * deg2rad)
                         * float4x4.CreateRotationY(_settings.BillboardRotationY * deg2rad)
                         * float4x4.CreateRotationZ(_settings.BillboardRotationZ * deg2rad);

        float4x4 placeMat = float4x4.CreateTranslation(
            new float3(_settings.BillboardOffsetX, _settings.BillboardOffsetY, -_settings.BillboardDistance));

        // v_local → scale → userRot (about centre) → place (offset + forward distance).
        model = scaleMat * userRot * placeMat;
        useNoDepth = _settings.BillboardAlwaysOnTop;
        return true;
    }

    private Part? ResolvePart(Vehicle vehicle)
    {
        Part? topLevel = ResolveTopLevelPart(vehicle);
        if (topLevel == null)
        {
            return null;
        }

        // A selected sub-part anchors to it instead of the whole part.
        return VehicleLookup.FindSubPart(topLevel, _settings.TargetSubPartId) ?? topLevel;
    }

    private Part? ResolveTopLevelPart(Vehicle vehicle)
    {
        if (VehicleLookup.FindPart(vehicle, _settings.TargetPartId, _settings.TargetPartIndex) is { } targeted)
        {
            return targeted;
        }

        // Fallback: the first top-level part so the quad is visible before a pick.
        foreach (Part p in vehicle.Parts.Parts)
        {
            return p;
        }

        return null;
    }

    private static double3 ToDouble3(float3 v) => new double3(v.X, v.Y, v.Z);
}
