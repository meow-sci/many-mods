using System.Numerics;
using BepuPhysics;
using BepuPhysics.Collidables;
using BepuUtilities;
using KSA;
using MeowSci.OutOfOptions.Rovers.Physics;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>Where an obstacle comes from, for the rover's own use and for reports.</summary>
internal enum ObstacleSource : byte { Boulder, LooseBoulder, Pad, Static, Vehicle, Body }

/// <summary>What the adapter knows about obstacle i of the set beyond its shape.</summary>
internal struct ObstacleInfo
{
    public ObstacleSource Source;

    /// <summary>The game's clutter handle (static or body handle value) for a boulder, -1 otherwise.</summary>
    public int ClutterId;

    /// <summary>Static or body handle value of the collidable it belongs to, and its compound child (-1 for none).</summary>
    public int Handle, Child;

    /// <summary>Gap between its bounds and the nearest wheel's reach, metres (0 when they overlap).</summary>
    public float Distance;

    /// <summary>Size of its bounds in the physics frame's axes, metres.</summary>
    public Vector3 Extent;

    /// <summary>A loose body's centre of mass in the physics frame, before subtracting the rover's position.</summary>
    public Vector3 BodyCentre;
}

/// <summary>
/// The broad phase of docs/rovers/integration.md, "One step" 4: everything solid in the wheels' swept boxes that is
/// not terrain, our own body or another vehicle's copy of a launch pad, as convex shapes for the solver. Compounds are
/// taken child by child (a big compound through its own tree), hull vertices are copied once per shape and
/// <c>ShapesVersion</c>, and the nearest are kept when there are more than <see cref="ObstacleSet.MaxObstacles"/>.
/// Worker thread: no allocation after construction, no exceptions on purpose, no locks.
/// </summary>
internal sealed class ObstacleGather
{
    public const int CandidateCapacity = 64;
    public const int MaxWheels = 16;
    private const int MaxOtherPads = 64;
    private const int ArenaSize = 8192, MaxHullEntries = 256, MaxHullSlots = 4096;

    // Wheel boxes of this step, in the physics frame (absolute, not relative to the rover).
    private readonly Vector3[] _wheelMin = new Vector3[MaxWheels], _wheelMax = new Vector3[MaxWheels];
    private readonly Vector3[] _wheelCentre = new Vector3[MaxWheels];
    private readonly float[] _wheelReach = new float[MaxWheels];
    private int _wheels;
    private Vector3 _unionMin, _unionMax;

    // Candidates, kept nearest first; storage slots are reused as the list drops them.
    // One slot more than the list holds: a new candidate needs room before the list says whom it pushes out.
    private const int Slots = CandidateCapacity + 1;
    private readonly NearestList _nearest = new(CandidateCapacity);
    private readonly int[] _free = new int[Slots];
    private int _freeCount;
    private readonly TypedIndex[] _shape = new TypedIndex[Slots];
    private readonly RigidPose[] _pose = new RigidPose[Slots];
    private readonly ObstacleInfo[] _candidate = new ObstacleInfo[Slots];
    private readonly BodyVelocity[] _velocity = new BodyVelocity[Slots];
    private readonly float[] _inverseMass = new float[Slots];
    private readonly Matrix4x4[] _inverseInertia = new Matrix4x4[Slots];

    // The collidable being taken apart (for the big compound's child visitor).
    private ConstraintSim? _sim;
    private int _keep = -1;
    private VehicleUpdateState? _own; // only while suppressed pairs are to be passed over
    private RigidPose _parentPose;
    private ObstacleInfo _parentInfo;
    private BodyVelocity _parentVelocity;
    private float _parentInverseMass;
    private Matrix4x4 _parentInverseInertia;
    private TypedIndex _parentShape;
    private float _dt;

    private readonly int[] _otherPads = new int[MaxOtherPads];
    private int _otherPadCount, _ownPad = -1, _ownBody = -1;

