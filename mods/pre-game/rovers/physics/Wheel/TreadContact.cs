using System.Numerics;
using System.Runtime.CompilerServices;

namespace MeowSci.PreGame.Rovers.Physics;

/// <summary>
/// One wheel pressing into soil: Bekker-Wong pressure, Janosi shear, grousers, side bulldozing and digging
/// (docs/rovers/physics.md, "Soil"). Allocates nothing, throws nothing, gives the same bits for the same input.
/// </summary>
public static class TreadContact
{
    private const int Slices = 3;
    private const int Angles = 13;
    private const int Intervals = Angles - 1;
    private const float AngleStep = 13f * MathF.PI / 180f;   // nodes from -78 to +78 degrees

    private const float CohesionRamp = 100f;       // Pa: cohesion only acts where the soil still touches the tread
    private const float ShearLimit = 10f;          // |B| at most 10 K
    private const float RollSideLength = 0.25f;    // RollSide turns over in a quarter of the contact length
    private const float MinContactShare = 0.05f;   // of the radius, so relaxation never divides by a zero contact
    private const float DigRate = 0.01f, DigSlip = 0.2f, DigPressure = 20_000f, DigLimit = 0.3f;
    private const float TopBlend = 0.002f;         // m over which the trailing side turns from the rut's top to its own
    // Unloading: dm/ds = -(Unload + m) / K. Dahl's law is 1 + m; at 1.5 a wheel knocked sideways on firm ground
    // comes to rest in 2 s instead of swinging on for seconds (the loops of small swings take too little work).
    private const float Unload = 1.5f;
    private const float LoopTolerance = 1e-5f;     // of the mobilised share: below it a loop counts as closed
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
    [InlineArray(8)] private struct Cuts { private float _e; }

    /// <summary>Scratch of one call, on the stack.</summary>
    private struct Buffers
    {
        public VectorsOfAngles Dirs, Tangents, GridDirs;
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
        public readonly float Sigma, AbsSigma, SinkFactor, ShearSize, ShearAlong, ShearAcross, InvShearLength;
        public readonly float Cohesion, TanPhi, GrouserHalf;

        public PointRules(float sigma, Vector2 shear, float turnShare, PressureTable table)
        {
            Sigma = sigma;
            AbsSigma = MathF.Abs(sigma);
            ShearSize = shear.Length();
            ShearAlong = ShearSize > 0 ? shear.X / ShearSize : 1;
            ShearAcross = ShearSize > 0 ? shear.Y / ShearSize : 0;
            InvShearLength = 1 / table.ShearLength;
            // Slip sinkage follows the largest shear of the present loop, not B inside it: soil pushed aside by slip does
            // not come back when B eases, and a pressure that followed every swing of B fed the swing.
            float sheared = MathF.Max(ShearSize, SizeFor(MathF.Min(turnShare, 0.99999f), table.ShearLength));
            SinkFactor = 1 - table.SlipSinkage * MathF.Min(1, sheared * InvShearLength * 0.25f);
            Cohesion = table.Cohesion;
            TanPhi = table.TanPhi;
            GrouserHalf = 0.5f * table.GrouserHeight;
        }
    }

    /// <summary>Running sums of pass 2. Torques are kept as weighted direction sums and crossed once at the end.</summary>
    private struct Sums
    {
        public Vector3 Normal, Shear, GainTangent, CentreSum, PressureMoment, ShearMomentDir, ShearMomentTangent, SideMoment, StiffX, StiffY, StiffZ;
        public float PressureArea, WetArea, Strength, Mobilised, MobilisedPerShear, ShearGain, ShearAxleMoment;
    }

    /// <summary>
    /// Forces of the soil on the wheel. With <paramref name="dt"/> above 0 the tread's state is advanced by dt first
    /// (shear implicitly) and ruts are pressed; with 0 the state is only read, for solvers that advance it themselves.
    /// Positions are in the frame of <paramref name="ground"/>; <paramref name="axle"/> is a unit vector.
    /// </summary>
    [SkipLocalsInit]
    public static void Evaluate(WheelSpec wheel, SoilDef soil, PressureTable table, GroundPatch ground, RutField? ruts,
        Vector3 hub, Vector3 axle, Vector3 hubVelocity, Vector3 wheelOmega, float gravity, float dt,
        ref ShearState state, out TreadResult result)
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

