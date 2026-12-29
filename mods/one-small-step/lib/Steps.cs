using System.Numerics;
using System.Runtime.CompilerServices;
using Brutal.Numerics;
using KSA;
using MeowSci.ProjectedDecals;

namespace MeowSci.OneSmallStepLib;

public static partial class Footprints
{
    // Renderables can be replaced on reload. Weak keys also let boarded or removed kittens disappear.
    private static readonly ConditionalWeakTable<KittenRenderable, Gait> Walkers = new();
    private sealed class Gait
    {
        public readonly int LeftAnkle, LeftToe, RightAnkle, RightToe;
        public readonly bool HasBoots;
        public Foot Left, Right;
        public Jump Jump;
        public Impact Impact;
        public ulong Frame = ulong.MaxValue;
        public Celestial? Body;

        public Gait(KittenRenderable model)
        {
            HasBoots = model.TryFindBoneIndex("Ankle_L", out LeftAnkle)
                && model.TryFindBoneIndex("Toes_L", out LeftToe)
                && model.TryFindBoneIndex("Ankle_R", out RightAnkle)
                && model.TryFindBoneIndex("Toes_R", out RightToe);
        }
    }

    private static long _left, _right, _rejected, _landings;
    private static int _previousTile, _lastScuff;
    private static long _scuffs;
    private static float _downward, _sideways;

    // Post-animation. Only read the published pose and locomotion result, never solver buffers.
    private static void AfterPose(KittenEva __instance, IViewport viewport)
    {
        if (!Enabled || !ReferenceEquals(viewport, Program.MainViewport) || Program.EditorFlag) return;
        using var cpu = Profile.Cpu(0);
        try
        {
            var eva = __instance;
            var motion = eva.LocomotionState;
            if (eva.Parent is not Celestial body) return;
            CheckWorld();
            KittenRenderable model = eva.Renderable;
            Gait gait = Walkers.GetValue(model, static m => new Gait(m));
            if (!gait.HasBoots || gait.Frame == Program.FrameNumber) return;
            if (gait.Body != body)
            {
                gait.Body = body;
                gait.Left = gait.Right = default;
                gait.Jump = default;
                gait.Impact = default;
            }
            gait.Frame = Program.FrameNumber;
            if (eva.Situation.HasOceanContact() || eva.Situation.IsOnRails())
            {
                gait.Jump = default;
                gait.Impact = default;
                return;
            }
            bool grounded = motion.Mode == LocomotionMode.Grounded;
            bool contact = eva.Situation.HasTerrainContact();
            bool flight = motion.Mode is LocomotionMode.Airborne or LocomotionMode.Mmu;
            if (flight && !contact)
                gait.Impact.Air(Pack(eva.GetSurfaceVelocityCci().Transform(body.GetCci2Ccf())));
            else if (motion.Mode == LocomotionMode.Tumbling)
            {
                gait.Jump = default;
                if (contact && gait.Impact.Consume(out var incoming))
                    Disturb(eva, body, incoming, motion.UprightAlignment, motion.FaceDownAlignment);
                return;
            }
            else if (!flight) gait.Impact = default;

            if (gait.Jump.Touchdown(motion.JumpFiredTime, motion.JumpFired,
                flight, grounded, contact,
                grounded && contact && motion.UprightAlignment >= MathF.Cos(KittenLocomotionTuning.Current.FeetDownTiltDeg * (MathF.PI/180)), motion.LiftoffTime))
            {
                Land(eva, body, gait);
                return;
            }
            if (!grounded || !contact || motion.JumpFired || eva.AnimJumpChainStage != JumpChainStage.None
                || motion.GroundSpeed < KittenLocomotionTuning.Current.IdleSpeedThreshold) return;
            bool sprint = eva.GetSprintInput();
            Sample(eva, body, ref gait.Left, gait.LeftAnkle, gait.LeftToe, sprint, left: true);
            Sample(eva, body, ref gait.Right, gait.RightAnkle, gait.RightToe, sprint, left: false);
        }
        catch (Exception ex) { Fault(ex); }
    }

    private static void Disturb(KittenEva eva, Celestial body, Vector3 incoming, float upright, float faceDown)
    {
        doubleQuat ccf = body.GetCce2Ccf();
        doubleQuat rotation = doubleQuat.Concatenate(eva.Body2Cce, ccf);
        double3 origin = eva.GetPositionCce().Transform(ccf);
        // Point the broad end towards the helmet. When inverted the body axis
        // is nearly vertical, so use the facing vector to orient the dent.
        double3 axis = Math.Abs(upright) > .80f ? new(1,0,0) : new(0,0,-1);
        if (!Project(body,origin,axis.Transform(rotation),12,out var surface))
        {
            _rejected++;
            return;
        }
        Print mark = Impact.Shape(surface, incoming, upright, faceDown, Random.Shared.Next(4 * Print.WearPatterns),
            out _downward, out _sideways);
        if (!mark.Valid || (_downward < .20f && _sideways < .55f)) return;
        _trail.Add(mark);
        _lastScuff = mark.Tile;
        _scuffs++;
        _distantBody = null;
        DecalPassHook.Active = true;
    }