    // Hull vertices by shape, valid for one ShapesVersion.
    private readonly Vector3[] _arena = new Vector3[ArenaSize];
    private readonly uint[] _hullKey = new uint[MaxHullEntries];
    private readonly int[] _hullStart = new int[MaxHullEntries], _hullCount = new int[MaxHullEntries];
    private readonly ulong[] _seen = new ulong[MaxHullSlots / 64];
    private int _arenaUsed, _hullEntries, _hullVersion = int.MinValue;

    /// <summary>Obstacle i of the set: where it comes from, clutter id, distance, size.</summary>
    public readonly ObstacleInfo[] Info = new ObstacleInfo[ObstacleSet.MaxObstacles];

    /// <summary>Shapes handed over this step by kind (index = <see cref="ShapeKind"/>).</summary>
    public readonly int[] KindCounts = new int[6];

    /// <summary>Of this step: shapes in the boxes, those past the limit, those of a kind not supported (meshes).</summary>
    public int Found { get; private set; }
    public int Dropped { get; private set; }
    public int Unsupported { get; private set; }

    /// <summary>Of this step: terrain statics and other vehicles' launch pad copies passed over.</summary>
    public int SkippedTerrain { get; private set; }
    public int SkippedPads { get; private set; }

    /// <summary>Hulls whose vertices did not fit the cache (left out).</summary>
    public int HullsTooBig { get; private set; }

    /// <summary>Of this step: body handle of the heaviest vehicle in the boxes (-1: none), also when it is not among the shapes kept.</summary>
    public int Heaviest { get; private set; }
    public float HeaviestInverseMass { get; private set; }

    /// <summary>Of this step: vehicles passed over because the game lets the two pass through each other.</summary>
    public int SkippedSuppressed { get; private set; }

    public int HullCacheEntries => _hullEntries;

    /// <summary>Wheels past <see cref="MaxWheels"/> in the last set of boxes: their ground and obstacles are not looked at.</summary>
    public int WheelsLeftOut { get; private set; }

    /// <summary>Wheel boxes are in.</summary>
    public int Wheels => _wheels;

    public void BeginWheels()
    {
        _wheels = 0;
        WheelsLeftOut = 0;
        _unionMin = new Vector3(float.MaxValue);
        _unionMax = new Vector3(float.MinValue);
    }

    /// <summary>
    /// A wheel's swept box: the hub now and after the step, grown by <paramref name="reach"/> (tread radius plus the
    /// suspension's travel). Positions in the physics frame.
    /// </summary>
    public void AddWheel(Vector3 hubNow, Vector3 hubNext, float reach)
    {
        if (_wheels == MaxWheels)
        {
            WheelsLeftOut++;
            return;
        }
        SweptBox.Wheel(hubNow, hubNext, reach, out Vector3 min, out Vector3 max);
        _wheelMin[_wheels] = min;
        _wheelMax[_wheels] = max;
        _wheelCentre[_wheels] = (hubNow + hubNext) * 0.5f;
        _wheelReach[_wheels] = reach + 0.5f * Vector3.Distance(hubNow, hubNext);
        _wheels++;
        _unionMin = Vector3.Min(_unionMin, min);
        _unionMax = Vector3.Max(_unionMax, max);
    }