        float sigma = state.RollSide;
        float dig = state.Dig;
        // The pit lies in the ground, in grid units here: q = (distance / pit radius)^2.
        var pit = new Pit(dig, (state.PitCentre - ground.MapOrigin) / ground.Spacing,
            ground.Spacing * ground.Spacing / (PitRadius * PitRadius * radius * radius), 1 / ground.Spacing);
        // The side slices reach 0.36 of the width out along the axle.
        float highest = ground.HighestNear(hub, radius + SliceOffset[2] * wheel.Width);

        // Fixed buffers rather than stackalloc: a method with stackalloc is compiled once without profile-guided
        // inlining, which made this step several times slower.
        Unsafe.SkipInit(out Buffers buffers);   // every element is written before it is read
        Span<Vector3> dirs = buffers.Dirs;
        Span<Vector3> tangents = buffers.Tangents;
        Span<Vector3> gridDirs = buffers.GridDirs;
        for (int k = 0; k < Angles; k++)
        {
            dirs[k] = fan.Dir(NodeCos[k], NodeSin[k]);
            gridDirs[k] = ground.DirectionToGrid(dirs[k]);
            tangents[k] = NodeCos[k] * fan.Forward - NodeSin[k] * fan.Down;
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

        // Soil pressed before by this rover: read where the slice enters new soil, never from the cell it leaves; pressed
        // where it leaves, once that is another cell than where it enters.
        Span<float> memory = buffers.Memory;
        Span<Vector2> exitMap = buffers.ExitMap;
        Span<bool> canPress = buffers.CanPress;
        for (int s = 0; s < Slices; s++)
        {
            memory[s] = 0;
            canPress[s] = false;
            exitMap[s] = default;
            if (ruts is null || sigma == 0 || slices[s].WetCount == 0) continue;
            float r = SliceRadius(wheel, s);
            Vector3 slicePoint = hub + SliceOffset[s] * wheel.Width * axle;
            float entry = sigma > 0 ? slices[s].High : slices[s].Low;
            float exit = sigma > 0 ? slices[s].Low : slices[s].High;
            Vector2 entryMap = ground.MapPoint(slicePoint + r * DirAt(entry, in fan));
            exitMap[s] = ground.MapPoint(slicePoint + r * DirAt(exit, in fan));
            memory[s] = ruts.Blended(entryMap, exitMap[s]);
            canPress[s] = !RutField.SameCell(entryMap, exitMap[s]);
        }

        // Slip of the tread over the ground under the hub, and the shear state's implicit step.
        Vector3 contactArm = table.ShearRadius * down;
        Vector3 treadVelocity = Vector3.Cross(wheelOmega, contactArm);
        Vector3 slipVelocity = hubVelocity + treadVelocity;
        var slip = new Vector2(Vector3.Dot(slipVelocity, fan.Forward), Vector3.Dot(slipVelocity, axle));
        float rollingSpeed = MathF.Abs(Vector3.Dot(wheelOmega, axle)) * table.ShearRadius;
        float relaxLength = MathF.Max(contactLength, MinContactShare * radius);
        Vector2 shear = state.Shear;
        float shareBefore = Mobilised(shear.Length(), table.ShearLength), shareStepped = shareBefore, relax = 1;
        bool flipped = false;
        if (dt > 0)
        {
            Vector2 before = shear;
            shear = ShearStep(ref state, slip * dt, table.ShearLength);
            flipped = Vector2.Dot(before, shear) < 0;
            shareStepped = Mobilised(shear.Length(), table.ShearLength);
            relax = 1 + dt * 2 * rollingSpeed / relaxLength;
            // Rolling carries sheared soil out behind the patch and brings in fresh soil.
            float stepped = shear.Length();
            shear /= relax;
            float limit = ShearLimit * table.ShearLength;
            float size = shear.Length();
            if (size > limit)
            {
                shear *= limit / size;
                size = limit;
            }
            state.Shear = shear;
            ScaleLoop(ref state, Mobilised(stepped, table.ShearLength), Mobilised(size, table.ShearLength));
        }
        var rules = new PointRules(sigma, shear, state.TurnShare, table);

        // Pass 2: pressure and shear over every wet run of every slice.
        var sums = new Sums();
        for (int s = 0; s < Slices; s++)
        {
            if (slices[s].WetCount == 0) continue;
            IntegrateSlice(table, in fan, dirs, tangents, in rules, in slices[s], SliceRadius(wheel, s), SliceOffset[s] * wheel.Width,
                SliceWeight[s] * wheel.Width, memory[s], overlap.Slice(s * Angles, Angles), normals.Slice(s * Angles, Angles),
                wetStart.Slice(s * Intervals, Intervals), wetEnd.Slice(s * Intervals, Intervals),
                bulge.Slice(s * Intervals, Intervals), ref sums);
        }

        // Normal stress is radial, so its torque about the hub comes only from the side slices' offset along the axle.
        Vector3 torque = Vector3.Cross(sums.PressureMoment, axle) + sums.SideMoment;
        Vector3 shearTorque = sums.ShearAxleMoment * axle + sums.ShearMomentDir + sums.ShearMomentTangent;
        Vector3 shearForce = sums.Shear;
        // Shear force per |B| at B's present direction, as a vector: its length is the secant G = |F_shear| / |B|.
        Vector3 gain = rules.ShearAlong * sums.GainTangent + (rules.ShearAcross * sums.ShearGain) * axle;
        Vector3 centreArm = sums.PressureArea > 0 ? sums.CentreSum / sums.PressureArea : radius * down;
        float meanPressure = sums.WetArea > 0 ? sums.PressureArea / sums.WetArea : 0;
        float sinkage = table.SoilShare(deepestOverall) + pit.DepthAt(ground.ToGrid(hub));

        // Shear strength along and across the tread, for the rule that soil carries shear only by the strength it had
        // when it was sheared.
        float strengthAlong = sums.Strength, strengthAcross = sums.Strength;

        // Grousers raise the shear limit along the tread by the soil wedges they cut.
        if (table.GrouserHeight > 0 && sums.WetArea > 0)
        {
            float count = contactLength / table.GrouserSpacing;
            if (table.GrouserSpacing < 2 * table.GrouserHeight) count *= 0.6f;   // close grousers share their soil
            float h = table.GrouserHeight;
            float grouserLimit = count * wheel.Width * h * (table.PassiveFactor * gravity * h + table.CohesiveFactor);
            strengthAlong += grouserLimit;
            gain += (grouserLimit * (sums.MobilisedPerShear / sums.WetArea) * rules.ShearAlong) * fan.Forward;
            if (rules.ShearSize > 0)
            {
                Vector3 fG = -(grouserLimit * (sums.Mobilised / sums.WetArea) * rules.ShearAlong) * fan.Forward;
                shearForce += fG;
                shearTorque += Vector3.Cross(contactArm, fG);
            }
        }

        // The sunk side of the wheel bulldozes soil when it slides sideways.
        if (sinkage > 0)
        {
            float bulldozeLimit = contactLength * sinkage * (table.PassiveFactor * gravity * sinkage + table.CohesiveFactor);
            strengthAcross += bulldozeLimit;
            float xa = MathF.Abs(shear.Y) * rules.InvShearLength;
            float mobilised = xa > 0 ? 1 - MathF.Exp(-xa) : 0;
            gain += (bulldozeLimit * MobilisedPerShear(xa, mobilised, rules.InvShearLength) * rules.ShearAcross) * axle;
            if (xa > 0)
            {
                Vector3 fB = -(bulldozeLimit * mobilised * MathF.Sign(shear.Y)) * axle;
                shearForce += fB;
                shearTorque += Vector3.Cross(centreArm, fB);
            }
        }

        // The strength the sheared soil was loaded at: slip that loads B adds its share at today's strength, rolling
        // brings in fresh soil, and the force never uses more strength than that. So strength gained while B stands
        // (pressed harder, sunk deeper, more soil to bulldoze) carries no shear until the soil is sheared again, and
        // the shear spring cannot give back more work than it took; strength lost acts at once.
        float strengthNow = rules.ShearAlong * rules.ShearAlong * strengthAlong + rules.ShearAcross * rules.ShearAcross * strengthAcross;
        float loaded = state.Strength;
        if (dt > 0)
        {
            float shareNow = Mobilised(shear.Length(), table.ShearLength);
            if (flipped || !(loaded > 0) || !(shareBefore > 0)) loaded = strengthNow;
            else if (shareStepped > shareBefore)
                loaded = (loaded * shareBefore + strengthNow * (shareStepped - shareBefore)) / shareStepped;
            loaded += (strengthNow - loaded) * (1 - 1 / relax);
            if (!(shareNow > 0)) loaded = strengthNow;
            state.Strength = loaded;
        }
        float held = loaded > 0 && strengthNow > loaded ? loaded / strengthNow : 1;
        shearForce *= held;
        shearTorque *= held;
        gain *= held;
        torque += shearTorque;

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
        result.ShearStiffness = gain.Length();
        result.ContactLength = contactLength;
        result.MeanPressure = meanPressure;
        result.Sinkage = sinkage;
        result.Slip = (vTread - vAlong) / slipScale * (vTread + vAlong >= 0 ? 1 : -1);
        result.Touching = true;

        if (dt > 0)
        {
            state.RollSide = Math.Clamp(sigma + vAlong * dt / (RollSideLength * relaxLength), -1, 1);

            // Digging: slip beyond 20 % throws soil out from under the wheel. The pit stays where it was dug; a new one
            // starts under the hub once the old one is out of reach. Deepening only lowers the ground, so it never
            // lifts the wheel, and leaving the pit means climbing its wall.
            float groundSpeed = (hubVelocity - Vector3.Dot(hubVelocity, groundNormal) * groundNormal).Length();
            float excess = MathF.Max(0, slip.Length() - DigSlip * MathF.Max(rollingSpeed, groundSpeed));
            float deeper = DigRate * excess * meanPressure / (meanPressure + DigPressure) * dt;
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
    private static void SampleSlice(GroundPatch ground, ReadOnlySpan<Vector3> gridDirs, Vector3 slicePoint, float r,
        float highest, in Pit pit, Span<float> overlap, Span<Vector3> normals, Span<bool> sampled)
    {
        Vector3 up = ground.Up;
        Vector3 local = ground.ToGrid(slicePoint);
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
            float height = ground.SampleGrid(at.X, at.Y, out float slopeX, out float slopeY)
                - pit.DepthAt(at, out float pitSlopeX, out float pitSlopeY);
            slopeX -= pitSlopeX;
            slopeY -= pitSlopeY;
            // Depth below the ground along its normal: vertical depth times cos of the slope.
            float d = (height - at.Z) / MathF.Sqrt(1 + slopeX * slopeX + slopeY * slopeY);
            overlap[k] = d;
            normals[k] = ground.NormalFromSlopes(slopeX, slopeY);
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
            if (sag > 0)
            {
                float slopeAtStart = d2 - d1 + 4 * sag;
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

    /// <summary>
    /// Pressure and shear of one slice, with Gauss points spread over each wet run itself, so a short contact on firm
    /// ground is integrated as finely as a deep one. A rolling run is cut where the pressure has a kink (the deepest
    /// point, where leading turns to trailing, and where the trailing tread leaves the soil), so the integral is
    /// smooth in the hub's position and the stiffness is its true derivative.
    /// </summary>
    private static void IntegrateSlice(PressureTable table, in Fan fan, ReadOnlySpan<Vector3> dirs, ReadOnlySpan<Vector3> tangents,
        in PointRules rules, in SliceContact contact, float r, float y, float sliceWidth, float mem,
        ReadOnlySpan<float> overlap, ReadOnlySpan<Vector3> normals,
        ReadOnlySpan<float> wetStart, ReadOnlySpan<float> wetEnd, ReadOnlySpan<float> bulge, ref Sums sums)
    {
        float sigma = rules.Sigma, absSigma = rules.AbsSigma;
        float deep = contact.Deepest, deepAt = contact.DeepestAt;
        float invSpan = contact.High > contact.Low ? 1 / (contact.High - contact.Low) : 0;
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

        Vector3 sideTangent = default, gainTangent = default, loadDir = default, stiffX = default, stiffY = default, stiffZ = default, shearDir = default, shearTangent = default;
        float sideLoad = 0, loadSum = 0, wetArea = 0, strengthSum = 0, gain = 0, mobilisedArea = 0, perShearArea = 0, shearSum = 0;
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
            // Every cut appears where a piece already ends (the deepest point or a run edge), and each piece gets the
            // same rule, so a new cut changes the sum continuously.
            int cutCount = 0;
            float leave = float.NaN;
            AddCut(cuts, ref cutCount, runStart, runEnd, deepAt);
            if (sigma != 0)
            {
                bool leadHigher = sigma > 0;
                leave = FindLevel(overlap, bulge, runStart, runEnd, deepAt, !leadHigher, leaveAt);
                AddCut(cuts, ref cutCount, runStart, runEnd, leave);
                if (mem > 0)
                {
                    AddCut(cuts, ref cutCount, runStart, runEnd, FindLevel(overlap, bulge, runStart, runEnd, deepAt, leadHigher, mem));
                    AddCut(cuts, ref cutCount, runStart, runEnd,
                        FindLevel(overlap, bulge, runStart, runEnd, deepAt, leadHigher, mem - memReach));
                    AddCut(cuts, ref cutCount, runStart, runEnd,
                        FindLevel(overlap, bulge, runStart, runEnd, deepAt, leadHigher, table.UnloadStopAt(memCurve)));
                }
                AddCut(cuts, ref cutCount, runStart, runEnd,
                    FindLevel(overlap, bulge, runStart, runEnd, deepAt, !leadHigher, table.UnloadStopAt(trail)));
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
                // Fully rolling, the tread behind the point where it left the soil carries nothing.
                if (absSigma >= 1 && mem <= 0 && !float.IsNaN(leave) && (0.5f * (from + to) - leave) * sigma < 0) continue;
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
                    if ((at - deepAt) * sigma < 0 && d < trailTop)
                    {
                        float pTrail = table.UnloadPressure(trail, d, trailMoves, out float slopeTrail);
                        p += (pTrail - p) * absSigma;
                        slope += (slopeTrail - slope) * absSigma;
                    }
                    p *= rules.SinkFactor;
                    slope *= rules.SinkFactor;

                    // Between two unit nodes the chord is short of unit length by sp (1 - sp) (1 - cos 13 deg) to first
                    // order; the remainder is below 5e-5.
                    float inv = 1 + sp * (1 - sp) * OneMinusCosStep;
                    Vector3 dir = (dirs[j] + (dirs[j + 1] - dirs[j]) * sp) * inv;

                    float load = p * dA;
                    loadDir += load * dir;
                    loadSum += load;

                    // In the wheel's plane the rim is pressed radially (Bekker). Along the axle the rim has no face, so
                    // there the soil pushes as its own surface does: the axle part of the ground normal. Without it a
                    // wheel sliding sideways onto rising ground was lifted by a force that took no work from its motion.
                    Vector3 g = normals[j] + (normals[j + 1] - normals[j]) * sp;
                    float side = Vector3.Dot(g, fan.Axle);
                    Vector3 tangent = (tangents[j] + (tangents[j + 1] - tangents[j]) * sp) * inv;
                    sideLoad += load * side;
                    sideTangent += (load * side) * tangent;

                    // Stiffness -dF/d(hub) = sum of slope dA e g^T, e = -dir + side axle the force's direction, kept as
                    // rows to project on the final normal.
                    Vector3 e = side * fan.Axle - dir;
                    float w = slope * dA;
                    stiffX += (w * e.X) * g;
                    stiffY += (w * e.Y) * g;
                    stiffZ += (w * e.Z) * g;

                    if (!(p > 0)) continue;
                    wetArea += dA;
                    // Shear displacement grows from entry to exit when rolling (j = 2 xi B), is uniform at rest (j = B).
                    float xi = invSpan > 0 ? (sigma >= 0 ? contact.High - at : at - contact.Low) * invSpan : 0.5f;
                    float lambda = 1 + absSigma * (2 * xi - 1);
                    float x = lambda * rules.ShearSize * rules.InvShearLength;
                    float mobilised = x > 0 ? 1 - MathF.Exp(-x) : 0;
                    float perShear = lambda * MobilisedPerShear(x, mobilised, rules.InvShearLength);
                    float strength = (rules.Cohesion * MathF.Min(1, p * (1 / CohesionRamp)) + p * rules.TanPhi) * dA;
                    gain += strength * perShear;
                    strengthSum += strength;
                    mobilisedArea += mobilised * dA;
                    perShearArea += perShear * dA;
                    float m = strength * mobilised;
                    shearDir += m * dir;
                    shearTangent += m * tangent;
                    gainTangent += (strength * perShear) * tangent;
                    shearSum += m;
                }
            }
        }

        // Per slice y, r and the shear direction are fixed, so forces and torques follow from these sums. The shear
        // force -m (along tangent + across axle) acts at y axle + rS dir; with dir x tangent = axle, axle x tangent =
        // -dir and dir x axle = -tangent its torque is m (-along rS axle + along y dir + across rS tangent).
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
        sums.ShearGain += gain;
        sums.GainTangent += gainTangent;
        sums.Mobilised += mobilisedArea;
        sums.MobilisedPerShear += perShearArea;
        if (rules.ShearSize > 0)
        {
            sums.Shear -= rules.ShearAlong * shearTangent + (rules.ShearAcross * shearSum) * fan.Axle;
            sums.ShearAxleMoment -= rules.ShearAlong * rShear * shearSum;
            sums.ShearMomentDir += (rules.ShearAlong * y) * shearDir;
            sums.ShearMomentTangent += (rules.ShearAcross * rShear) * shearTangent;
        }
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float MobilisedPerShear(float x, float mobilised, float invShearLength) =>
        invShearLength * (x > 1e-4f ? mobilised / x : 1 - 0.5f * x);

    /// <summary>Puts a cut inside the run into the sorted list, once.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void AddCut(Span<float> cuts, ref int count, float runStart, float runEnd, float at)
    {
        if (!(at > runStart && at < runEnd)) return;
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

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float Mobilised(float size, float shearLength) => 1 - MathF.Exp(-size / shearLength);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static float SizeFor(float mobilised, float shearLength) => -shearLength * MathF.Log(1 - mobilised);

    /// <summary>
    /// Moves the shear state by a slip, in terms of the mobilised share m = 1 - exp(-|B| / K) along B.
    /// <list type="bullet">
    /// <item>Slip that adds to B on fresh soil loads it along Janosi's curve, dm/ds = (1 - m) / K, as before.</item>
    /// <item>Slip against B unloads it plastically, by Dahl's law dm/ds = -(1 + m) / K: B shrinks (1 + m) / (1 - m)
    /// times faster. Solved exactly; past zero B loads the other way by only the slip that is left.</item>
    /// <item>Slip that adds to B again after an unloading reloads along the unloading curve turned end for end (Masing),
    /// back to where the unloading began and on along Janosi's curve from there.</item>
    /// </list>
    /// The loop closes, so shaking under a steady load does not walk the wheel downhill, and its area is the work the
    /// soil takes, which damps the shear spring.
    /// </summary>
    private static Vector2 ShearStep(ref ShearState state, Vector2 slip, float shearLength)
    {
        Vector2 shear = state.Shear;
        float size = shear.Length();
        Vector2 dir = size > 0 ? shear / size : Vector2.Zero;
        float along = Vector2.Dot(slip, dir) / shearLength;
        Vector2 aside = slip - along * shearLength * dir;
        float m = Mobilised(size, shearLength);
        float turn = state.TurnShare, reverse = state.ReverseShare;
        bool inLoop = reverse < turn - LoopTolerance;
        float newSize;
        if (!(size > 0))
        {
            newSize = 0;
            aside = slip;
            inLoop = false;
        }
        else if (along < 0)
        {
            // Unloading: from fresh soil, or turning back inside a loop, this is where the new loop begins.
            if (!inLoop || m > reverse + LoopTolerance) turn = m;
            float next = (Unload + m) * MathF.Exp(along) - Unload;
            if (next >= 0)
            {
                newSize = SizeFor(next, shearLength);
                reverse = next;
                inLoop = true;
            }
            else
            {
                newSize = -(-along - MathF.Log((Unload + m) / Unload)) * shearLength;   // the slip left after B reached zero
                inLoop = false;
            }
        }
        else if (inLoop && m < turn)
        {
            // Reloading inside the loop: the unloading curve from the turn, point-mirrored through the loop's middle.
            float travelled = -MathF.Log((Unload + reverse + turn - m) / (Unload + turn)) + along;
            float width = MathF.Log((Unload + turn) / (Unload + reverse));
            if (travelled <= width)
            {
                newSize = SizeFor(reverse + turn + Unload - (Unload + turn) * MathF.Exp(-travelled), shearLength);
            }
            else
            {
                newSize = SizeFor(turn, shearLength) + (travelled - width) * shearLength;
                inLoop = false;
            }
        }
        else
        {
            newSize = size + along * shearLength;
            inLoop = false;
        }

        Vector2 next2 = newSize * dir + aside;
        if (!inLoop)
        {
            float fresh = Mobilised(next2.Length(), shearLength);
            turn = reverse = fresh;
        }
        state.TurnShare = turn;
        state.ReverseShare = reverse;
        return next2;
    }

    /// <summary>Keeps the loop's ends in step when B's share changes by something other than slip.</summary>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void ScaleLoop(ref ShearState state, float before, float after)
    {
        if (after == before) return;
        if (!(before > 0) || !(after > 0))
        {
            state.TurnShare = state.ReverseShare = after > 0 ? after : 0;
            return;
        }
        float ratio = after / before;
        state.TurnShare = MathF.Min(state.TurnShare * ratio, 0.99999f);
        state.ReverseShare = MathF.Min(state.ReverseShare * ratio, state.TurnShare);
    }

    /// <summary>Bad input (NaN or infinite velocity or spin) must not stay in the state and spoil every later step.</summary>
    private static void KeepFinite(ref ShearState state)
    {
        if (!float.IsFinite(state.Shear.X) || !float.IsFinite(state.Shear.Y) || !float.IsFinite(state.Strength) || !float.IsFinite(state.TurnShare) || !float.IsFinite(state.ReverseShare))
        {
            state.Shear = default;
            state.Strength = default;
            state.TurnShare = state.ReverseShare = 0;
        }
        if (!float.IsFinite(state.RollSide)) state.RollSide = 0;
        if (!float.IsFinite(state.Dig) || !float.IsFinite(state.PitCentre.X) || !float.IsFinite(state.PitCentre.Y))
        {
            state.Dig = 0;
            state.PitCentre = default;
        }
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
            state.Shear = default;
            state.Strength = default;
            state.TurnShare = state.ReverseShare = 0;
            ForgetPitOutOfReach(ref state, ground, wheel, hub);
            KeepFinite(ref state);
        }
    }
}
