using System.Numerics;
using System.Runtime.InteropServices;
using Brutal.Numerics;
using Core;
using KSA;
using KSA.Rendering.Lighting;
using SkyFawkes.Geometry;
using SkyFawkes.Gpu;

namespace SkyFawkes.Rendering;

/// <summary>The light the plasma casts: two point lights a craft, or in a cabin seen from its seat one at each window.</summary>
internal sealed partial class PlasmaRenderer
{
    // Two unshadowed point lights per glowing vehicle. KSA's punctual lights give an irradiance of
    // intensity / distance^2 inside their range (Lighting/PunctualLighting.glsl), so a glowing region of radiance L
    // and radius R is a light of intensity about L * R^2 times a view factor. The gains are deliberately low: the
    // lights have no shadows, so they also reach surfaces the hull would really shade.

    /// <summary>Light range in body radii.</summary>
    private const float LightRangeRadii = 5f;

    private const float MinLightRadius = 0.5f;

    /// <summary>The shock light stands at least this many reference radii ahead of the nose, so it washes over the
    /// windward side instead of burning a spot into it.</summary>
    private const float ShockLightLeadRadii = 0.75f;

    /// <summary>The wake light sits this many major radii behind the craft's back.</summary>
    private const float WakeLightTrailRadii = 1.5f;

    /// <summary>Light intensity per unit of radiance and square metre of body cross-section radius squared.</summary>
    private const float LightAreaGain = 0.5f;

    // From the seat (the view from inside a vehicle, IVA) the cabin is lit by what its windows show: one light just
    // outside each window, in the glowing gas there, in place of the vehicle's two lights, which stand ahead of its
    // nose and behind its tail and would light the cabin through its walls. A window of radius r showing gas of
    // radiance L is a light of intensity about L * r^2 (as above); the gas there is the wake's.

    /// <summary>The most windows lit at once: the nearest to the seat. The game's ray tracer takes 14 lights in all,
    /// the cabin's own lamps among them.</summary>
    private const int MaxWindowLights = 4;

    /// <summary>Windows further from the seat than this (m) light another part of the vehicle, not this cabin.</summary>
    private const float WindowReachMetres = 8f;

    // A window's light stands one window radius r outside the middle of the glass, along its normal. A point light
    // of intensity pi L r^2 there gives the window's own irradiance both at the glass (pi L, all of the sky outside)
    // and far from it (pi L r^2 / d^2), and within 40% of a disc's in between; and it is outside the hull, so in the
    // ray tracer its light comes in through the opening only.

    /// <summary>The least distance (m) a window's light stands outside the glass, for a small window.</summary>
    private const float WindowLightLeastOut = 0.1f;

    /// <summary>A window's light per unit of radiance and square metre of window radius squared: pi, the physical
    /// value. A window of radius r showing radiance L puts an irradiance of L * pi * r^2 / d^2 on a surface d away
    /// that faces it, and the game's lights give intensity / d^2 (Lighting/PunctualLighting.glsl), so the light's
    /// intensity is L * pi * r^2.</summary>
    private const float WindowLightGain = MathF.PI;

    /// <summary>The lights' range from a window, in multiples of its distance from the seat, and at least
    /// <see cref="WindowLightMinRange"/> m: far enough to reach across the cabin.</summary>
    private const float WindowLightRangeScale = 3f;

    private const float WindowLightMinRange = 3f;

    /// <summary>A window's light flickers this many times as deep as the vehicle's lights: a window shows a small
    /// patch of the gas close by, which swings more than the whole glow does. From the seat of the test capsule
    /// (IVA scene, 30 frames a second) the window itself swings 15% either way (standard deviation); this gives the
    /// light the same.</summary>
    private const float WindowFlickerScale = 2f;

    /// <summary>The surges' share of a window light's flicker (<see cref="Physics.LightFlicker"/>): less than the
    /// vehicle's lights, as the patch of gas a window shows changes from one frame to the next (from the seat, at 30
    /// frames a second, the window's light changes by a quarter between frames on average).</summary>
    private const float WindowSurgeShare = 0.5f;

    /// <summary>
    /// The range given to a window light in the ray tracer's list (m). Its direct light ignores range, but in
    /// reflections (what the cabin's glass shows of the cabin) it adds a glow to every surface within range of a
    /// light, there to stand in for bounced light; with the cabin in range that glow outshone the plasma behind the
    /// glass. This keeps it outside the hull.
    /// </summary>
    private const float WindowLightRayTracedRange = 0.3f;