    /// <summary>
    /// Fills <paramref name="set"/> with the obstacles in the wheel boxes, positions relative to
    /// <paramref name="origin"/> (the rover's centre of mass in the physics frame). With <paramref name="skipSuppressed"/>
    /// without vehicles whose contacts with ours are switched off, as another mod does to hold ours to them. Shapes of the
    /// vehicle <paramref name="keep"/> go first: it carries ours, and a crowd of others must not push it off the list.
    /// </summary>
    public void Gather(ConstraintSim sim, VehicleUpdateState own, Vector3 origin, ObstacleSet set, float dt, bool skipSuppressed = false,
        int keep = -1)
    {
        _keep = keep;
        Heaviest = -1;
        HeaviestInverseMass = float.MaxValue;
        _dt = dt;
        _own = skipSuppressed ? own : null;
        SkippedSuppressed = 0;
        set.Clear();
        Array.Clear(KindCounts);
        Found = Dropped = Unsupported = SkippedTerrain = SkippedPads = 0;
        _nearest.Clear();
        _freeCount = Slots;
        for (int i = 0; i < Slots; i++) _free[i] = Slots - 1 - i;
        if (_wheels == 0) return;
        _sim = sim;
        _ownBody = own.BepuHandles.Body.Value;
        _ownPad = own.BepuHandles.StaticObjectCollider is { } pad ? pad.Value : -1;
        _otherPadCount = 0;
        foreach (VehicleUpdateState other in sim.HandleToState.Values)
        {
            if (other == own || other.BepuHandles.StaticObjectCollider is not { } otherPad) continue;
            if (_otherPadCount < MaxOtherPads) _otherPads[_otherPadCount++] = otherPad.Value;
        }

        var broadPhase = sim.Simulation.BroadPhase;
        var statics = new LeafVisitor { Owner = this, Static = true };
        broadPhase.StaticTree.GetOverlaps(_unionMin, _unionMax, sim.BufferPool, ref statics);
        var active = new LeafVisitor { Owner = this, Static = false };
        broadPhase.ActiveTree.GetOverlaps(_unionMin, _unionMax, sim.BufferPool, ref active);

        Dropped = Math.Max(_nearest.Offered - _nearest.Count, 0);
        for (int i = 0; i < _nearest.Count && set.Count < ObstacleSet.MaxObstacles; i++)
        {
            int slot = _nearest.ItemAt(i);
            if (!TryHandOver(slot, origin, set)) continue;
            Info[set.Count - 1] = _candidate[slot];
            KindCounts[(int)set[set.Count - 1].Kind]++;
        }
        Dropped += _nearest.Count - set.Count;
        _sim = null;
    }

    private struct LeafVisitor : IBreakableForEach<int>
    {
        public ObstacleGather Owner;
        public bool Static;

        public bool LoopBody(int leaf)
        {
            Owner.OnLeaf(Static, leaf);
            return true;
        }
    }

    private struct ChildVisitor : IBreakableForEach<int>
    {
        public ObstacleGather Owner;

        public bool LoopBody(int child)
        {
            Owner.OnBigCompoundChild(child);
            return true;
        }
    }

    private void OnLeaf(bool fromStaticTree, int leaf)
    {
        ConstraintSim sim = _sim!;
        var broadPhase = sim.Simulation.BroadPhase;
        // Sleeping bodies live in the static tree too, so the mobility decides, not the tree.
        var collidable = fromStaticTree ? broadPhase.StaticLeaves[leaf] : broadPhase.ActiveLeaves[leaf];
        var info = new ObstacleInfo { ClutterId = -1, Child = -1 };
        if (collidable.Mobility == CollidableMobility.Static)
        {
            StaticHandle handle = collidable.StaticHandle;
            if (sim.IsTerrainStatic(handle))
            {
                SkippedTerrain++;
                return;
            }
            if (IsOtherPad(handle.Value))
            {
                SkippedPads++;
                return;
            }
            bool boulder = sim.ClutterStatics?.IsClutterStatic(handle) ?? false;
            info.Source = boulder ? ObstacleSource.Boulder : handle.Value == _ownPad ? ObstacleSource.Pad : ObstacleSource.Static;
            info.ClutterId = boulder ? handle.Value : -1;
            info.Handle = handle.Value;
            StaticReference s = sim.Simulation.Statics[handle];
            AddCollidable(s.Shape, s.Pose, info, default, 0, default);
            return;
        }

        BodyHandle body = collidable.BodyHandle;
        if (body.Value == _ownBody) return;
        if (_own != null && sim.HandleToState.TryGetValue(body, out VehicleUpdateState? other) && IsSuppressed(_own, other))
        {
            SkippedSuppressed++;
            return;
        }
        BodyReference b = sim.Simulation.Bodies[body];
        bool loose = sim.ClutterStatics?.TryGetClutterBody(body, out _) ?? false;
        info.Source = loose ? ObstacleSource.LooseBoulder : sim.HandleToState.ContainsKey(body) ? ObstacleSource.Vehicle : ObstacleSource.Body;
        info.ClutterId = loose ? body.Value : -1;
        info.Handle = body.Value;
        info.BodyCentre = b.Pose.Position;
        float inverseMass = b.Kinematic ? 0 : b.LocalInertia.InverseMass;
        Matrix4x4 inverseInertia = inverseMass > 0 ? WorldInverseInertia(b.LocalInertia.InverseInertiaTensor, b.Pose.Orientation) : default;
        AddCollidable(b.Collidable.Shape, b.Pose, info, b.Velocity, inverseMass, inverseInertia);
    }

