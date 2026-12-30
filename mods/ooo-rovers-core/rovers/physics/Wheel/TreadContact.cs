using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace MeowSci.OutOfOptions.Rovers.Physics;

/// <summary>
/// One wheel pressing into soil: Bekker-Wong pressure, shear by hardening plasticity on Janosi's curve, grousers, side
/// bulldozing and digging
/// (docs/rovers/physics.md, "Soil"). Allocates nothing, throws nothing, gives the same bits for the same input.
/// </summary>
public static class TreadContact
{
    private const int Slices = 3;
    private const int Angles = 13;
    private const int Intervals = Angles - 1;
    private const float AngleStep = 13f * MathF.PI / 180f;   // nodes from -78 to +78 degrees

    private const float CohesionRamp = 100f;       // Pa: cohesion only acts where the soil still touches the tread
    // The side the tread leaves unloads within a tenth of the contact length, the side it rolls onto turns back to fresh
    // soil over a whole one. At a quarter, a wheel rocking in its pit took up to 2.7 J from the turn.
    private const float UnloadLength = 0.1f;
    private const float FreshLength = 1f;
    private const float TravelLimit = 1.5f;
    private const float MinContactShare = 0.05f;   // of the radius, so relaxation never divides by a zero contact
    private const float DigPressure = 20_000f, DigLimit = 0.3f;
    private const float StiffnessTime = 0.5f;      // s: the shear stiffness follows the strength this slowly at rest
    // Elastic stiffness over Janosi's initial slope: unloading and small swings are twice as stiff as fresh soil
    // loads. At 1 a wheel that slid sideways on firm ground sprang back and swung at 0.2 m/s for over 2 s.
    private const float ElasticRatio = 2f;
    private const float DampingTime = 0.1f;        // s: damping of swings at rest, k times this
    private const float DampingSpeed = 0.05f;      // m/s: slip at which that damping has faded to 1/e
    private const float YieldTolerance = 1e-6f;
    // Unload shares behind less ahead over which the rut is read from one edge only (rolling gives 1); and the sum of the
    // shares over which a rut fades in from nothing (fresh soil gives 0).
    private const float EntryBlend = 0.5f, RutFadeIn = 0.1f;    // relative: shares this close to the yield are held elastically
    private const float TopBlend = 0.002f;         // m over which the trailing side turns from the rut's top to its own
    private const float PitRadius = 1f;            // of the wheel radius: the pit's rim around its deepest point

    // Tables as constant data (no static constructor), so optimised code reads them without class-init checks.
    private static ReadOnlySpan<float> NodeCos =>   // cos and sin of -78, -65, ... 78 degrees
    [
        0.207911691f, 0.422618262f, 0.615661475f, 0.777145961f, 0.898794046f, 0.974370065f, 1f,
        0.974370065f, 0.898794046f, 0.777145961f, 0.615661475f, 0.422618262f, 0.207911691f,
    ];
    private static ReadOnlySpan<float> NodeSin =>
    [
        -0.978147601f, -0.906307787f, -0.788010754f, -0.629320391f, -0.438371147f, -0.224951054f, 0f,
        0.224951054f, 0.438371147f, 0.629320391f, 0.788010754f, 0.906307787f, 0.978147601f,
    ];
    private static ReadOnlySpan<float> SliceOffset => [-0.36f, 0f, 0.36f];
    private static ReadOnlySpan<float> SliceWeight => [0.3f, 0.4f, 0.3f];
    private const float BulgePerRadius = 0.0064281443f;   // 1 - cos(6.5 deg): the arc beyond its chord, mid-interval

    private const float OneMinusCosStep = 0.025640303f;   // 1 - cos(13 deg)

    // Two-point Gauss-Legendre on [0, 1] on each piece of a wet run: pieces end at every kink, so what lies between is
    // smooth, and two points are exact up to cubics.
    private static ReadOnlySpan<float> GaussPoint => [0.21132487f, 0.78867513f];
    private static ReadOnlySpan<float> GaussWeight => [0.5f, 0.5f];

    /// <summary>The wheel's fan of directions: down toward the soil, forward along the tread at the bottom.</summary>
    private readonly struct Fan(Vector3 down, Vector3 forward, Vector3 axle)
    {
        public readonly Vector3 Down = down, Forward = forward, Axle = axle;

        public Vector3 Dir(float cos, float sin) => cos * Down + sin * Forward;
    }

    [InlineArray(Angles)] private struct VectorsOfAngles { private Vector3 _e; }
    [InlineArray(Slices * Angles)] private struct FloatsOfNodes { private float _e; }
    [InlineArray(Slices * Angles)] private struct VectorsOfNodes { private Vector3 _e; }
    [InlineArray(Slices * Intervals)] private struct FloatsOfIntervals { private float _e; }
    [InlineArray(Slices)] private struct ContactsOfSlices { private SliceContact _e; }
    [InlineArray(Slices)] private struct FloatsOfSlices { private float _e; }
    [InlineArray(Slices)] private struct PointsOfSlices { private Vector2 _e; }
    [InlineArray(Slices)] private struct BoolsOfSlices { private bool _e; }
    [InlineArray(Angles)] private struct BoolsOfAngles { private bool _e; }
    [InlineArray(Slices * Angles)] private struct BoolsOfNodes { private bool _e; }
    [InlineArray(MaxCuts)] private struct Cuts { private float _e; }

    /// <summary>Scratch of one call, on the stack.</summary>
    private struct Buffers
    {
        public VectorsOfAngles Dirs, GridDirs;
        public FloatsOfNodes Overlap;
        public VectorsOfNodes Normals;
        public FloatsOfIntervals WetStart, WetEnd, Bulge;
        public ContactsOfSlices Slices;
        public FloatsOfSlices Memory;
        public PointsOfSlices ExitMap;
        public BoolsOfSlices CanPress;
        public BoolsOfNodes Sampled;
    }

    /// <summary>Where one slice touches: wet parts per interval, edges and deepest point as fractional node index.</summary>
    private struct SliceContact
    {
        public int WetCount;
        public float Low, High, Deepest, DeepestAt;
    }

    /// <summary>What every integration point needs besides its slice.</summary>
    private readonly struct PointRules
    {
        /// <summary>Share of each side (behind, ahead of the deepest point) on the unloading line.</summary>
        public readonly float Behind, Ahead, Cohesion, TanPhi, GrouserHalf;

        public PointRules(in ShearState state, PressureTable table)
        {
            Behind = state.UnloadBehind;
            Ahead = state.UnloadAhead;
            Cohesion = table.Cohesion;
            TanPhi = table.TanPhi;
            GrouserHalf = 0.5f * table.GrouserHeight;
        }
    }