    /// <summary>
    /// The ray tracer's window lights against the frame's. Its lights have no fall-off, so without shadows each
    /// lights every surface that faces it as brightly as the seat; the ray-traced cabin also adds a bounce of the
    /// light, and its glass shows the plasma at half the brightness. This makes the light the windows add to the
    /// cabin, over the window's own brightness (both linear, from the seat of the test capsule, the median of six
    /// moments), what it is without ray tracing: 0.12.
    /// </summary>
    private const float WindowLightRayTracedGain = 0.25f;

    internal struct WindowSpot
    {
        /// <summary>The middle of the glass, ego frame (m from the camera).</summary>
        public double3 Ego;

        /// <summary>Unit normal of the glass pointing out of the cabin (away from the camera).</summary>
        public double3 Out;

        public double Distance;
        public float RadiusSquared;

        /// <summary>Which window of the vehicle this is (its own flicker).</summary>
        public int Index;

        /// <summary>The light's intensity this frame, in the game's units for its frame lights.</summary>
        public float Intensity;
    }

    private readonly WindowSpot[] _windows = new WindowSpot[MaxWindowLights];
    private readonly WindowSpot[] _windowsShown = new WindowSpot[MaxWindowLights];
    private int _windowsShownCount;

    /// <summary>The windows lit in the last frame that lit any, nearest the camera first.</summary>
    internal ReadOnlySpan<WindowSpot> WindowsShown => _windowsShown.AsSpan(0, _windowsShownCount);

    /// <summary>The windows of each glass mesh seen from inside so far (<see cref="WindowShapes"/>), worked out once
    /// per mesh, the first time its vehicle glows around the camera.</summary>
    private readonly Dictionary<MeshReference, WindowShape[]> _windowShapes = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// Called from a prefix on <c>Program.UpdateRenderingResources(int)</c> (after the game clears its lights and
    /// before it writes them). Adds one point light per queued item with a positive intensity to every plasma view.
    /// A failure disables lights only.
    /// </summary>
    public void SubmitLights()
    {
        if (_disposed || _failed || _lightsFailed || _items.Count == 0)
        {
            return;
        }

        try
        {
            SubmitLightsCore();
        }
        catch (Exception ex)
        {
            _lightsFailed = true;
            Report("light submission", ex);
        }
    }

    private void SubmitLightsCore()
    {
        bool any = false;
        foreach (ref readonly PlasmaDrawItem item in CollectionsMarshal.AsSpan(_items))
        {
            if (item.LightIntensity > 0f)
            {
                any = true;
                break;
            }
        }

        if (!any || Program.LightSystem is not { } lights)
        {
            return;
        }

        Span<PlasmaDrawItem> items = CollectionsMarshal.AsSpan(_items);
        foreach (IViewport viewport in ViewportRegistry.Views)
        {
            if (!IsPlasmaView(viewport) || viewport.LightMode == ViewportLightMode.None)
            {
                continue;
            }

            Camera camera = viewport.GetCamera();
            // From the seat, the vehicle the camera sits in lights its cabin through its windows instead.
            Vehicle? inside = viewport.IsMain() && viewport.RendersInterior() ? camera.Following as Vehicle : null;
            for (int i = 0; i < items.Length; i++)
            {
                ref readonly PlasmaDrawItem item = ref items[i];
                if (!(item.LightIntensity > 0f) || !float.IsFinite(item.LightIntensity)
                    || item.Vehicle is not { IsDisposed: false } vehicle)
                {
                    continue;
                }

                ref readonly PlasmaFrame frame = ref item.Frame;
                float shockPeak = Peak(frame.ShockRadiance);
                if (!(shockPeak > 0f))
                {
                    continue;
                }

                Vector3 flow = FlowOrDefault(frame.FlowDirection);
                double4x4 asmb2Ego = vehicle.GetMatrixAsmb2Ego(camera);
                float reference = MathF.Max(MinLightRadius, NonNegative(frame.BodyRadius));
                float major = MathF.Max(MinLightRadius, NonNegative(frame.MajorRadius));
                float wakeColorPeak = Peak(frame.WakeRadiance);
                float wakePeak = wakeColorPeak * NonNegative(frame.TrailBrightness);

                if (ReferenceEquals(vehicle, inside))
                {
                    // The windows show the edge of the shock layer and the wake beside it: half of each colour.
                    Vector3 windowColor = wakeColorPeak > 0f ? item.LightColor + frame.WakeRadiance / wakeColorPeak : item.LightColor;
                    AddWindowLights(lights, viewport, vehicle, in item, in asmb2Ego, windowColor / MathF.Max(Peak(windowColor), 1e-6f),
                        item.LightIntensity * (wakePeak / shockPeak));
                    continue;
                }

                // Shock layer: ahead of the nose, in the shock colour.
                float lead = NonNegative(frame.FrontExtent) + MathF.Max(NonNegative(frame.Standoff), ShockLightLeadRadii * reference);
                AddLight(lights, viewport, in asmb2Ego, item.Centre - flow * lead, LightRangeRadii * reference,
                    item.LightColor, item.LightIntensity * item.ShockLightFactor * LightAreaGain * reference * reference);

                // Wake: behind the body at the neck, in the wake colour, scaled by the wake's radiance as drawn.
                if (wakePeak > 0f && frame.TrailLength > 0f)
                {
                    float trail = frame.BackExtent + MathF.Min(WakeLightTrailRadii * major, NonNegative(frame.TrailLength));
                    AddLight(lights, viewport, in asmb2Ego, item.Centre + flow * trail, LightRangeRadii * major,
                        frame.WakeRadiance / wakeColorPeak,
                        item.LightIntensity * (wakePeak / shockPeak) * item.WakeLightFactor * LightAreaGain * major * major);
                }
            }
        }
    }