    // As PhysicsBubble.AreContactsSuppressed: an exonerated pair collides again.
    private static bool IsSuppressed(VehicleUpdateState own, VehicleUpdateState other)
    {
        foreach (CollisionAvoidancePair pair in own.CollisionAvoidancePairs)
            if (pair.SuppressAllContacts && !pair.Exonerated && pair.Other(own) == other) return true;
        return false;
    }

    private bool IsOtherPad(int handle)
    {
        for (int i = 0; i < _otherPadCount; i++)
            if (_otherPads[i] == handle && handle != _ownPad)
                return true;
        return false;
    }

    private void AddCollidable(TypedIndex shape, in RigidPose pose, in ObstacleInfo info, in BodyVelocity velocity, float inverseMass,
        in Matrix4x4 inverseInertia)
    {
        if (!shape.Exists) return;
        Shapes shapes = ConstraintSim.ReadOnlyShapes;
        if (shape.Type == Compound.TypeId)
        {
            ref Compound compound = ref shapes.GetShape<Compound>(shape.Index);
            for (int i = 0; i < compound.Children.Length; i++)
            {
                ref CompoundChild child = ref compound.Children[i];
                Compound.GetWorldPose(child.AsPose(), pose, out RigidPose childPose);
                ObstacleInfo childInfo = info;
                childInfo.Child = i;
                if (child.ShapeIndex.Type == Compound.TypeId || child.ShapeIndex.Type == BigCompound.TypeId)
                {
                    Unsupported++; // compounds inside compounds: the game builds none
                    continue;
                }
                AddShape(child.ShapeIndex, childPose, childInfo, velocity, inverseMass, inverseInertia);
            }
            return;
        }
        if (shape.Type == BigCompound.TypeId)
        {
            // Through the compound's own tree: a building can have hundreds of children.
            ref BigCompound big = ref shapes.GetShape<BigCompound>(shape.Index);
            Quaternion inverse = Quaternion.Conjugate(pose.Orientation);
            Vector3 centre = Vector3.Transform((_unionMin + _unionMax) * 0.5f - pose.Position, inverse);
            var half = new Vector3(((_unionMax - _unionMin) * 0.5f).Length());
            _parentPose = pose;
            _parentInfo = info;
            _parentVelocity = velocity;
            _parentInverseMass = inverseMass;
            _parentInverseInertia = inverseInertia;
            _parentShape = shape;
            var visitor = new ChildVisitor { Owner = this };
            big.FindLocalOverlaps(centre - half, centre + half, _sim!.BufferPool, shapes, ref visitor);
            return;
        }
        AddShape(shape, pose, info, velocity, inverseMass, inverseInertia);
    }

    private void OnBigCompoundChild(int index)
    {
        ref BigCompound big = ref ConstraintSim.ReadOnlyShapes.GetShape<BigCompound>(_parentShape.Index);
        if ((uint)index >= (uint)big.Children.Length) return;
        ref CompoundChild child = ref big.Children[index];
        if (child.ShapeIndex.Type == Compound.TypeId || child.ShapeIndex.Type == BigCompound.TypeId)
        {
            Unsupported++;
            return;
        }
        Compound.GetWorldPose(child.AsPose(), _parentPose, out RigidPose childPose);
        ObstacleInfo info = _parentInfo;
        info.Child = index;
        AddShape(child.ShapeIndex, childPose, info, _parentVelocity, _parentInverseMass, _parentInverseInertia);
    }

