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

    private static long _left, _right, _rejected;
    private static int _previousTile;

    // Post-animation. Only read the published pose and locomotion result, never solver buffers.
    private static void AfterPose(KittenEva __instance, IViewport viewport)
    {
        if (!Enabled || !ReferenceEquals(viewport, Program.MainViewport) || Program.EditorFlag) return;
        using var cpu = Profile.Cpu(0);
        try
        {
            var eva = __instance;
            var motion = eva.LocomotionState;
            if (motion.Mode != LocomotionMode.Grounded || motion.JumpFired || eva.AnimJumpChainStage != JumpChainStage.None
                || motion.GroundSpeed < KittenLocomotionTuning.Current.IdleSpeedThreshold
                || !eva.Situation.HasTerrainContact() || eva.Situation.HasOceanContact() || eva.Situation.IsOnRails()
                || eva.Parent is not Celestial body) return;

            CheckWorld();
            KittenRenderable model = eva.Renderable;
            Gait gait = Walkers.GetValue(model, static m => new Gait(m));
            if (!gait.HasBoots || gait.Frame == Program.FrameNumber) return;
            if (gait.Body != body)
            {
                gait.Body = body;
                gait.Left = gait.Right = default;
            }
            gait.Frame = Program.FrameNumber;
            bool sprint = eva.GetSprintInput();
            Sample(eva, body, ref gait.Left, gait.LeftAnkle, gait.LeftToe, sprint, left: true);
            Sample(eva, body, ref gait.Right, gait.RightAnkle, gait.RightToe, sprint, left: false);
        }
        catch (Exception ex) { Fault(ex); }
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
        double3 up = double3.Normalize(boot);
        double3 centre = Surface(body, up);
        // The midpoint lies a few cm above the sole. Reject elevated static objects and badly mismatched terrain.
        if (!(Math.Abs(double3.Dot(boot-centre,up)-.04) < .16)) { _rejected++; return; }
        var point = new Point(centre.X, centre.Y, centre.Z);
        if (!foot.Moved(point)) return;

        // Sample the terrain gradient only on a new contact. TerrainPatchMirror is debug-only in 6121.
        double3 heading = double3.Unpack(toe-ankle).Transform(rotation);
        double3 right = double3.Normalize(double3.Cross(heading, up));
        double3 ahead = double3.Cross(up, right);
        double3 dx = Surface(body, double3.Normalize(centre + right*.2)) - centre;
        double3 dy = Surface(body, double3.Normalize(centre + ahead*.2)) - centre;
        double3 normal = double3.Normalize(double3.Cross(dx,dy));
        double3 tangent = double3.Normalize(heading-normal*double3.Dot(heading,normal));
        int tile = Impressions.Pick(Random.Shared, FullPercent, _previousTile);
        var print = new Print(body.Id, point, Pack(tangent), Pack(normal), (sbyte)(left ? -tile : tile));
        if (!print.Valid) { _rejected++; return; }
        _previousTile = tile;
        _trail.Add(print);
        _nearBody = null;
        if (left) _left++; else _right++;
        DecalPassHook.Active = true;
    }

    private static double3 Surface(Celestial body, double3 direction) =>
        direction * (body.MeanRadius + body.GetTerrainHeightFromDirCcf(direction));

    private static Vector3 Pack(double3 p) => new((float)p.X,(float)p.Y,(float)p.Z);
}