    /// <summary>
    /// The cabin lights of the vehicle the camera sits in, seen from its seat: one just outside each of the nearest
    /// windows (the windows of the vehicle's window glass, <c>PartModelGlassModule</c>, <see cref="WindowShapes"/>),
    /// in the colour the windows show, each flickering on its own. With the game's ray tracing of the cabin on, the
    /// cabin's surfaces take their direct light only from the ray tracer's own list
    /// (<c>LightModule.PointLightsRayTrace</c>, as the cabin's lamps do), so the lights go there as well; that list has
    /// no fall-off with distance and no 1/pi, so its intensity is the window's irradiance at the seat over pi. Neither
    /// kind casts shadows (a shadowed light in the ray tracer costs too much, below): standing outside the glass, a
    /// light still lights only what faces the window, and the walls around it, which face the other way, stay dark.
    /// </summary>
    /// <param name="windowColor">The colour the windows show, max-normalised.</param>
    /// <param name="radianceLevel">The light level of the gas the windows show (the wake's, as drawn).</param>
    private void AddWindowLights(ILightSystem lights, IViewport viewport, Vehicle vehicle, in PlasmaDrawItem item, in double4x4 asmb2Ego,
        Vector3 windowColor, float radianceLevel)
    {
        if (!(radianceLevel > 0f) || !float.IsFinite(radianceLevel))
        {
            return;
        }

        int count = GatherWindows(vehicle, in asmb2Ego);
        bool rayTraced = Program.Instance is { IsRaytracingActive: true } && GameSettings.Current.Graphics.IVARayTracing
            && viewport.HasAll(ViewportOptionFlags.UseRaytracing);
        uint seed = unchecked((uint)item.Frame.Seed);
        var color = new float3(NonNegative(windowColor.X), NonNegative(windowColor.Y), NonNegative(windowColor.Z));
        float depth = item.LightFlickerDepth * WindowFlickerScale;
        for (int k = 0; k < count; k++)
        {
            ref readonly WindowSpot window = ref _windows[k];
            double radius = Math.Sqrt(window.RadiusSquared);
            double3 position = window.Ego + window.Out * Math.Max(radius, WindowLightLeastOut);
            float factor = Physics.LightFlicker.Factor(item.Frame.Phase, seed, Physics.LightFlicker.WakeLight + 1 + window.Index, depth,
                WindowSurgeShare);
            float intensity = radianceLevel * factor * WindowLightGain * window.RadiusSquared;
            float range = MathF.Max(WindowLightMinRange, WindowLightRangeScale * (float)(window.Distance + radius));
            _windowsShown[k] = window with { Intensity = intensity };
            if (!IsFinite(position) || !float.IsFinite(intensity) || !(intensity > 0f))
            {
                continue;
            }

            lights.CreateLightInstance(Light.CreatePointLight(position, range, color, intensity), viewport);
            if (rayTraced)
            {
                // The ray tracer's light does not fall off: give it the window's irradiance at the seat, a disc's
                // (pi L r^2 / (r^2 + d^2)), over pi as its shading has no 1/pi. No shadows: each shadowed light cost
                // 7 ms a frame at 5120 x 2104 (two: 38.0 to 52.6 ms), against 0.3 ms for both without.
                double seat = window.RadiusSquared + window.Distance * window.Distance;
                LightModule.PointLightsRayTrace.Add(Light.CreatePointLight(position, WindowLightRayTracedRange, color,
                    (float)(WindowLightRayTracedGain * intensity / (Math.PI * seat))));
            }
        }

        _windowsShownCount = count;
        _windowLightsThisFrame += count;
        _windowLightsRayTraced |= rayTraced && count > 0;
    }