    /// <summary>Running sums of pass 2. Torques are kept as weighted direction sums and crossed once at the end.</summary>
    private struct Sums
    {
        public Vector3 Normal, CentreSum, PressureMoment, SideMoment, StiffX, StiffY, StiffZ;
        // Shear strength s of the elements: sum s, sum s tangent, and the moments sum s rS, sum s y dir, sum s rS tangent.
        public Vector3 StrengthTangent, StrengthDirMoment, StrengthTangentMoment;
        public float PressureArea, WetArea, Strength, StrengthAxleMoment;
    }

    /// <summary>
    /// Forces of the soil on the wheel. With <paramref name="dt"/> above 0 the tread's state is advanced by dt first
    /// (shear implicitly) and ruts are pressed; with 0 the state is only read, for solvers that advance it themselves.
    /// Positions are in the frame of <paramref name="ground"/>; <paramref name="axle"/> is a unit vector.
    /// </summary>
    [SkipLocalsInit]
    public static void Evaluate(WheelSpec wheel, SoilDef soil, PressureTable table, GroundPatch ground, RutField? ruts,
        Vector3 hub, Vector3 axle, Vector3 hubVelocity, Vector3 wheelOmega, float gravity, float dt,
        ref ShearState state, out TreadResult result, float lateralGrip = 1, float lateralResponse = 1)
    {
        result = default;
        float radius = wheel.Radius;
        Vector3 up = ground.Up;

        // The fan of elements hangs around "down": against the ground normal, in the wheel's plane.
        ground.Sample(hub, out Vector3 groundNormal);
        Vector3 down = Vector3.Dot(groundNormal, axle) * axle - groundNormal;
        float downLength = down.Length();
        if (!(downLength > 1e-3f))
        {
            down = Vector3.Dot(up, axle) * axle - up;
            downLength = down.Length();
        }
        if (!(downLength > 1e-3f))
        {
            // Axle along the normal: the wheel lies on its side and its tread cannot reach the soil.
            NoContact(ref state, ground, wheel, groundNormal, dt, hub, ref result);
            return;
        }
        down /= downLength;
        var fan = new Fan(down, Vector3.Cross(axle, down), axle);

        float dig = state.Dig;
        // The pit lies in the ground, in grid units here: q = (distance / pit radius)^2.
        var pit = new Pit(dig, (state.PitCentre - ground.MapOrigin) / ground.Spacing,
            ground.Spacing * ground.Spacing / (PitRadius * PitRadius * radius * radius), 1 / ground.Spacing);
        // The side slices reach 0.36 of the width out along the axle.
        float highest = ground.HighestNear(hub, radius + SliceOffset[2] * wheel.Width);
        // Clear of the highest ground by more than the lowest slice's reach (with 0.1 mm to spare for rounding): no node
        // could be near it, so the fan below would find nothing. Wheels in the air stop here.
        float lowestSlice = ground.HeightOf(hub) - MathF.Abs(SliceOffset[2] * wheel.Width * Vector3.Dot(axle, up));
        if (lowestSlice > highest + radius * (1 + BulgePerRadius) + 1e-4f)
        {
            NoContact(ref state, ground, wheel, groundNormal, dt, hub, ref result);
            return;
        }

        // Fixed buffers rather than stackalloc: a method with stackalloc is compiled once without profile-guided
        // inlining, which made this step several times slower.
        Unsafe.SkipInit(out Buffers buffers);   // every element is written before it is read
        Span<Vector3> dirs = buffers.Dirs;
        Span<Vector3> gridDirs = buffers.GridDirs;
        // Directions to grid units are linear, so down and forward are turned once and every node is mixed from them.
        Vector3 gridDown = ground.DirectionToGrid(fan.Down), gridForward = ground.DirectionToGrid(fan.Forward);
        for (int k = 0; k < Angles; k++)
        {
            dirs[k] = fan.Dir(NodeCos[k], NodeSin[k]);
            gridDirs[k] = NodeCos[k] * gridDown + NodeSin[k] * gridForward;
        }
        Span<float> overlap = buffers.Overlap;
        Span<Vector3> normals = buffers.Normals;
        Span<float> wetStart = buffers.WetStart;
        Span<float> wetEnd = buffers.WetEnd;
        Span<float> bulge = buffers.Bulge;
        Span<SliceContact> slices = buffers.Slices;
        Span<bool> sampled = buffers.Sampled;
        float contactLength = 0, deepestOverall = 0;
        bool touching = false;
        for (int s = 0; s < Slices; s++)
        {
            float r = SliceRadius(wheel, s);
            Vector3 slicePoint = hub + SliceOffset[s] * wheel.Width * axle;
            Span<float> sliceOverlap = overlap.Slice(s * Angles, Angles);
            Span<Vector3> sliceNormals = normals.Slice(s * Angles, Angles);
            Span<bool> sliceSampled = sampled.Slice(s * Angles, Angles);
            SampleSlice(ground, gridDirs, slicePoint, r, highest, in pit, sliceOverlap, sliceNormals, sliceSampled);
            slices[s] = FindWet(dirs, r, sliceOverlap, sliceNormals, sliceSampled, wetStart.Slice(s * Intervals, Intervals),
                wetEnd.Slice(s * Intervals, Intervals), bulge.Slice(s * Intervals, Intervals));
            if (slices[s].WetCount == 0) continue;
            touching = true;
            contactLength = MathF.Max(contactLength, r * AngleStep * (slices[s].High - slices[s].Low));
            deepestOverall = MathF.Max(deepestOverall, slices[s].Deepest);
        }

        if (!touching)
        {
            NoContact(ref state, ground, wheel, groundNormal, dt, hub, ref result);
            return;
        }

        // Read the entry cell, omitting the exit cell from each lookup. Blend both directions when the shares are close.
        // Only write the exit cell when one direction is established and the entry and exit lie in distinct cells.
        // Otherwise a rocking wheel can stamp both edges and repeatedly sink into its own rut.
        Span<float> memory = buffers.Memory;
        Span<Vector2> exitMap = buffers.ExitMap;
        Span<bool> canPress = buffers.CanPress;
        float sigma = state.UnloadBehind - state.UnloadAhead;
        float highShare = Math.Clamp(0.5f + sigma * (0.5f / EntryBlend), 0, 1);
        float rutShare = MathF.Min(1, (state.UnloadBehind + state.UnloadAhead) * (1 / RutFadeIn));
        bool hasExit = MathF.Abs(sigma) >= EntryBlend;
        for (int s = 0; s < Slices; s++)
        {
            memory[s] = 0;
            canPress[s] = false;
            exitMap[s] = default;
            if (ruts is null || !(rutShare > 0) || slices[s].WetCount == 0) continue;
            float r = SliceRadius(wheel, s);
            Vector3 slicePoint = hub + SliceOffset[s] * wheel.Width * axle;
            Vector2 highMap = ground.MapPoint(slicePoint + r * DirAt(slices[s].High, in fan));
            Vector2 lowMap = ground.MapPoint(slicePoint + r * DirAt(slices[s].Low, in fan));
            bool sameCell = false;
            float fromHigh = highShare > 0 ? ruts.Blended(highMap, lowMap, out sameCell) : 0;
            float fromLow = highShare < 1 ? ruts.Blended(lowMap, highMap, out sameCell) : 0;
            memory[s] = rutShare * (fromLow + (fromHigh - fromLow) * highShare);
            exitMap[s] = sigma >= 0 ? lowMap : highMap;
            canPress[s] = hasExit && !sameCell;
        }

        Vector3 contactArm = table.ShearRadius * down;
        Vector3 treadVelocity = Vector3.Cross(wheelOmega, contactArm);
        float rollingSpeed = MathF.Abs(Vector3.Dot(wheelOmega, axle)) * table.ShearRadius;
        float relaxLength = MathF.Max(contactLength, MinContactShare * radius);
        var rules = new PointRules(in state, table);

        // Pass 2: pressure and shear over every wet run of every slice.
        var sums = new Sums();
        for (int s = 0; s < Slices; s++)
        {
            if (slices[s].WetCount == 0) continue;
            IntegrateSlice(table, in fan, in rules, in slices[s], SliceRadius(wheel, s), SliceOffset[s] * wheel.Width,
                SliceWeight[s] * wheel.Width, memory[s], overlap.Slice(s * Angles, Angles), normals.Slice(s * Angles, Angles),
                wetStart.Slice(s * Intervals, Intervals), wetEnd.Slice(s * Intervals, Intervals),
                bulge.Slice(s * Intervals, Intervals), ref sums);
        }

        // Normal stress is radial, so its torque about the hub comes only from the side slices' offset along the axle.
        Vector3 torque = Vector3.Cross(sums.PressureMoment, axle) + sums.SideMoment;
        Vector3 centreArm = sums.PressureArea > 0 ? sums.CentreSum / sums.PressureArea : radius * down;
        float meanPressure = sums.WetArea > 0 ? sums.PressureArea / sums.WetArea : 0;
        float sinkage = table.SoilShare(deepestOverall) + pit.DepthAt(ground.ToGrid(hub));

        // Grousers raise the shear strength along the tread by the soil wedges they cut.
        float grouserLimit = 0;
        if (table.GrouserHeight > 0 && sums.WetArea > 0)
        {
            float count = contactLength / table.GrouserSpacing;
            if (table.GrouserSpacing < 2 * table.GrouserHeight) count *= 0.6f;   // close grousers share their soil
            float h = table.GrouserHeight;
            grouserLimit = count * wheel.Width * h * (table.PassiveFactor * gravity * h + table.CohesiveFactor);
        }

        // The sunk side of the wheel bulldozes soil when it slides sideways.
        float bulldozeLimit = sinkage > 0
            ? contactLength * sinkage * (table.PassiveFactor * gravity * sinkage + table.CohesiveFactor)
            : 0;

        // Strength along the tread and across it, and the slip each sees: the element slips weighted by the share of
        // the force they carry, so that force times slip is exactly the power the wheel and hub lose to shear.
        // An element at arm a = rS dir + y axle slips at v + w x a; with dir x tangent = axle, axle x tangent = -dir and
        // dir x axle = -tangent, its slip along the tangent is tangent.v + w.(rS axle - y dir), across axle.v - rS w.tangent.
        float sideStrength = sums.Strength + bulldozeLimit;
        lateralGrip *= soil.LateralGrip;
        // On loose soil the extra response counters rolling renewal of the patch. Fade it out as a wheel locks,
        // even if the hub keeps sliding. The live multiplier still works at rest.
        lateralResponse *= soil.ResponseRampSpeed > 0
            ? 1 + (soil.LateralResponse - 1) * MathF.Min(1, rollingSpeed / soil.ResponseRampSpeed)
            : soil.LateralResponse;
        var strength = new Vector2(sums.Strength + grouserLimit, sideStrength * lateralGrip);
        Vector3 grouserSlip = hubVelocity + treadVelocity;
        Vector3 sideSlip = hubVelocity + Vector3.Cross(wheelOmega, centreArm);
        var slip = new Vector2(
            strength.X > 0
                ? (Vector3.Dot(sums.StrengthTangent, hubVelocity)
                   + Vector3.Dot(wheelOmega, sums.StrengthAxleMoment * axle - sums.StrengthDirMoment)
                   + grouserLimit * Vector3.Dot(fan.Forward, grouserSlip)) / strength.X
                : 0,
            sideStrength > 0
                ? (sums.Strength * Vector3.Dot(axle, hubVelocity) - Vector3.Dot(wheelOmega, sums.StrengthTangentMoment)
                   + bulldozeLimit * Vector3.Dot(axle, sideSlip)) / sideStrength
                : 0);

        float plasticSlip = 0;
        if (dt > 0) plasticSlip = ShearStep(ref state, strength, slip, table.ShearLength, lateralResponse, rollingSpeed, relaxLength, dt);

        // The force the soil holds, plus a little damping of swings at rest, never beyond the strength. Each element
        // carries the same share of its own strength, along its tangent and the axle, so the resultant is that force.
        Vector2 stiffness = state.Stiffness;
        // Only at rest: rolling (spin or slip) fades it, so it never shows in pull against slip.
        // Below -104 the float exponential is exactly 0, so rolling skips it.
        float fade = -(slip.LengthSquared() + rollingSpeed * rollingSpeed) * (1 / (DampingSpeed * DampingSpeed));
        Vector2 damping = fade > -104 ? stiffness * (DampingTime * MathF.Exp(fade)) : Vector2.Zero;
        Vector2 held = state.Shear + damping * slip;
        var share = new Vector2(strength.X > 0 ? held.X / strength.X : 0, strength.Y > 0 ? held.Y / strength.Y : 0);
        float shareSize = share.Length();
        if (shareSize > 1)
        {
            share /= shareSize;
            damping /= shareSize;
        }
        Vector3 shearForce = -(share.X * (sums.StrengthTangent + grouserLimit * fan.Forward)
            + share.Y * strength.Y * axle);
        float sideShare = share.Y * lateralGrip;
        torque += sideShare * sums.StrengthTangentMoment - share.X * (sums.StrengthAxleMoment * axle - sums.StrengthDirMoment)
            - (share.X * grouserLimit) * Vector3.Cross(contactArm, fan.Forward)
            - (sideShare * bulldozeLimit) * Vector3.Cross(centreArm, axle);

        // Tangent of the held force against slip distance: the elastic stiffness, and on the yield curve, along the
        // direction n the force points (in shares of the strength), only the Janosi slope: k (1 - (1 - t) n n^T),
        // t = (1 - Y) / ElasticRatio, of which the solver takes the diagonal.
        Vector2 tangentStiffness = stiffness;
        var heldShare = new Vector2(strength.X > 0 ? state.Shear.X / strength.X : 0, strength.Y > 0 ? state.Shear.Y / strength.Y : 0);
        float heldSize = heldShare.Length();
        if (state.Yield > 0 && heldSize >= state.Yield * (1 - 1e-4f))
        {
            float soften = 1 - (1 - state.Yield) / ElasticRatio;
            Vector2 along = heldShare / heldSize;
            tangentStiffness = stiffness * (Vector2.One - soften * along * along);
        }

        float normalSize = sums.Normal.Length();
        Vector3 n = normalSize > 0 ? sums.Normal / normalSize : groundNormal;
        float vAlong = Vector3.Dot(hubVelocity, fan.Forward);
        float vTread = -Vector3.Dot(treadVelocity, fan.Forward);
        float slipScale = MathF.Max(MathF.Max(MathF.Abs(vTread), MathF.Abs(vAlong)), 1e-3f);

        result.Force = sums.Normal + shearForce;
        result.TorqueAtHub = torque;
        result.Centre = hub + centreArm;
        result.Normal = n;
        result.NormalForce = normalSize;
        result.NormalStiffness = n.X * Vector3.Dot(sums.StiffX, n) + n.Y * Vector3.Dot(sums.StiffY, n) + n.Z * Vector3.Dot(sums.StiffZ, n);
        result.ShearStiffness = tangentStiffness;
        // d(c(u) u)/du along each axis; where it would turn negative (fast slip, where c has faded) it is left at 0.
        float invSpeed2 = 2 / (DampingSpeed * DampingSpeed);
        result.ShearDamping = new Vector2(damping.X * MathF.Max(0, 1 - slip.X * slip.X * invSpeed2),
            damping.Y * MathF.Max(0, 1 - slip.Y * slip.Y * invSpeed2));
        result.ContactLength = contactLength;
        result.MeanPressure = meanPressure;
        result.Sinkage = sinkage;
        result.TreadSpeed = vTread;
        result.AlongSpeed = vAlong;
        result.SideSlipSpeed = slip.Y;
        result.Slip = (vTread - vAlong) / slipScale * (vTread + vAlong >= 0 ? 1 : -1);
        result.Touching = true;

        if (dt > 0)
        {
            // Reverse travel subtracts from each side's recorded reach, so small repeated reversals cannot ratchet both
            // shares up to fully unloaded. Measure each step in its own contact lengths, even during a landing.
            float rolled = vAlong * dt / relaxLength;
            state.TravelBehind = Math.Clamp(state.TravelBehind + rolled, 0, TravelLimit);
            state.TravelAhead = Math.Clamp(state.TravelAhead - rolled, 0, TravelLimit);
            // Only unloading is quick, so turning back never presses soil harder than it was: at rest after rolling,
            // the wheel rocks back a little and stops instead of rolling back on the push of its own bow wave.
            if (rolled > 0) RollShares(ref state.UnloadBehind, ref state.UnloadAhead, rolled, state.TravelBehind);
            else if (rolled < 0) RollShares(ref state.UnloadAhead, ref state.UnloadBehind, -rolled, state.TravelAhead);

            // Digging: slip the soil could not hold throws soil out from under the wheel. The pit stays where it was
            // dug; a new one starts under the hub once the old one is out of reach. Deepening only lowers the ground,
            // so it never lifts the wheel, and leaving the pit means climbing its wall.
            float deeper = table.DigRate * plasticSlip * meanPressure / (meanPressure + DigPressure);
            if (!(deeper > 0)) deeper = 0;   // a NaN slip from a broken step keeps the pit as it was
            ForgetPitOutOfReach(ref state, ground, wheel, hub);
            if (deeper > 0 && state.Dig == 0) state.PitCentre = ground.MapPoint(hub);
            state.Dig = MathF.Min(state.Dig + deeper, DigLimit * radius);
            KeepFinite(ref state);

            if (ruts is not null && vAlong != 0)
                for (int s = 0; s < Slices; s++)
                    if (canPress[s]) ruts.Press(exitMap[s], slices[s].Deepest);
        }
    }

