using System.Numerics;
using BepuPhysics;
using BepuPhysics.Collidables;
using BepuPhysics.CollisionDetection;
using BepuPhysics.Constraints;
using BepuUtilities;
using BepuUtilities.Memory;
using Brutal.Numerics;
using OutOfOptions.Lifeline;

internal static partial class Checks
{
    static partial void CompareRevision();

    static void Main()
    {
        CompareRevision();
        WarpChecks();
        Check(Lifelines.InitialReach == 25 && Lifelines.WithinReach(25) &&
            !Lifelines.WithinReach(Math.BitIncrement(25d)), "initial reach includes exactly 25 m");
        Lifelines.InitialReach = 10;
        Check(Lifelines.SearchRadius == 11 && !Lifelines.WithinReach(10.01) &&
            Line.Reel(40,40,1) == 40,"shorter reach leaves existing reels alone");
        Lifelines.InitialReach = 999;
        Check(Lifelines.InitialReach == 50 && Lifelines.SlackLimit(49.25) == .75f &&
            Lifelines.SlackLimit(50) == 0, "reach and slack respect reel capacity");
        Lifelines.InitialReach = 0;
        Check(Lifelines.InitialReach == 1,"reach lower bound");
        Lifelines.InitialReach = Lifelines.DefaultReach;
        var assets = System.Xml.Linq.XDocument.Load(Path.Combine(AppContext.BaseDirectory,"OutOfLifeline.xml"));
        foreach (var mm in new[] { 250, 500, 1000, 2000 })
        {
            var part = assets.Descendants("Part").Single(p => (string?)p.Attribute("Id") == $"OutOfOptions_TetherAnchor{mm}");
            var box = part.Descendants("Box").Single();
            Check(part.Descendants("Flags").Single().Value == "ToSurface" &&
                (double)box.Element("LengthY")!.Attribute("M")! == mm / 1000d &&
                (double)box.Element("LocationAsmb")!.Attribute("Z")! == -.092,
                $"surface mount and bar centre for {mm} mm");
        }
        HardwareChecks();
        var cable = new Cable();
        cable.Step(new float3(3,0,0), 6, .016f);
        float length = 0;
        for (int i = 1; i <= Cable.N; i++) length += (cable.Nodes[i] - cable.Nodes[i-1]).Length();
        Check(Math.Abs(length - 6) < .001f, "slack deploys at paid length");
        var start = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; ++i)
        {
            var end = new float3(MathF.Sin(i*.004f)*8,MathF.Cos(i*.003f),0);
            cable.Step(end, 6, 1f/60);
            foreach (var node in cable.Nodes)
                if (!(node.Length() < 10)) throw new Exception("unbounded node");
        }
        long bytes = GC.GetAllocatedBytesForCurrentThread() - start;
        Check(bytes == 0, $"10000 sleeve updates allocated {bytes} bytes");
        cable.Step(new float3(9,0,0), 6, .016f);
        Check(cable.Nodes[Cable.N/2].X == 4.5f && cable.Nodes[Cable.N].X == 9, "straight under tension");
        PacketChecks();
        MotionChecks();
        SamplerChecks();
        CableChecks();
        var pool = new BufferPool();
        using (var sim = Simulation.Create(pool, new Contacts(), new Integrator(), new SolveDescription(8,1)))
        {
            var sphere = new Sphere(.2f);
            var shape = sim.Shapes.Add(sphere);
            BodyHandle Add(float x, float mass) => sim.Bodies.Add(BodyDescription.CreateDynamic(
                new RigidPose(new Vector3(x,0,0)), sphere.ComputeInertia(mass), new CollidableDescription(shape,.01f), new BodyActivityDescription(-1)));
            var a = Add(0,30);
            var b = Add(3,1000);
            var suit = sim.Bodies[a];
            var ship = sim.Bodies[b];
            suit.Velocity.Linear.X = -3;
            float peak = 0, velocity = 0;
            for (int i = 0; i < 360; ++i)
            {
                if (i >= 120) ship.Velocity.Linear.X += 60f/60;
                var limit = Tension.Limit(default,default,5,new SpringSettings(4,.24f));
                var stop = Tension.Limit(default,default,5.18f,new SpringSettings(35,1));
                var h1 = sim.Solver.Add(a,b,in limit);
                var h2 = sim.Solver.Add(a,b,in stop);
                sim.Timestep(1f/60);
                sim.Solver.Remove(h2);
                sim.Solver.Remove(h1);
                float d = Vector3.Distance(suit.Pose.Position,ship.Pose.Position);
                peak = Math.Max(peak,d);
                if (i==20) Check(Math.Abs(suit.Velocity.Linear.X+3)<.001f, "no pull while slack");
                if (i == 119)
                {
                    float momentum = suit.Velocity.Linear.X*30 + ship.Velocity.Linear.X*1000;
                    Check(Math.Abs(momentum + 90) < .01f, "equal and opposite momentum transfer");
                }
                if (i<120) velocity = Math.Max(velocity,suit.Velocity.Linear.X);
            }
            Check(velocity > .3f, $"outward jetpack burst rebounds at {velocity:F3} m/s");
            Check(peak < 5.25f && peak > 5, $"60 m/s² sustained acceleration, peak separation {peak:F3} m");
            // Two unequal lines must constrain the same body independently.
            // Start with the short line second to catch order-dependent priority.
            var c = Add(70,30);
            var d2 = Add(73,1000);
            var moving = sim.Bodies[c];
            var towing = sim.Bodies[d2];
            moving.Velocity.Linear.X = -4;
            float shortPeak = 0;
            for (int i = 0; i < 100; ++i)
            {
                var soft = new SpringSettings(4,.24f);
                var longer = Tension.Limit(default,new Vector3(.2f,0,0),8,soft);
                var shorter = Tension.Limit(default,default,4,soft);
                var h1 = sim.Solver.Add(c,d2,in longer);
                var h2 = sim.Solver.Add(c,d2,in shorter);
                sim.Timestep(1f/60);
                sim.Solver.Remove(h2);
                sim.Solver.Remove(h1);
                shortPeak = Math.Max(shortPeak, Vector3.Distance(moving.Pose.Position,towing.Pose.Position));
            }
            Check(shortPeak >= 4 && shortPeak < 4.2f, $"shorter second line catches at {shortPeak:F3} m");
            // The rail on a tumbling vessel is offset from its centre of mass.
            var e = Add(110,60);
            var f = Add(113,80);
            var left = sim.Bodies[e];
            var right = sim.Bodies[f];
            var offCentre = Tension.Limit(new Vector3(0,.15f,0),default,2.98f,new SpringSettings(6,.35f));
            var handle = sim.Solver.Add(e,f,in offCentre);
            sim.Timestep(1f/60);
            sim.Solver.Remove(handle);
            Check(Math.Abs(left.Velocity.Angular.Z) > .01f && right.Velocity.Linear.X < 0,
                "offset pulls rotate the body and move the other vessel");
            var releasedVelocity = right.Velocity.Linear;
            sim.Timestep(1f/60);
            Check(right.Velocity.Linear == releasedVelocity && right.Constraints.Count == 0, "no residual pull after release");
        }
        pool.Clear();
    }
    private struct Contacts : INarrowPhaseCallbacks
    {
        public void Initialize(Simulation simulation) { }
        public bool AllowContactGeneration(int workerIndex, CollidableReference a, CollidableReference b, ref float margin) => false;
        public bool AllowContactGeneration(int workerIndex, CollidablePair pair, int childA, int childB) => false;
        public bool ConfigureContactManifold<T>(int workerIndex, CollidablePair pair, ref T manifold,
            out PairMaterialProperties material) where T : unmanaged, IContactManifold<T> { material = default; return false; }
        public bool ConfigureContactManifold(int workerIndex, CollidablePair pair, int childA, int childB, ref ConvexContactManifold manifold) => false;
        public void Dispose() { }
    }

    private struct Integrator : IPoseIntegratorCallbacks
    {
        public AngularIntegrationMode AngularIntegrationMode => AngularIntegrationMode.Nonconserving;
        public bool AllowSubstepsForUnconstrainedBodies => false;
        public bool IntegrateVelocityForKinematics => false;
        public void Initialize(Simulation simulation) { }
        public void PrepareForIntegration(float dt) { }
        public void IntegrateVelocity(Vector<int> indices, Vector3Wide position, QuaternionWide orientation,
            BodyInertiaWide inertia, Vector<int> mask, int worker, Vector<float> dt, ref BodyVelocityWide velocity) { }
    }
    private static void Check(bool condition, string message)
    { if (!condition) throw new InvalidOperationException("Lifeline check failed: " + message); Console.WriteLine("PASS: " + message); }
}