    private void AddShape(TypedIndex shape, in RigidPose pose, ObstacleInfo info, in BodyVelocity velocity, float inverseMass,
        in Matrix4x4 inverseInertia)
    {
        if (!shape.Exists) return;
        if (KindOf(shape.Type) == null)
        {
            Unsupported++;
            return;
        }
        ConstraintSim.ReadOnlyShapes[shape.Type].ComputeBounds(shape.Index, pose, out Vector3 min, out Vector3 max);
        Vector3 extent = max - min;
        // A moving body is where its own motion takes it in the step, as our wheels are.
        if (velocity.Linear != Vector3.Zero || velocity.Angular != Vector3.Zero)
            SweptBox.Moving(ref min, ref max, velocity.Linear, velocity.Angular, info.BodyCentre, _dt);
        float distance = float.MaxValue;
        for (int w = 0; w < _wheels; w++)
        {
            if (!SweptBox.Overlaps(min, max, _wheelMin[w], _wheelMax[w])) continue;
            Vector3 nearest = Vector3.Clamp(_wheelCentre[w], min, max);
            distance = MathF.Min(distance, MathF.Max(Vector3.Distance(nearest, _wheelCentre[w]) - _wheelReach[w], 0));
        }
        if (distance == float.MaxValue) return;
        Found++;
        info.Distance = distance;
        if (info.Source == ObstacleSource.Vehicle)
        {
            if (inverseMass > 0 && inverseMass < HeaviestInverseMass) (Heaviest, HeaviestInverseMass) = (info.Handle, inverseMass);
            if (info.Handle == _keep) distance = -1;
        }
        info.Extent = extent;
        if (_freeCount == 0) return;
        int slot = _free[--_freeCount];
        _shape[slot] = shape;
        _pose[slot] = pose;
        _candidate[slot] = info;
        _velocity[slot] = velocity;
        _inverseMass[slot] = inverseMass;
        _inverseInertia[slot] = inverseInertia;
        _nearest.Offer(distance, slot, out int released);
        if (released >= 0) _free[_freeCount++] = released;
    }

    private static ShapeKind? KindOf(int type)
    {
        if (type == Sphere.TypeId) return ShapeKind.Sphere;
        if (type == Capsule.TypeId) return ShapeKind.Capsule;
        if (type == Box.TypeId) return ShapeKind.Box;
        if (type == Cylinder.TypeId) return ShapeKind.Cylinder;
        if (type == ConvexHull.TypeId) return ShapeKind.Hull;
        if (type == Triangle.TypeId) return ShapeKind.Triangle;
        return null;
    }

    private bool TryHandOver(int slot, Vector3 origin, ObstacleSet set)
    {
        TypedIndex index = _shape[slot];
        Shapes shapes = ConstraintSim.ReadOnlyShapes;
        ref RigidPose pose = ref _pose[slot];
        var shape = new ConvexShape
        {
            Position = pose.Position - origin,
            Orientation = pose.Orientation,
            Velocity = _velocity[slot].Linear,
            AngularVelocity = _velocity[slot].Angular,
            InverseMass = _inverseMass[slot],
            InverseInertia = _inverseInertia[slot],
            // The game has no friction per static surface; the wheel's own rock grip decides (physics.md, "Obstacles").
            Grip = 1,
            Id = IdOf(_candidate[slot]),
        };
        if (shape.InverseMass > 0 && _candidate[slot].Child >= 0)
        {
            // Children have separate geometry and grip ids but their parent has only one velocity and inertia.
            shape.BodyId = _candidate[slot].Handle + 1;
            shape.BodyOffset = pose.Position - _candidate[slot].BodyCentre;
        }
        int type = index.Type;
        if (type == Sphere.TypeId)
        {
            shape.Kind = ShapeKind.Sphere;
            shape.HalfSize = new Vector3(shapes.GetShape<Sphere>(index.Index).Radius, 0, 0);
        }
        else if (type == Capsule.TypeId)
        {
            ref Capsule c = ref shapes.GetShape<Capsule>(index.Index);
            shape.Kind = ShapeKind.Capsule;
            shape.HalfSize = new Vector3(c.Radius, c.HalfLength, 0);
        }
        else if (type == Cylinder.TypeId)
        {
            ref Cylinder c = ref shapes.GetShape<Cylinder>(index.Index);
            shape.Kind = ShapeKind.Cylinder;
            shape.HalfSize = new Vector3(c.Radius, c.HalfLength, 0);
        }
        else if (type == Box.TypeId)
        {
            ref Box b = ref shapes.GetShape<Box>(index.Index);
            shape.Kind = ShapeKind.Box;
            shape.HalfSize = new Vector3(b.HalfWidth, b.HalfHeight, b.HalfLength);
        }
        else if (type == Triangle.TypeId)
        {
            ref Triangle t = ref shapes.GetShape<Triangle>(index.Index);
            Span<Vector3> corners = [t.A, t.B, t.C];
            shape.Kind = ShapeKind.Triangle;
            shape.FirstVertex = set.AddVertices(corners);
            shape.VertexCount = 3;
        }
        else if (type == ConvexHull.TypeId)
        {
            ReadOnlySpan<Vector3> vertices = HullVertices(index);
            if (vertices.IsEmpty) return false;
            shape.Kind = ShapeKind.Hull;
            shape.FirstVertex = set.AddVertices(vertices);
            shape.VertexCount = vertices.Length;
        }
        else
        {
            return false;
        }
        return set.TryAdd(shape);
    }