    private static void Land(KittenEva eva, Celestial body, Gait gait)
    {
        if (Limit < 2) return;
        var model = eva.Renderable;
        double3 left = double3.Unpack(model.GetBoneAsmbOffset(gait.LeftAnkle)+model.GetBoneAsmbOffset(gait.LeftToe))*.5;
        double3 right = double3.Unpack(model.GetBoneAsmbOffset(gait.RightAnkle)+model.GetBoneAsmbOffset(gait.RightToe))*.5;
        // Keep the animated midpoint and stance width. Use the body's forward axis as
        // the boots can still be pitching during the first frame of contact.
        doubleQuat ccf = body.GetCce2Ccf();
        doubleQuat rotation = doubleQuat.Concatenate(eva.Body2Cce, ccf);
        double3 origin = eva.GetPositionCce().Transform(ccf);
        double3 forward = new double3(1,0,0).Transform(rotation);
        double3 side = new double3(0,1,0);
        double offset = Math.Max(0, .095 - (right.Y-left.Y)*.5);
        double3 l = origin + eva.PosAsmbToBody(left-side*offset).Transform(rotation);
        double3 r = origin + eva.PosAsmbToBody(right+side*offset).Transform(rotation);
        if (!Project(body,l,forward,-Print.Landing,out Print a) || !Project(body,r,forward,Print.Landing,out Print b))
        {
            _rejected++;
            return;
        }
        _trail.Add(a);
        _trail.Add(b);
        gait.Left = gait.Right = default;
        gait.Left.Moved(a.Centre);
        gait.Right.Moved(b.Centre);
        _left++; _right++; _landings++;
        _distantBody = null;
        DecalPassHook.Active = true;
    }

    private static void Sample(KittenEva eva, Celestial body, ref Foot foot, int ankleIndex, int toeIndex, bool sprint, bool left)
    {
        float3 ankle = eva.Renderable.GetBoneAsmbOffset(ankleIndex);
        float3 toe = eva.Renderable.GetBoneAsmbOffset(toeIndex);
        if (!foot.Planted(ankle.X, ankle.Z, toe.Z, toe.X-ankle.X, sprint)) return;

        doubleQuat cceToCcf = body.GetCce2Ccf();
        doubleQuat rotation = doubleQuat.Concatenate(eva.Body2Cce, cceToCcf);
        double3 boot = eva.GetPositionCce().Transform(cceToCcf)
            + eva.PosAsmbToBody(double3.Unpack(ankle+toe)*.5).Transform(rotation);
        int tile = Impressions.Pick(Random.Shared, FullPercent, _previousTile);
        if (!Project(body, boot, double3.Unpack(toe-ankle).Transform(rotation), (sbyte)(left ? -tile : tile), out var print))
        {
            _rejected++;
            return;
        }
        if (!foot.Moved(print.Centre)) return;
        _previousTile = tile;
        _trail.Add(print);
        if (left) _left++; else _right++;
        _distantBody = null;
        DecalPassHook.Active = true;
    }

    private static bool Project(Celestial body, double3 boot, double3 heading, sbyte tile, out Print print)
    {
        print = default;
        double3 up = double3.Normalize(boot);
        double3 centre = Surface(body, up);
        // The midpoint lies a few cm above the sole. Reject elevated static objects and badly mismatched terrain.
        double clearance = double3.Dot(boot-centre,up);
        if (tile >= 12 ? !(clearance is > -.10 and < .88) : !(Math.Abs(clearance-.04) < .16)) return false;
        var point = new Point(centre.X, centre.Y, centre.Z);

        // Sample the terrain gradient only on a new contact. TerrainPatchMirror is debug-only in 6121.
        double3 right = double3.Normalize(double3.Cross(heading, up));
        double3 ahead = double3.Cross(up, right);
        double3 dx = Surface(body, double3.Normalize(centre + right*.2)) - centre;
        double3 dy = Surface(body, double3.Normalize(centre + ahead*.2)) - centre;
        double3 normal = double3.Normalize(double3.Cross(dx,dy));
        double3 tangent = double3.Normalize(heading-normal*double3.Dot(heading,normal));
        print = new Print(body.Id, point, Pack(tangent), Pack(normal), tile, tile >= 12 ? (byte)1 : (byte)0);
        return print.Valid;
    }

    private static double3 Surface(Celestial body, double3 direction) =>
        direction * (body.MeanRadius + body.GetTerrainHeightFromDirCcf(direction));

    private static Vector3 Pack(double3 p) => new((float)p.X,(float)p.Y,(float)p.Z);
}