    /// <summary>
    /// Overlap at the 13 nodes of one slice. Nodes certainly clear of the highest ground nearby, with neighbours that
    /// are too, are not looked up: their bound is all the edge search needs, and the arc between two of them is dry.
    /// </summary>
    // Kept out of Evaluate so that the ground lookups inline here and Evaluate stays within the JIT's inlining budget.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static void SampleSlice(GroundPatch ground, ReadOnlySpan<Vector3> gridDirs, Vector3 slicePoint, float r,
        float highest, in Pit pit, Span<float> overlap, Span<Vector3> normals, Span<bool> sampled)
    {
        Vector3 up = ground.Up, east = ground.East, north = ground.North;
        Vector3 local = ground.ToGrid(slicePoint);
        ref float heights = ref MemoryMarshal.GetReference(ground.Heights);
        int columns = ground.Columns;
        float maxColumn = columns - 1, maxRow = ground.Rows - 1, invSpacing = 1 / ground.Spacing;
        float clear = highest - local.Z;
        float clearance = -r * BulgePerRadius;
        Unsafe.SkipInit(out BoolsOfAngles nearBuffer);
        Span<bool> near = nearBuffer;
        for (int k = 0; k < Angles; k++)
        {
            float bound = clear - r * gridDirs[k].Z;
            overlap[k] = bound;
            near[k] = bound > clearance;
        }
        for (int k = 0; k < Angles; k++)
        {
            sampled[k] = near[k] || (k > 0 && near[k - 1]) || (k < Intervals && near[k + 1]);
            if (!sampled[k])
            {
                normals[k] = up;
                continue;
            }
            Vector3 at = local + r * gridDirs[k];
            float height, slopeX, slopeY;
            if (at.X > 0 && at.X < maxColumn && at.Y > 0 && at.Y < maxRow)
            {
                // GroundPatch.SampleGrid inside the grid, where its clamps change nothing: the same arithmetic, so the
                // same bits, without its edge cases (most of a node's cost).
                int column = (int)at.X, row = (int)at.Y;
                float fx = at.X - column, fy = at.Y - row;
                ref float cell = ref Unsafe.Add(ref heights, column + row * columns);
                float h00 = cell, h10 = Unsafe.Add(ref cell, 1);
                float h01 = Unsafe.Add(ref cell, columns), h11 = Unsafe.Add(ref cell, columns + 1);
                float lower = h00 + (h10 - h00) * fx;
                float upper = h01 + (h11 - h01) * fx;
                slopeX = ((h10 - h00) * (1 - fy) + (h11 - h01) * fy) * invSpacing;
                slopeY = (upper - lower) * invSpacing;
                height = lower + (upper - lower) * fy;
            }
            else height = ground.SampleGrid(at.X, at.Y, out slopeX, out slopeY);
            height -= pit.DepthAt(at, out float pitSlopeX, out float pitSlopeY);
            slopeX -= pitSlopeX;
            slopeY -= pitSlopeY;
            // Depth below the ground along its normal: vertical depth times cos of the slope, which also scales the
            // normal (GroundPatch.NormalFromSlopes, with the root taken once).
            float cosSlope = 1 / MathF.Sqrt(1 + slopeX * slopeX + slopeY * slopeY);
            overlap[k] = (height - at.Z) * cosSlope;
            normals[k] = (up - slopeX * east - slopeY * north) * cosSlope;
        }
    }

    /// <summary>
    /// Between nodes the ground is a straight line and the tread an arc, so the overlap is a concave parabola whose wet
    /// part has exact ends: contact anywhere in the fan is found, and force is continuous in position.
    /// </summary>
    private static SliceContact FindWet(ReadOnlySpan<Vector3> dirs, float r, ReadOnlySpan<float> overlap, ReadOnlySpan<Vector3> normals,
        ReadOnlySpan<bool> sampled, Span<float> wetStart, Span<float> wetEnd, Span<float> bulge)
    {
        var contact = new SliceContact { Low = float.MaxValue, High = float.MinValue, DeepestAt = Intervals / 2 };
        float maxSag = r * BulgePerRadius;
        for (int k = 0; k < Intervals; k++)
        {
            float d1 = overlap[k], d2 = overlap[k + 1];
            wetStart[k] = wetEnd[k] = 0;
            // A node that was not looked up and both its neighbours are certainly clear of the ground, so is the arc
            // between them; its stored value is a vertical bound, not a depth, and must not be mixed with one.
            if ((d1 <= -maxSag && d2 <= -maxSag) || !sampled[k] || !sampled[k + 1])
            {
                bulge[k] = 0;
                continue;
            }
            Vector3 dirMid = dirs[k] + dirs[k + 1];
            float facing = -Vector3.Dot(dirMid, normals[k] + normals[k + 1]) * 0.25f;
            float sag = maxSag * MathF.Max(0, facing);
            bulge[k] = sag;
            if (!WetRange(d1, d2, sag, out float a, out float b)) continue;
            wetStart[k] = a;
            wetEnd[k] = b;
            contact.WetCount++;
            contact.Low = MathF.Min(contact.Low, k + a);
            contact.High = MathF.Max(contact.High, k + b);
            // Deepest of this interval: an end, or the parabola's top inside it.
            float top = d1, topAt = k;
            if (d2 > top) { top = d2; topAt = k + 1; }
            float slopeAtStart = d2 - d1 + 4 * sag;
            if (sag > 0 && slopeAtStart > 0 && slopeAtStart < 8 * sag)   // the top lies inside: divide only then
            {
                float vertex = slopeAtStart / (8 * sag);
                if (vertex > 0 && vertex < 1)
                {
                    float value = d1 + slopeAtStart * vertex - 4 * sag * vertex * vertex;
                    if (value > top) { top = value; topAt = k + vertex; }
                }
            }
            if (top > contact.Deepest) { contact.Deepest = top; contact.DeepestAt = topAt; }
        }
        return contact;
    }

    // Cuts one run can get in IntegrateSlice: the deepest point, on each of the two sides the leaving point and the trailing
    // line's stop (2) and the rut's depth, reach and stop (3), and the inner stop on both sides. A cut past the buffer would
    // throw inside the physics step and freeze every vehicle in the bubble.
    private const int MaxCuts = 1 + 2 * (2 + 3) + 2;

    /// <summary>
    /// Pressure and shear of one slice, with Gauss points spread over each wet run itself, so a short contact on firm
    /// ground is integrated as finely as a deep one. A rolling run is cut where the pressure has a kink (the deepest
    /// point, where leading turns to trailing, and where the trailing tread leaves the soil), so the integral is
    /// smooth in the hub's position and the stiffness is its true derivative.
    /// </summary>
    private static void IntegrateSlice(PressureTable table, in Fan fan,
        in PointRules rules, in SliceContact contact, float r, float y, float sliceWidth, float mem,
        ReadOnlySpan<float> overlap, ReadOnlySpan<Vector3> normals,
        ReadOnlySpan<float> wetStart, ReadOnlySpan<float> wetEnd, ReadOnlySpan<float> bulge, ref Sums sums)
    {
        float behind = rules.Behind, ahead = rules.Ahead;
        float deep = contact.Deepest, deepAt = contact.DeepestAt;
        float rShear = r + rules.GrouserHalf;

        // The unloading line of the trailing side starts at this slice's own deepest overlap (and moves with it) or
        // at the rut's; leading soil below the rut's overlap reloads along the rut's line.
        // The larger of the two, rounded over 2 mm so that the stiffness does not jump where they cross on a rut; how
        // much of the top moves with this slice's own deepest point goes into the trailing slope.
        float gap = deep - mem;
        float trailTop, trailMoves;
        if (gap >= TopBlend) { trailTop = deep; trailMoves = 1; }
        else if (gap <= -TopBlend) { trailTop = mem; trailMoves = 0; }
        else
        {
            trailTop = MathF.Max(deep, mem) + (TopBlend - MathF.Abs(gap)) * (TopBlend - MathF.Abs(gap)) / (4 * TopBlend);
            trailMoves = 0.5f + gap / (2 * TopBlend);
        }
        var trail = table.UnloadFrom(trailTop);
        var memCurve = mem > 0 ? table.UnloadFrom(mem) : default;
        float memReach = memCurve.Reach;
        float leaveAt = trailTop - trail.Reach;   // overlap where the trailing tread leaves the soil
        float trailStop = table.UnloadStopAt(trail);

        // Every direction of the fan is c down + s forward (its tangent c forward - s down), so the sums keep c and s
        // and become vectors once per slice; the stiffness rows likewise keep sum w g weighted by side, c and s.
        float loadC = 0, loadS = 0, sideC = 0, sideS = 0, strengthC = 0, strengthS = 0;
        Vector3 stiffSide = default, stiffC = default, stiffS = default;
        float sideLoad = 0, loadSum = 0, wetArea = 0, strengthSum = 0;
        ReadOnlySpan<float> nodeCos = NodeCos, nodeSin = NodeSin;
        float stopAt = table.StopOverlap;        // overlap where the tread meets its inner stop
        Unsafe.SkipInit(out Cuts cutBuffer);
        Span<float> cuts = cutBuffer;
        int k = 0;
        while (k < Intervals)
        {
            if (!(wetEnd[k] > wetStart[k])) { k++; continue; }
            float runStart = k + wetStart[k];
            int last = k;
            while (last + 1 < Intervals && wetEnd[last] >= 1 && wetStart[last + 1] <= 0 && wetEnd[last + 1] > 0) last++;
            float runEnd = last + wetEnd[last];
            k = last + 1;

            // Cut where the pressure law changes: leading to trailing, the tread leaving the soil behind, the inner
            // stop, and on the leading side the rut's depth and the point where its reloading line starts.
            // Keep the same quadrature pieces when a share crosses zero. Moving the quadrature nodes at a fixed pose
            // can otherwise change the pressure much more than the change in that share.
            int cutCount = 0;
            float leaveBehind = float.NaN, leaveAhead = float.NaN;
            AddCut(cuts, ref cutCount, runStart, runEnd, deepAt);
            for (int side = 0; side < 2; side++)
            {
                bool higher = side == 1;
                float leave = FindLevel(overlap, bulge, runStart, runEnd, deepAt, higher, leaveAt);
                if (higher) leaveAhead = leave;
                else leaveBehind = leave;
                AddCut(cuts, ref cutCount, runStart, runEnd, leave);
                AddCut(cuts, ref cutCount, runStart, runEnd, FindLevel(overlap, bulge, runStart, runEnd, deepAt, higher, trailStop));
                if (mem > 0)
                {
                    AddCut(cuts, ref cutCount, runStart, runEnd, FindLevel(overlap, bulge, runStart, runEnd, deepAt, higher, mem));
                    AddCut(cuts, ref cutCount, runStart, runEnd,
                        FindLevel(overlap, bulge, runStart, runEnd, deepAt, higher, mem - memReach));
                    AddCut(cuts, ref cutCount, runStart, runEnd,
                        FindLevel(overlap, bulge, runStart, runEnd, deepAt, higher, table.UnloadStopAt(memCurve)));
                }
            }
            if (deep > stopAt)
            {
                AddCut(cuts, ref cutCount, runStart, runEnd, FindLevel(overlap, bulge, runStart, runEnd, deepAt, false, stopAt));
                AddCut(cuts, ref cutCount, runStart, runEnd, FindLevel(overlap, bulge, runStart, runEnd, deepAt, true, stopAt));
            }

            for (int piece = 0; piece <= cutCount; piece++)
            {
                float from = piece == 0 ? runStart : cuts[piece - 1];
                float to = piece == cutCount ? runEnd : cuts[piece];
                if (!(to > from)) continue;
                // Fully unloaded, the tread past the point where it left the soil carries nothing.
                float middle = 0.5f * (from + to);
                if (mem <= 0 && ((behind >= 1 && middle < leaveBehind) || (ahead >= 1 && middle > leaveAhead))) continue;
                float pieceArea = sliceWidth * r * AngleStep * (to - from);

                for (int gi = 0; gi < 2; gi++)
                {
                    float at = from + (to - from) * GaussPoint[gi];
                    int j = Math.Min((int)at, Intervals - 1);
                    float sp = at - j;
                    float d1 = overlap[j];
                    float d = d1 + (overlap[j + 1] - d1 + 4 * bulge[j] * (1 - sp)) * sp;
                    if (!(d > 0)) continue;
                    float dA = pieceArea * GaussWeight[gi];

                    float slope, p;
                    if (d >= mem) p = table.Pressure(d, out slope);
                    else p = table.UnloadPressure(memCurve, d, 0, out slope);
                    float unload = at < deepAt ? behind : ahead;
                    if (unload > 0 && d < trailTop)
                    {
                        float pTrail = table.UnloadPressure(trail, d, trailMoves, out float slopeTrail);
                        p += (pTrail - p) * unload;
                        slope += (slopeTrail - slope) * unload;
                    }

                    // Between two unit nodes the chord is short of unit length by sp (1 - sp) (1 - cos 13 deg) to first
                    // order; the remainder is below 5e-5.
                    float inv = 1 + sp * (1 - sp) * OneMinusCosStep;
                    float c = (nodeCos[j] + (nodeCos[j + 1] - nodeCos[j]) * sp) * inv;
                    float sn = (nodeSin[j] + (nodeSin[j + 1] - nodeSin[j]) * sp) * inv;

                    float load = p * dA;
                    loadC += load * c;
                    loadS += load * sn;
                    loadSum += load;

                    // In the wheel's plane the rim is pressed radially (Bekker). Along the axle the rim has no face, so
                    // there the soil pushes as its own surface does: the axle part of the ground normal. Without it a
                    // wheel sliding sideways onto rising ground was lifted by a force that took no work from its motion.
                    Vector3 g = normals[j] + (normals[j + 1] - normals[j]) * sp;
                    float side = Vector3.Dot(g, fan.Axle);
                    float sideLoadHere = load * side;
                    sideLoad += sideLoadHere;
                    sideC += sideLoadHere * c;
                    sideS += sideLoadHere * sn;

                    // Stiffness -dF/d(hub) = sum of slope dA e g^T, e = side axle - dir the force's direction.
                    float w = slope * dA;
                    stiffSide += (w * side) * g;
                    stiffC += (w * c) * g;
                    stiffS += (w * sn) * g;

                    if (!(p > 0)) continue;
                    wetArea += dA;
                    float strength = (rules.Cohesion * MathF.Min(1, p * (1 / CohesionRamp)) + p * rules.TanPhi) * dA;
                    strengthSum += strength;
                    strengthC += strength * c;
                    strengthS += strength * sn;
                }
            }
        }

        Vector3 loadDir = loadC * fan.Down + loadS * fan.Forward;
        Vector3 sideTangent = sideC * fan.Forward - sideS * fan.Down;
        Vector3 strengthDir = strengthC * fan.Down + strengthS * fan.Forward;
        Vector3 strengthTangent = strengthC * fan.Forward - strengthS * fan.Down;
        // Rows of sum w e g^T with e = side axle - c down - s forward, kept as rows to project on the final normal.
        Vector3 stiffX = fan.Axle.X * stiffSide - fan.Down.X * stiffC - fan.Forward.X * stiffS;
        Vector3 stiffY = fan.Axle.Y * stiffSide - fan.Down.Y * stiffC - fan.Forward.Y * stiffS;
        Vector3 stiffZ = fan.Axle.Z * stiffSide - fan.Down.Z * stiffC - fan.Forward.Z * stiffS;

        // Per slice y and rS are fixed, so the shear's forces, torques and slips follow from these sums.
        // The side push acts at y axle + r dir along the axle: its torque is r (dir x axle) = -r tangent per unit.
        sums.Normal += sideLoad * fan.Axle - loadDir;
        sums.SideMoment -= r * sideTangent;
        sums.CentreSum += (loadSum * y) * fan.Axle + r * loadDir;
        sums.PressureMoment += y * loadDir;
        sums.PressureArea += loadSum;
        sums.StiffX += stiffX;
        sums.StiffY += stiffY;
        sums.StiffZ += stiffZ;
        sums.WetArea += wetArea;
        sums.Strength += strengthSum;
        sums.StrengthTangent += strengthTangent;
        sums.StrengthAxleMoment += rShear * strengthSum;
        sums.StrengthDirMoment += y * strengthDir;
        sums.StrengthTangentMoment += rShear * strengthTangent;
    }

    /// <summary>Puts a cut inside the run into the sorted list, once.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void AddCut(Span<float> cuts, ref int count, float runStart, float runEnd, float at)
    {
        if (!(at > runStart && at < runEnd)) return;
        if (count >= cuts.Length) return;   // cannot happen with MaxCuts; never let a miscount throw
        int i = count;
        while (i > 0 && cuts[i - 1] > at) i--;
        if (i > 0 && cuts[i - 1] == at) return;
        for (int j = count; j > i; j--) cuts[j] = cuts[j - 1];
        cuts[i] = at;
        count++;
    }

    /// <summary>
    /// Going from <paramref name="from"/> (the deepest point) toward higher or lower node index, where the overlap first
    /// falls to <paramref name="level"/>. NaN if it does not inside the run.
    /// </summary>
    private static float FindLevel(ReadOnlySpan<float> overlap, ReadOnlySpan<float> bulge, float runStart, float runEnd,
        float from, bool towardHigher, float level)
    {
        if (!(level > 0)) return float.NaN;
        if (!towardHigher)
        {
            float top = MathF.Min(from, runEnd);
            for (int j = Math.Min((int)top, Intervals - 1); j >= 0 && j + 1 > runStart; j--)
            {
                float windowLow = MathF.Max(runStart - j, 0), windowHigh = MathF.Min(top - j, 1);
                if (!(windowHigh > windowLow)) continue;
                if (!WetRange(overlap[j] - level, overlap[j + 1] - level, bulge[j], out float a, out float b) || b < windowHigh)
                    return j + windowHigh;
                if (a > windowLow) return j + a;
            }
        }
        else
        {
            float bottom = MathF.Max(from, runStart);
            for (int j = Math.Min((int)bottom, Intervals - 1); j < Intervals && j < runEnd; j++)
            {
                float windowLow = MathF.Max(bottom - j, 0), windowHigh = MathF.Min(runEnd - j, 1);
                if (!(windowHigh > windowLow)) continue;
                if (!WetRange(overlap[j] - level, overlap[j + 1] - level, bulge[j], out float a, out float b) || a > windowLow)
                    return j + windowLow;
                if (b < windowHigh) return j + b;
            }
        }
        return float.NaN;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float SliceRadius(WheelSpec wheel, int slice) => slice == 1 ? wheel.Radius : wheel.Radius - wheel.CrownDrop;

    /// <summary>
    /// The part of [0, 1] where d(s) = d1 (1 - s) + d2 s + 4 sag s (1 - s) is positive. Concave, so one piece at most.
    /// </summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static bool WetRange(float d1, float d2, float sag, out float start, out float end)
    {
        start = 0;
        end = 1;
        if (d1 > 0 && d2 > 0) return true;
        if (!(sag > 1e-9f))
        {
            if (d1 > 0) { end = d1 / (d1 - d2); return end > 0; }
            if (d2 > 0) { start = d1 / (d1 - d2); return start < 1; }
            return false;
        }
        // d(s) = c + b s - 4 sag s^2; roots written without cancellation.
        float b = d2 - d1 + 4 * sag, c = d1;
        float disc = b * b + 16 * sag * c;
        if (!(disc > 0)) return false;
        float root = MathF.Sqrt(disc);
        float low, high;
        if (b >= 0)
        {
            high = (b + root) / (8 * sag);
            low = -2 * c / (b + root);
        }
        else
        {
            low = (b - root) / (8 * sag);
            high = -2 * c / (b - root);
        }
        start = MathF.Max(0, low);
        end = MathF.Min(1, high);
        return end > start;
    }

    /// <summary>
    /// The pit a digging wheel has made: Dig deep at its centre, falling as (1 - q)^2 to nothing at its rim, q the squared
    /// distance over the squared pit radius, so its wall is smooth and has no step.
    /// </summary>
    private readonly struct Pit(float depth, Vector2 centre, float invRadiusSquared, float invSpacing)
    {
        private readonly float _depth = depth, _invRadiusSquared = invRadiusSquared, _invSpacing = invSpacing;
        private readonly Vector2 _centre = centre;

        /// <summary>Depth at a place in grid units, and how fast it grows along East and North, per metre.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float DepthAt(Vector3 grid, out float slopeX, out float slopeY)
        {
            slopeX = slopeY = 0;
            if (!(_depth > 0)) return 0;
            float dx = grid.X - _centre.X, dy = grid.Y - _centre.Y;
            float q = (dx * dx + dy * dy) * _invRadiusSquared;
            if (!(q < 1)) return 0;
            float grow = -4 * _depth * (1 - q) * _invRadiusSquared * _invSpacing;
            slopeX = grow * dx;
            slopeY = grow * dy;
            return _depth * (1 - q) * (1 - q);
        }

        /// <summary>Depth below the ground at a place given in grid units (x, y; z is ignored).</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public float DepthAt(Vector3 grid)
        {
            if (!(_depth > 0)) return 0;
            float dx = grid.X - _centre.X, dy = grid.Y - _centre.Y;
            float q = (dx * dx + dy * dy) * _invRadiusSquared;
            return q < 1 ? _depth * (1 - q) * (1 - q) : 0;
        }
    }

    /// <summary>
    /// Once no element of the wheel can reach the pit, it no longer acts on the wheel and is forgotten: that costs and
    /// gains nothing.
    /// </summary>
    private static void ForgetPitOutOfReach(ref ShearState state, GroundPatch ground, WheelSpec wheel, Vector3 hub)
    {
        if (!(state.Dig > 0)) { state.Dig = 0; return; }
        float reach = (1 + PitRadius) * wheel.Radius + SliceOffset[2] * wheel.Width;
        if (Vector2.DistanceSquared(ground.MapPoint(hub), state.PitCentre) > reach * reach) state.Dig = 0;
    }

    /// <summary>Share of the strength a held force uses, along and across together.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float ShareOf(Vector2 force, Vector2 strength) => new Vector2(
        strength.X > 0 ? force.X / strength.X : 0, strength.Y > 0 ? force.Y / strength.Y : 0).Length();

    /// <summary>
    /// Advances the shear the soil holds by one step: hardening plasticity on Janosi's curve, sound in two dimensions.
    /// Returns the slip the soil did not hold, m, which digs.
    /// <list type="number">
    /// <item>The stiffness follows 2 strength / K, at 1 / 0.5 s at rest and as fast as rolling brings in new soil. When
    /// it rises the held force stays (new soil is unstressed); when it falls the force falls with it. Either way the
    /// stored energy F^2 / 2k only falls. On fresh contact nothing is held, so it starts at its target.</item>
    /// <item>Elastic trial F + k u dt. Within the yield share Y of the strength it is held as it is.</item>
    /// <item>Beyond it, the share goes on along Janosi's curve from Y, m = 1 - (1 - Y) exp(-(trial - Y) / 2), and Y
    /// hardens to it (the 2 undoes the doubled stiffness, so fresh soil loads as Janosi's curve with K). A load that shakes hardens Y until the weakest moment holds, so it does not walk.</item>
    /// <item>Rolling carries sheared soil out behind the patch: force and Y shrink as 1 / (1 + 2 vr dt / L).</item>
    /// </list>
    /// </summary>
    private static float ShearStep(ref ShearState state, Vector2 strength, Vector2 slip, float shearLength, float lateralResponse,
        float rollingSpeed, float relaxLength, float dt)
    {
        Vector2 force = state.Shear, stiffness = state.Stiffness;
        float renewal = dt * 2 * rollingSpeed / relaxLength;
        float rate = dt / StiffnessTime + renewal;
        Vector2 target = strength * (ElasticRatio / shearLength);
        target.Y *= lateralResponse;
        stiffness = new Vector2(
            FollowStiffness(stiffness.X, target.X, rate, ref force.X),
            FollowStiffness(stiffness.Y, target.Y, rate, ref force.Y));

        Vector2 trial = force + stiffness * slip * dt;
        float share = ShareOf(trial, strength);
        float yield = state.Yield;
        float plastic = 0;
        // A force held on the yield surface comes back within float rounding of it every step; counted as plastic, that
        // rounding gave way a little each step and a braked wheel crept. Within 1e-6 of the yield it stays elastic.
        if (share > yield * (1 + YieldTolerance))
        {
            float next = 1 - (1 - yield) * MathF.Exp((yield - share) * (1 / ElasticRatio));
            force = trial * (next / share);
            yield = next;
            Vector2 unheld = trial - force;
            plastic = new Vector2(stiffness.X > 0 ? unheld.X / stiffness.X : 0, stiffness.Y > 0 ? unheld.Y / stiffness.Y : 0).Length();
        }
        else force = trial;
        if (strength.X <= 0) force.X = 0;
        if (strength.Y <= 0) force.Y = 0;

        float keep = 1 / (1 + renewal);
        state.Shear = force * keep;
        state.Yield = yield * keep;
        state.Stiffness = stiffness;
        return plastic;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float FollowStiffness(float stiffness, float target, float rate, ref float force)
    {
        if (!(stiffness > 0)) return target;   // fresh contact: nothing is held yet
        float next = (stiffness + rate * target) / (1 + rate);
        if (next < stiffness) force *= next / stiffness;
        return next;
    }

    /// <summary>Off the ground, or after bad input, the tread holds nothing and meets fresh soil next.</summary>
    private static void ForgetShear(ref ShearState state)
    {
        state.Shear = default;
        state.Yield = 0;
        state.Stiffness = default;
    }

    /// <summary>Bad input (NaN or infinite velocity or spin) must not stay in the state and spoil every later step.</summary>
    private static void KeepFinite(ref ShearState state)
    {
        if (!float.IsFinite(state.Shear.X) || !float.IsFinite(state.Shear.Y) || !float.IsFinite(state.Yield)
            || !float.IsFinite(state.Stiffness.X) || !float.IsFinite(state.Stiffness.Y))
            ForgetShear(ref state);
        if (!float.IsFinite(state.UnloadBehind) || !float.IsFinite(state.UnloadAhead)
            || !float.IsFinite(state.TravelBehind) || !float.IsFinite(state.TravelAhead))
            state.UnloadBehind = state.UnloadAhead = state.TravelBehind = state.TravelAhead = 0;
        if (!float.IsFinite(state.Dig) || !float.IsFinite(state.PitCentre.X) || !float.IsFinite(state.PitCentre.Y))
        {
            state.Dig = 0;
            state.PitCentre = default;
        }
    }

    // The cap limits how much the trailing share can rise. It falls only through travel in the opposite direction.
    private static void RollShares(ref float trailing, ref float leading, float rolled, float reach)
    {
        float cap = MathF.Min(1, reach / UnloadLength);
        trailing = MathF.Max(trailing, MathF.Min(cap, trailing + rolled / UnloadLength));
        leading = MathF.Max(0, leading - rolled / FreshLength);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector3 DirAt(float at, in Fan fan)
    {
        int k = Math.Clamp((int)at, 0, Intervals - 1);
        float sp = at - k;
        float c = NodeCos[k] + (NodeCos[k + 1] - NodeCos[k]) * sp;
        float sn = NodeSin[k] + (NodeSin[k + 1] - NodeSin[k]) * sp;
        float inv = 1 / MathF.Sqrt(c * c + sn * sn);
        return fan.Dir(c * inv, sn * inv);
    }

    private static void NoContact(ref ShearState state, GroundPatch ground, WheelSpec wheel, Vector3 groundNormal, float dt,
        Vector3 hub, ref TreadResult result)
    {
        result.Normal = groundNormal;
        result.Centre = hub - wheel.Radius * groundNormal;
        if (dt > 0)
        {
            ForgetShear(ref state);
            ForgetPitOutOfReach(ref state, ground, wheel, hub);
            KeepFinite(ref state);
        }
    }
}