    /// <summary>Stable from step to step for the same shape: kind of collidable, handle and child.</summary>
    private static int IdOf(in ObstacleInfo info)
    {
        bool body = info.Source is ObstacleSource.LooseBoulder or ObstacleSource.Vehicle or ObstacleSource.Body;
        return (body ? 1 << 30 : 0) | ((info.Handle & 0x3FFFF) << 12) | ((info.Child + 1) & 0xFFF);
    }

    private ReadOnlySpan<Vector3> HullVertices(TypedIndex index)
    {
        int version = GameAccess.ShapesVersion();
        if (version != _hullVersion || version == GameAccess.NoVersion)
        {
            _hullVersion = version;
            _hullEntries = 0;
            _arenaUsed = 0;
        }
        for (int i = 0; i < _hullEntries; i++)
            if (_hullKey[i] == index.Packed)
                return _arena.AsSpan(_hullStart[i], _hullCount[i]);

        ref ConvexHull hull = ref ConstraintSim.ReadOnlyShapes.GetShape<ConvexHull>(index.Index);
        int slots = hull.Points.Length * Vector<float>.Count;
        if (slots > MaxHullSlots)
        {
            HullsTooBig++;
            return default;
        }
        if (_hullEntries == MaxHullEntries || _arenaUsed + slots > ArenaSize)
        {
            _hullEntries = 0;
            _arenaUsed = 0;
        }
        Array.Clear(_seen, 0, (slots + 63) / 64);
        int start = _arenaUsed, count = 0;
        // Only points on a face are vertices; the last bundle's unused lanes are not.
        for (int face = 0; face < hull.FaceToVertexIndicesStart.Length; face++)
        {
            hull.GetVertexIndicesForFace(face, out var indices);
            for (int k = 0; k < indices.Length; k++)
            {
                HullVertexIndex vertex = indices[k];
                int flat = vertex.BundleIndex * Vector<float>.Count + vertex.InnerIndex;
                if ((uint)flat >= (uint)slots) continue;
                ulong bit = 1UL << (flat & 63);
                if ((_seen[flat >> 6] & bit) != 0) continue;
                _seen[flat >> 6] |= bit;
                hull.GetPoint(vertex, out _arena[start + count]);
                count++;
            }
        }
        _arenaUsed += count;
        _hullKey[_hullEntries] = index.Packed;
        _hullStart[_hullEntries] = start;
        _hullCount[_hullEntries] = count;
        _hullEntries++;
        return _arena.AsSpan(start, count);
    }

    private static Matrix4x4 WorldInverseInertia(in Symmetric3x3 local, Quaternion orientation)
    {
        var l = new Matrix4x4(local.XX, local.YX, local.ZX, 0, local.YX, local.YY, local.ZY, 0, local.ZX, local.ZY, local.ZZ, 0, 0, 0, 0, 1);
        var r = Matrix4x4.CreateFromQuaternion(orientation);
        // System.Numerics uses row vectors: a world vector v maps to local as v * R^T, so I_world = R^T I R in that convention.
        return Matrix4x4.Transpose(r) * l * r;
    }
}