    /// <summary>Fills <see cref="_windows"/> with the vehicle's windows nearest the camera (at the origin of the ego
    /// frame), nearest first; returns how many.</summary>
    private int GatherWindows(Vehicle vehicle, in double4x4 asmb2Ego)
    {
        Span<PartModelGlassModule> glass = vehicle.Parts.Modules.Get<PartModelGlassModule>();
        int count = 0, index = 0;
        for (int i = 0; i < glass.Length; i++)
        {
            PartModelGlassModule module = glass[i];
            if (module?.Parent is not { } part || module.PartModelGlass?.Template?.Mesh?.Value is not { } mesh)
            {
                continue;
            }

            WindowShape[] shapes = WindowShapesOf(mesh);
            for (int w = 0; w < shapes.Length; w++, index++)
            {
                ref readonly WindowShape shape = ref shapes[w];
                Vector3 c = shape.Center, n = shape.Normal;
                double3 ego = TransformPoint(part.PositionVehicleAsmbOffset(new double3(c.X, c.Y, c.Z)), in asmb2Ego);
                double3 tip = TransformPoint(part.PositionVehicleAsmbOffset(new double3(c.X + n.X, c.Y + n.Y, c.Z + n.Z)), in asmb2Ego);
                double3 normal = tip - ego;
                double distance = ego.Length(), normalLength = normal.Length();
                if (!IsFinite(ego) || !IsFinite(normal) || !(distance > 1e-3) || !(distance < WindowReachMetres))
                {
                    continue;
                }

                // A window of unknown normal faces the camera. Out of the cabin is away from the camera, which sits in it.
                normal = normalLength > 1e-9 ? normal / normalLength : ego / distance;
                if (double3.Dot(normal, ego) < 0.0)
                {
                    normal = -normal;
                }

                // Insert by distance, keeping the nearest MaxWindowLights.
                int at = count;
                while (at > 0 && _windows[at - 1].Distance > distance)
                {
                    at--;
                }

                if (at >= MaxWindowLights)
                {
                    continue;
                }

                for (int k = Math.Min(count, MaxWindowLights - 1); k > at; k--)
                {
                    _windows[k] = _windows[k - 1];
                }

                _windows[at] = new WindowSpot { Ego = ego, Out = normal, Distance = distance, RadiusSquared = shape.RadiusSquared, Index = index };
                count = Math.Min(count + 1, MaxWindowLights);
            }
        }

        return count;
    }

    /// <summary>The windows of a glass mesh, from its triangles as the game keeps them on the CPU
    /// (<c>MeshReference.PositionsCompare</c>, three positions per triangle). Without them, the mesh's bounds stand in:
    /// one window there, facing the camera, of half the bound's square radius.</summary>
    private WindowShape[] WindowShapesOf(MeshReference mesh)
    {
        if (_windowShapes.TryGetValue(mesh, out WindowShape[]? known))
        {
            return known;
        }

        var triangles = new List<Vector3>();
        if (mesh.PositionsCompare is { } primitives)
        {
            foreach (double3[]? primitive in primitives)
            {
                if (primitive is null)
                {
                    continue;
                }

                foreach (double3 p in primitive)
                {
                    triangles.Add(new Vector3((float)p.X, (float)p.Y, (float)p.Z));
                }

                // A primitive's leftover corners would join its triangles to the next primitive's.
                triangles.RemoveRange(triangles.Count - primitive.Length % 3, primitive.Length % 3);
            }
        }

        WindowShape[] shapes = WindowShapes.Find(CollectionsMarshal.AsSpan(triangles));
        if (shapes.Length == 0 && double.IsFinite(mesh.BoundsRadius) && mesh.BoundsRadius > 0.0)
        {
            var c = new Vector3((float)mesh.BoundsCenter.X, (float)mesh.BoundsCenter.Y, (float)mesh.BoundsCenter.Z);
            // No normal is known: the light then stands on the line from the camera through the middle (the zero
            // normal is replaced below), which is where the seat sees the glass.
            shapes = [new WindowShape(c, Vector3.Zero, 0.5f * (float)(mesh.BoundsRadius * mesh.BoundsRadius), 0f)];
        }

        _windowShapes[mesh] = shapes;
        return shapes;
    }

    private static void AddLight(ILightSystem lights, IViewport viewport, in double4x4 asmb2Ego, Vector3 positionAsmb, float range,
        Vector3 color, float intensity)
    {
        double3 positionEgo = TransformPoint(positionAsmb, in asmb2Ego);
        if (!IsFinite(positionEgo) || !float.IsFinite(range) || !(range > 0f) || !float.IsFinite(intensity) || !(intensity > 0f))
        {
            return;
        }

        var lightColor = new float3(NonNegative(color.X), NonNegative(color.Y), NonNegative(color.Z));
        lights.CreateLightInstance(Light.CreatePointLight(positionEgo, range, lightColor, intensity), viewport);
    }
}
