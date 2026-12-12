using System.Runtime.CompilerServices;
using Brutal.Numerics;
using KSA;

namespace SkyFawkes.Rendering;

/// <summary>
/// Gives the kittens on a craft's seats a shape for the gas. A seated kitten is an animated character and no part
/// model, so the game's gatherer passes it over and the gas would flow through one that rides outside. Here it is a few
/// balls round its bones, in the pose it is drawn in. One inside a cabin gets them too: they are inside a closed hull.
/// </summary>
internal static class CrewShapes
{
    /// <summary>How far a bone moves before the pose is taken anew, m: breathing and looking about must not have the
    /// craft voxelized and its gas solved over and over.</summary>
    private const double PoseTolerance = 0.08;

    /// <summary>Bones of the game's kitten, and the radius of the body there in its suit, m. The first is the helmet, or
    /// the head when there is none.</summary>
    private static readonly (string Bone, double Radius)[] Balls =
    [
        ("JawJoint_M", 0.34), ("Chest_M", 0.17), ("Spine1_M", 0.17), ("Root_M", 0.17),
        ("Shoulder_L", 0.09), ("Elbow_L", 0.08), ("Wrist_L", 0.07), ("MiddleFinger1_L", 0.07),
        ("Shoulder_R", 0.09), ("Elbow_R", 0.08), ("Wrist_R", 0.07), ("MiddleFinger1_R", 0.07),
        ("Hip_L", 0.11), ("Knee_L", 0.09), ("Ankle_L", 0.08), ("Toes_L", 0.08),
        ("Hip_R", 0.11), ("Knee_R", 0.09), ("Ankle_R", 0.08), ("Toes_R", 0.08),
    ];

    private sealed class Pose
    {
        /// <summary>Index of each bone, -1 for one this character lacks.</summary>
        public readonly int[] Bones = new int[Balls.Length];

        /// <summary>Where they are in the axes of the seat's part.</summary>
        public readonly double3[] Points = new double3[Balls.Length];
    }

    private static readonly ConditionalWeakTable<KittenRenderable, Pose> Poses = new();

    private static MeshReference? _ball;

    /// <summary>True while the mod's own voxelizer collects a craft: the game's collections are left as they are.</summary>
    internal static bool Gathering;

    /// <summary>False only to see what the kittens change, for tests.</summary>
    internal static bool Enabled = true;

    /// <summary>Kittens found by the last collection.</summary>
    internal static int Last { get; private set; }

    /// <summary><c>AeroVoxelSourceGatherer.Gather</c> postfix.</summary>
    internal static void Add(PartTree tree, AeroVoxelSources sources)
    {
        if (!Gathering) return;
        Last = 0;
        if (!Enabled) return;
        Span<IVASeat> seats = tree.Modules.Get<IVASeat>();
        for (int i = 0; i < seats.Length; i++)
        {
            IVASeat seat = seats[i];
            // There is a character from the first time it was drawn.
            if (seat.AssignedKittenHash == KeyHash.Zero || seat.Renderable is not { } kitten) continue;
            if (!Poses.TryGetValue(kitten, out Pose? pose)) Poses.Add(kitten, pose = Find(kitten));
            Follow(seat, pose);
            _ball ??= ModLibrary.Get<MeshReference>("SphereLowPoly");
            double4x4 toCraft = seat.Parent.ComputeMatrixAsmb2VehicleAsmb();
            for (int k = 0; k < Balls.Length; k++)
            {
                if (pose.Bones[k] < 0) continue;
                double radius = Balls[k].Radius;
                double3 at = Transform(pose.Points[k], in toCraft);
                sources.AddBounds(at - new double3(radius), at + new double3(radius));
                sources.AddMesh(_ball, double4x4.CreateScale(radius) * double4x4.CreateTranslation(at));
            }

            Last++;
        }
    }

    private static double3 Transform(double3 p, in double4x4 m) => m.X.XYZ * p.X + m.Y.XYZ * p.Y + m.Z.XYZ * p.Z + m.W.XYZ;

    private static Pose Find(KittenRenderable kitten)
    {
        var pose = new Pose();
        for (int k = 0; k < Balls.Length; k++)
        {
            pose.Bones[k] = kitten.TryFindBoneIndex(Balls[k].Bone, out int bone) ? bone : -1;
            pose.Points[k] = new double3(double.MaxValue);
        }

        return pose;
    }

    private static void Follow(IVASeat seat, Pose pose)
    {
        float3 offset = KittenLocomotionTuning.Current.SeatedOffset;
        bool moved = false;
        for (int k = 0; k < Balls.Length && !moved; k++)
        {
            moved = pose.Bones[k] >= 0 && seat.GetSeatedBonePointAsmb(in offset, pose.Bones[k]) is { } point
                && !((point - pose.Points[k]).Length() < PoseTolerance);
        }

        if (!moved) return;
        for (int k = 0; k < Balls.Length; k++)
        {
            if (pose.Bones[k] >= 0 && seat.GetSeatedBonePointAsmb(in offset, pose.Bones[k]) is { } point) pose.Points[k] = point;
        }
    }
}
