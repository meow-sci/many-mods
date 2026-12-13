using Brutal.Numerics;
using KSA;
using Purr2D2.Core;
using Purr2D2.Cutting;
using Purr2D2.Force;
using Purr2D2.Slicing;
using Purr2D2.Slicing.Detection;

namespace Purr2D2.Runtime;

// The cutters and the tree and rock shapes are stubbed; the pose hand-over, stroke path, vessel detector, waiting
// contacts and the running of several cuts are production.
internal sealed partial class SaberRuntime
{
    private KittenEva? _owner;
    private string? _fault;
    private bool OverlayVisible = true, ForceHolding, ForcePicking, _freshPoseThisTick = true, _selectingSlice;
    private bool _bfl9kUiEnabled = true;
    private bool BFL9KUiVisible => OverlayVisible && _bfl9kUiEnabled;
    private bool SaberHeldForActions => true;
    private readonly FakeBlade _blade = new();
    private readonly FakePose _pose = new();
    private readonly FakeRenderer _renderer = new();
    private readonly FakeAudio _audio = new();
    private readonly FakeSettings _settings = new();
    private sealed class FakeSettings
    {
        internal float Volume = .6f;
        internal bool PassiveContactCutsEnabled;
        // Below what a player can set: the other checks cut things that are touched together.
        internal int SliceIntervalMs;
        internal float TreeCutFireSeconds = 10;
    }
    private sealed class FakeAudio
    {
        internal int Slices, Swooshes;
        internal double3 Emitter, SwooshEmitter;
        internal float Volume, SwooshVolume;
        internal void PlaySlice(KittenEva owner, double3 emitter, float volume)
        { Slices++; Emitter = emitter; Volume = volume; }
        internal void PlayManualSwing(KittenEva owner, double3 emitter, float volume)
        { Swooshes++; SwooshEmitter = emitter; SwooshVolume = volume; }
    }
    private sealed class FakeRenderer
    {
        internal int Sparks;
        internal double3 LastPoint, LastNormal;
        internal void AddCutSparks(Part part, double3 point, double3 normal, double now)
        { Sparks++; LastPoint = point; LastNormal = normal; }
        internal void AddTreeCutFire(Part part, double3 point, double3 normal, double now, double seconds) { }
    }
    private readonly SaberOverlayDrag _overlayDrag = new();
    private readonly AssistedSliceSequence _sliceSequence = new();
    private readonly FakeTargeting _targeting = new();
    private sealed class FakeTargeting { internal int SlicedParts; internal void CountSlicedPart() => SlicedParts++; }
    private static void TraceCut(Part part, SlicePlane plane, ulong stroke, double touched) { }
    private string _sliceStatus = "";
    private double _sliceMessageUntil, _playerTime;
    private sealed class FakeBlade
    { internal bool Equipped = true, TargetOn = true, ManualDeployment; internal float Deployment = 1; }
    private sealed class FakePose
    {
        internal bool Eligible = true, ClashHeld, HasFreshBodyFrame = true, BladeSegmentAvailable = true;
        internal float3 GripOffsetFromChestCm, BladeDirectionModel;
        internal double3 BladeEmitter = new(3, 4, 5);
        internal bool TryGetBladeSegment(double length, out double3 emitter, out double3 tip)
        { emitter = BladeEmitter; tip = BladeEmitter + new double3(0, length, 0); return BladeSegmentAvailable; }
    }
    private KittenEva? _overlayDragOwner;
    private FakePose? _overlayDragPose;
    private bool OverlayCanSwing => OverlayVisible && _owner != null && _fault == null
        && ReferenceEquals(_owner, Program.ControlledVehicle) && _blade.Equipped && _pose.Eligible
        && !_selectingSlice && !_sliceSequence.Stroking;
    private float Length => _blade.Deployment;
    private static SaberRuntime Scene(int misses = 0)
    {
        var runtime = new SaberRuntime { _owner = new() };
        var vessel = new Vehicle { Parent = runtime._owner.Parent };
        var part = new Part { Tree = vessel.Parts };
        var positions = new double3[(misses + 1) * 3];
        for (int i = 0; i < misses; i++) { positions[i * 3] = new(5, -1, -1); positions[i * 3 + 1] = new(5, 1, -1); positions[i * 3 + 2] = new(5, 0, 1); }
        positions[^3] = new(0, -.2, -.2); positions[^2] = new(0, .2, -.2); positions[^1] = new(0, 0, .2);
        part.Modules.Add(new MeshViewModule(new() { PositionsCompare = [positions] })); vessel.Parts.Parts.Add(part);
        Universe.CurrentSystem = new(); Universe.CurrentSystem.All.Items = [runtime._owner, vessel];
        KSA.Program.EditorFlag = false; KSA.Program.Camera = new();
        ArbitrarySlicer.Reset(); ClutterSlicer.Begins = 0; ClutterSlicer.Refuses = false;
        Program.ControlledVehicle = runtime._owner; Program.ModalOpen = Program.HasMouseInputLatch = false;
        Universe.SimulationSpeed = 1;
        return runtime;
    }
    private static SaberRuntime SceneWithTransformedSubpart(out Part root, out double4x4 subpartTransform)
    {
        var runtime = new SaberRuntime { _owner = new() };
        var vessel = new Vehicle { Parent = runtime._owner.Parent };
        root = new Part { Tree = vessel.Parts };
        var subpart = new Part
        {
            PartParent = root,
            Scale = new(2, .5, -1.5),
            Asmb2ParentAsmb = doubleQuat.CreateFromAxisAngle(double3.UnitZ, .61),
            PositionParentAsmb = new(1.2, -.7, .4)
        };
        subpartTransform = subpart.MatrixAsmb2VehicleAsmb;
        var mesh = new MeshReference
        {
            BoundingSphereRadius = 10,
            PositionsCompare = [[new(0, -1, -1), new(0, 1, -1), new(0, 0, 1)]]
        };
        subpart.Modules.Add(new MeshViewModule(mesh)); root.SubParts.Add(subpart); vessel.Parts.Parts.Add(root);
        Universe.CurrentSystem = new(); Universe.CurrentSystem.All.Items = [runtime._owner, vessel];
        KSA.Program.EditorFlag = false; KSA.Program.Camera = new();
        ArbitrarySlicer.Reset(); ClutterSlicer.Begins = 0; ClutterSlicer.Refuses = false;
        Program.ControlledVehicle = runtime._owner; Program.ModalOpen = Program.HasMouseInputLatch = false;
        Universe.SimulationSpeed = 1;
        return runtime;
    }
    private void Begin()
    {
        _overlayDrag.Begin(default, 10, default, new(0, 1, 0)); BeginManualSwing();
        _overlayDragOwner = _owner; _overlayDragPose = _pose;
    }
    // One frame: the handoff looks at what was drawn last, then the next pose is drawn.
    private void Handoff(double time, bool advancing = true, bool fresh = true)
    { _playerTime = time; _freshPoseThisTick = fresh; ApplyOverlaySwing(.02); UpdateManualSwingSwoosh((long)(time * 1000)); UpdateManualContact(advancing); }
    private void Draw(double x, double time, bool move = true) { _x = x; DrawPose(new(x, -1, 0), new(x, 1, 0), time, move); }
    private void DrawPose(double3 emitter, double3 tip, double time, bool move = true)
    {
        _playerTime = time;
        if (move) { MoveManualSwing(new((float)(time * 200), 0), (long)(time * 1000)); _overlayDrag.Advance(.02, out _, out _); }
        PublishManualPose(emitter, tip, 1, (tip - emitter).Length());
    }
    private void Tick(double x, double time, bool advancing = true, bool fresh = true, bool move = true)
    { Draw(x, time, move); Handoff(time, advancing, fresh); }
    private static Vehicle Vessel => (Vehicle)Universe.CurrentSystem!.All.Items[1];
    private static Part Target => Vessel.Parts.Parts[0];
    private double _x;
    private static void Prepared() { foreach (var cutter in ArbitrarySlicer.All) cutter.Ready = cutter.Active; }
    private void FinishCut(double time) { Prepared(); Tick(_x, time, move: false); Tick(_x, time + .01, move: false); }
    private static Part AddWall(Vehicle vessel, double x)
    {
        var part = new Part { Tree = vessel.Parts, PositionParentAsmb = new(x, 0, 0) };
        part.Modules.Add(new MeshViewModule(new() { PositionsCompare = [[new(0, -.2, -.2), new(0, .2, -.2), new(0, 0, .2)]] })); vessel.Parts.Parts.Add(part);
        return part;
    }

    internal static void Run()
    {
        DebugTimings.Enabled = false;
        Triggers(); OneCut(); SeveralCuts(); Spacing(); Strokes(); Following(); Release(); Taken(); Waiting(); Ground(); PlaneEvidence(); Diagnostics(); SwooshRuntimeChecks();
    }

    private static void Triggers()
    {
        var r = Scene(); r.Tick(-.1, 0); r.Tick(.1, .02);
        Check(ArbitrarySlicer.Begins == 0, "a lit blade alone cuts nothing");
        r = Scene(); r._settings.PassiveContactCutsEnabled = true; r.Tick(-.1, 0, move: false); r.Tick(.1, .02, move: false);
        Check(r._cuts.Count == 1 && ArbitrarySlicer.Begins == 1, "with cutting while moving on, the moving blade cuts without SWING");
        r._settings.PassiveContactCutsEnabled = false; r.Tick(.1, .03, move: false);
        Check(r._cuts.Count == 1, "turning that off keeps the cut that began");
        r = Scene(); r.Tick(-.1, 0, move: false); r._settings.PassiveContactCutsEnabled = true; r.Tick(.1, .02, move: false);
        Check(ArbitrarySlicer.Begins == 0, "turning it on does not cut what the blade went through before");
        r.Tick(-.1, .04, move: false); Check(ArbitrarySlicer.Begins == 1, "and cuts from the next movement on");
        r = Scene(); r._settings.PassiveContactCutsEnabled = true; r.Begin(); r.Tick(-.1, 0, move: false); r.Tick(.1, .02, move: false);
        Check(ArbitrarySlicer.Begins == 0, "SWING held still cuts nothing, also with cutting while moving on");
        r = Scene(); r._settings.PassiveContactCutsEnabled = true;
        r.DrawPose(new(0, -1, 0), new(0, -.9, 0), 0, false); r.Handoff(0); r.DrawPose(new(0, -1, 0), new(0, 1, 0), .02, false); r.Handoff(.02);
        Check(ArbitrarySlicer.Begins == 0, "a blade that only comes out cuts nothing by itself");
        r = Scene(); r._blade.ManualDeployment = true; r._blade.Deployment = .25f; r.Begin();
        r.DrawPose(new(-.1, -.25, 0), new(-.1, .25, 0), 0); r.Handoff(0); r.DrawPose(new(.1, -.25, 0), new(.1, .3, 0), .02); r.Handoff(.02);
        Check(ArbitrarySlicer.Begins == 1, "a blade that is partly out, or still coming out, cuts with the length it has");
        foreach (var gate in new (string Name, Action<SaberRuntime> Apply)[] {
            ("a clash", x => x._pose.ClashHeld = true), ("a fault", x => x._fault = "test"), ("the Force picker", x => x.ForcePicking = true),
            ("a Force hold", x => x.ForceHolding = true), ("the part picker", x => x._selectingSlice = true), ("a pose that does not allow it", x => x._pose.Eligible = false),
            ("an old body pose", x => x._pose.HasFreshBodyFrame = false), ("a modal window", x => Program.ModalOpen = true), ("a captured mouse", x => Program.HasMouseInputLatch = true),
            ("high warp", x => Universe.SimulationSpeed = 6), ("a switched off blade", x => x._blade.TargetOn = false), ("the automatic swing", x => x._sliceSequence.Start()),
            ("another controlled vessel", x => Program.ControlledVehicle = new KittenEva()), ("hidden controls", x => x._bfl9kUiEnabled = false) })
        {
            r = Scene(); r.Begin(); r.Tick(-.1, 10); gate.Apply(r); r.Tick(.1, 10.02);
            Check(ArbitrarySlicer.Begins == 0 && r._pendingContacts.Count == 0, $"{gate.Name} keeps the blade from cutting");
        }
        foreach (bool moving in new[] { false, true })
        {
            r = Scene(); r._owner!.LocomotionState.Mode = LocomotionMode.Swimming; r._owner.LocomotionState.GroundSpeed = moving ? 4 : 0;
            r._owner.PositionEgo = Vessel.PositionEgo = new(0, 0, -20); r._owner.HasPhysicsBubble = moving;
            r.Begin(); r.Tick(-.1, 9.91); r.Tick(.1, 9.93); r.Tick(.1, 9.99, move: false);
            Check(ArbitrarySlicer.Begins == 1, moving ? "a swimming kitten cuts" : "a floating kitten cuts");
        }
    }

    private static void OneCut()
    {
        var r = Scene(); r.Begin(); r.Tick(-.1, 0); r.Tick(-.1, .01, advancing: false, fresh: false); r.Tick(.1, .02);
        Check(r._cuts.Count == 1 && ArbitrarySlicer.Begins == 1 && r._renderer.Sparks == 1 && !r._sliceSequence.Active,
            "a touched part that the blade has left begins one cut in the same frame, without the automatic swing");
        Check(r._audio.Slices == 1 && r._audio.Emitter == new double3(.1, -1, 0) && r._audio.Volume == .6f, "a cut plays one sound, at the hilt and with the set volume");
        var part = Target; Prepared();
        for (int i = 0; i < 5; i++) r.Tick(.1, .03 + i * .01, advancing: false, fresh: false);
        Check(r._cuts.Count == 1 && ArbitrarySlicer.Isolations == 0 && r._audio.Slices == 1, "while the game stands still the cut is prepared, and the vessel is not touched");
        var before = Vessel; r.Tick(.1, .32);
        Check(ArbitrarySlicer.Isolations == 1 && ArbitrarySlicer.Commits == 0 && !ReferenceEquals(part.Tree!.OwningVehicle, before), "a prepared cut first separates its part");
        r.Tick(.1, .33, advancing: false, fresh: false); Check(ArbitrarySlicer.Commits == 0, "and waits for a physics step");
        r.Tick(.1, .34); Check(r._cuts.Count == 0 && ArbitrarySlicer.Commits == 1 && ArbitrarySlicer.Begins == 1 && r._targeting.SlicedParts == 1, "before it puts the pieces in place");
        r = Scene(); r.Begin(); r.Tick(-.1, 2); r.Tick(.1, 2.02); ArbitrarySlicer.All[0].Error = "preparation failed"; r.Tick(.1, 2.04);
        Check(r._cuts.Count == 0 && r._sliceStatus.Contains("preparation failed"), "a cut that fails says why");
        r.Tick(-.1, 2.06); Check(ArbitrarySlicer.Begins == 2, "and the next swipe tries again at once");
        r = Scene(); r.Begin(); r.Tick(-.1, 3); r.Tick(.1, 3.02); r.ClearContacts();
        Check(r._cuts.Count == 0 && !ArbitrarySlicer.All[0].Active, "cuts end when the kitten is replaced");
        r.DisposeCuts(); Check(r._vesselCutters.Count == 0, "and nothing is left when the mod goes");
    }

    private static void SeveralCuts()
    {
        var r = Scene(); r.Begin(); r.Tick(-.3, 0); r.Tick(.3, .02); var first = Target; AddWall(Vessel, .6);
        r.Tick(.9, .04);
        Check(ArbitrarySlicer.Begins == 2 && r._cuts.Count == 2 && ArbitrarySlicer.All.Count == 2, "the next part on the way is cut while the first is still being worked on, also in the same vessel");
        r.Tick(.9, .05, move: false);
        Check(ArbitrarySlicer.All.All(c => !c.NeedsCapture && c.UploadTurns > 0), "both get on within their share of the frame");
        ArbitrarySlicer.All[1].Ready = true; r.Tick(.9, .06, move: false); r.Tick(.9, .08, move: false);
        Check(ArbitrarySlicer.Commits == 1 && r._cuts.Count == 1 && ReferenceEquals(r._cuts[0].Part!.StructuralPart, first), "the one that is ready first is put in place first");
        r.FinishCut(.1); Check(ArbitrarySlicer.Commits == 2 && r._cuts.Count == 0, "and the other one when it is ready");
        r.Tick(.95, .14); r.Tick(-.3, .16); Check(ArbitrarySlicer.Begins == 4 && ArbitrarySlicer.All.Count == 2, "later cuts use the same cutters again");
        r = Scene(); for (int i = 1; i < MaximumCuts + 3; i++) AddWall(Vessel, i * .1);
        r.Begin(); r.Tick(-.3, 1); r.Tick(2, 1.02);
        Check(r._cuts.Count == MaximumCuts && r._pendingContacts.Count == 3, "no more cuts run at once than there are workers, and the others wait");
        r.Tick(2, 1.04, move: false); Check(r._cuts.Count == MaximumCuts && r._pendingContacts.Count == 3, "for as long as those take");
        for (int i = 0; i < 12 && r._cuts.Count + r._pendingContacts.Count != 0; i++) r.FinishCut(1.1 + i * .05);
        Check(ArbitrarySlicer.Commits == MaximumCuts + 3 && r._declinedVesselContacts == 0, "and every one of them is made");
        Check(ArbitrarySlicer.Isolations == ArbitrarySlicer.Commits, "each part is separated once");
    }

    private static void Spacing()
    {
        // The blade moves 1 m in 100 ms; walls stand at 0, .3, .9 and 1.1 m.
        SaberRuntime Walls(int interval)
        {
            var scene = Scene(); scene._settings.SliceIntervalMs = interval;
            foreach (double x in new[] { .3, .9, 1.1 }) AddWall(Vessel, x);
            scene.Begin(); scene.Tick(-.25, 0);
            for (int i = 1; i <= 15; i++) scene.Tick(-.25 + i * .1, i * .01);
            for (int i = 0; i < 12 && scene._cuts.Count + scene._pendingContacts.Count != 0; i++) scene.FinishCut(.2 + i * .05);
            return scene;
        }
        var r = Walls(5); Check(ArbitrarySlicer.Commits == 4 && r._declinedVesselContacts == 0, "with the shortest time between cuts a swing cuts all it goes through");
        r = Walls(100);
        Check(ArbitrarySlicer.Commits == 2 && r._declinedVesselContacts == 2 && r._lastContactDecline.Contains("100 ms"), "with 100 ms it leaves alone what it touches too soon after a cut, and says so");
        Check(r._audio.Slices == 2, "which makes no cutting sound either");
        Check(r._cutTouches.Zip(r._cutTouches.Skip(1), (a, b) => b - a).All(gap => gap >= .1), "the time counts from touch to touch");
        Walls(1000); Check(ArbitrarySlicer.Commits == 1, "and with 1000 ms it cuts once");
        // Two walls touched in the same frame, the nearer one first.
        r = Scene(); r._settings.SliceIntervalMs = 100; var first = Target; AddWall(Vessel, .2);
        r.Begin(); r.Tick(-.3, 1); r.Tick(.5, 1.02);
        Check(r._cuts.Count == 1 && ReferenceEquals(r._cuts[0].Thing, first) && r._pendingContacts.Count == 0, "of two things touched together the first one is cut");
        r.FinishCut(1.04); r.Tick(.5, 1.2); r.Tick(.1, 1.22);
        Check(ArbitrarySlicer.Begins == 2, "and the other one by a later stroke");
        r = Scene(); r._settings.SliceIntervalMs = 100; AddWall(Vessel, .2); ArbitrarySlicer.Refusals = 1;
        r.Begin(); r.Tick(-.3, 2); r.Tick(.5, 2.02);
        Check(r._cuts.Count == 1 && r._admittedVesselCuts == 1, "a part that cannot be cut does not keep the next one from it");
        r = Scene(); r._settings.SliceIntervalMs = 1000; r.Begin(); r.Tick(-.3, 3); r.Tick(.3, 3.02); r.ClearContacts();
        Check(r._cutTouches.Count == 0, "a new kitten starts afresh");
    }

    // The old detector looked away while it was cutting and for a quarter of a second after it.
    private static void Strokes()
    {
        var r = Scene(); r.Begin(); r.Tick(-.3, 0); r.Tick(.3, .02); r.Tick(-.3, .04);
        Check(ArbitrarySlicer.Begins == 1 && r._pendingContacts.Count == 1, "a swipe back through a part that is being cut is seen and waits: one thing is cut once at a time");
        Part Piece(double x)
        {
            var vessel = new Vehicle { Parent = r._owner!.Parent }; var piece = AddWall(vessel, x);
            Universe.CurrentSystem!.All.Items = [..Universe.CurrentSystem.All.Items, vessel]; return piece;
        }
        var pieces = new List<Part> { Piece(-.05), Piece(.05) }; ArbitrarySlicer.NextCreatedParts = pieces; var old = Target;
        Prepared(); r.Tick(-.3, .06, move: false); r.Tick(-.3, .08, move: false); old.IsAttachedInternal = true; r.Tick(-.3, .1, move: false);
        Check(ArbitrarySlicer.Commits == 1 && ArbitrarySlicer.Begins == 3 && r._cuts.All(c => pieces.Contains(c.Part!)), "and then cuts the pieces it went through");
        r.FinishCut(.12); r.Tick(-.3, .2, move: false); Check(ArbitrarySlicer.Begins == 3, "once");
        r = Scene(); r.Begin(); r.Tick(-.3, 0); r.Tick(.3, .02); int advances = ArbitrarySlicer.All[0].Advances; r._pose.ClashHeld = true; r.Tick(.3, .025);
        Check(r._cuts.Count == 1 && ArbitrarySlicer.All[0].Advances > advances, "a cut goes on during a clash");
        r = Scene(); r.Begin(); r.Tick(-.03, 1); r.Tick(.01, 1.02); r.Tick(.02, 1.08);
        Check(ArbitrarySlicer.Begins == 0 && r._pendingContacts.Count == 1, "a touch waits until the movement is a swing");
        r.Tick(.1, 1.1); Check(ArbitrarySlicer.Begins == 1, "and is cut then, although the blade has left the part");
        r = Scene(); r.Begin(); for (int i = 0; i < 40; i++) r.Tick(i % 2 == 0 ? -.01 : .01, 1 + i * .02);
        Check(ArbitrarySlicer.Begins == 0, "a trembling hand cuts nothing");
    }

    // The cut waits a moment to see which way the blade goes on.
    private static void Following()
    {
        SaberRuntime Thick()
        {
            var scene = Scene();
            Target.Modules.Get<MeshViewModule>()[0].MeshView.PositionsCompare = [[new(0, -.2, -.2), new(0, .2, -.2), new(0, 0, .2), new(1, -.2, -.2), new(1, .2, -.2), new(1, 0, .2)]];
            return scene;
        }
        var r = Thick(); r.Begin(); r.Tick(-.1, 1); r.Tick(.05, 1.02); int waits = r._pendingContacts.Count, begun = ArbitrarySlicer.Begins;
        r.Tick(.12, 1.03); Check(waits == 1 && begun == 0 && ArbitrarySlicer.Begins == 0, "a thick part waits while the blade is only beginning to go through");
        r.Tick(.25, 1.04); Check(ArbitrarySlicer.Begins == 1, "until it has gone 20 cm further");
        r = Thick(); r.Begin(); r.Tick(-.1, 1); r.Tick(.05, 1.02); r.Tick(.06, 1.04); r.Tick(.07, 1.08);
        Check(ArbitrarySlicer.Begins == 1, "or a twentieth of a second has passed");
        r = Thick(); r.Begin(); r.Tick(-.1, 1); r.Tick(.05, 1.02); r._blade.TargetOn = false; r.Handoff(1.025, fresh: false);
        Check(ArbitrarySlicer.Begins == 1, "or the stroke is over");
        // Across, then also upwards after the touch.
        r = Thick(); r.Begin();
        for (int i = 0; i < 12; i++)
        {
            double a = Math.Max(0, i - 3) * .12, x = -.1 + i * .05, t = 1 + i / 60d;
            r.DrawPose(new(x, -1, a * .4), new(x, 1, a * .4), t); r.Handoff(t);
        }
        var normal = ArbitrarySlicer.All[0].Plane.Normal; double tilt = Math.Atan2(Math.Abs(normal.X), Math.Abs(normal.Z)) * 180 / Math.PI;
        Check(tilt is > 10 and < 60, $"a swing that bends gives a cut that leans with it ({tilt:F0} degrees)");
    }

    private static void Release()
    {
        // The mouse goes up after the last pose was drawn and before it was looked at.
        var r = Scene(); r.Begin(); r.Tick(-.1, 1); r.Draw(.1, 1.02); r.ReleaseManualSwing(); r.Handoff(1.03);
        Check(ArbitrarySlicer.Begins == 1 && r._audio.Emitter == new double3(.1, -1, 0), "the last movement before SWING is let go still cuts");
        r.Handoff(1.04); Check(r._audio.Slices == 1, "once");
        r = Scene(); r.Begin(); r.Tick(-.1, 1); r.ReleaseManualSwing(); r.Draw(.1, 1.02, false); r.Handoff(1.03);
        Check(ArbitrarySlicer.Begins == 0, "the arm going back by itself cuts nothing");
        r = Scene(); r.Begin(); r.Tick(-.1, 1); r.Draw(.1, 1.02); r.ReleaseManualSwing(); r.Handoff(1.03, advancing: false);
        Check(ArbitrarySlicer.Begins == 0 && r._pendingContacts.Count == 1, "in a frame without a physics step the touch is kept");
        r.Handoff(1.04, fresh: false); Check(ArbitrarySlicer.Begins == 1, "and cut in the next one that has one, also after the release");
        r = Scene(); r.Begin(); r.Tick(-.1, 1); r.Tick(.1, 1.02); r.ReleaseManualSwing(); for (int i = 0; i < 4; i++) r.ApplyOverlaySwing(.1);
        r.FinishCut(1.3); Check(ArbitrarySlicer.Commits == 1, "letting go does not take back a cut");
        r = Scene(); r.Begin(); r.Tick(-.1, 1); r.Tick(.1, 1.02); r.ReleaseManualSwing(); r.Begin(); r.Tick(.1, 1.04); r.Tick(-.1, 1.06);
        Check(r._pendingContacts.Count == 1, "a new press during a cut is another stroke, which waits its turn");
    }

    // Something takes SWING away while a touched part waits: what the blade went through is still cut.
    private static void Taken()
    {
        foreach (var gate in new (string Name, Action<SaberRuntime> Apply)[] {
            ("losing the mouse", x => x.ResetOverlaySwing()), ("hiding the controls", x => x._bfl9kUiEnabled = false), ("a clash", x => x._pose.ClashHeld = true),
            ("switching the blade off", x => x._blade.TargetOn = false), ("a Force hold", x => x.ForceHolding = true) })
        {
            var r = Scene(); r.Begin(); r.Tick(-.1, 1); r.Tick(.1, 1.02, advancing: false);
            Check(r._pendingContacts.Count == 1 && ArbitrarySlicer.Begins == 0, "a touched part waits");
            gate.Apply(r); r.Handoff(1.04, fresh: false);
            Check(ArbitrarySlicer.Begins == 1, $"{gate.Name} does not take back what the blade went through");
            r.FinishCut(1.06); Check(ArbitrarySlicer.Commits == 1, $"nor the cut that began before {gate.Name}");
        }
    }

    private static void Waiting()
    {
        foreach (var gate in new (string Name, string Says, Action<SaberRuntime> Apply)[] {
            ("whose surface was replaced", "gone", x => Target.Modules.Get<MeshViewModule>()[0].MeshView.PositionsCompare = []),
            ("that went into a vessel", "gone", x => Target.IsAttachedInternal = true),
            ("of a vessel in the editor", "gone", x => Vessel.IsEditedVehicle = true),
            ("of a vessel that is gone", "gone", x => Vessel.IsDisposed = true),
            ("that waited too long", "too long", x => x._playerTime += ContactPatience + 1) })
        {
            var r = Scene(); r.Begin(); r.Tick(-.1, 1); r.Tick(.1, 1.02, advancing: false); gate.Apply(r); r.Handoff(r._playerTime + .02, fresh: false);
            Check(ArbitrarySlicer.Begins == 0 && r._pendingContacts.Count == 0 && r._declinedVesselContacts == 1 && r._lastContactDecline.Contains(gate.Says), $"a touched part {gate.Name} is not cut, and the reason is noted");
        }
        var q = Scene(); q.Begin(); q.Tick(-.1, 1); q.Tick(.1, 1.02, advancing: false); Target.PositionParentAsmb = new(.02, 0, 0); q.Handoff(1.04, fresh: false);
        Check(ArbitrarySlicer.Begins == 1 && Math.Abs(ArbitrarySlicer.All[0].Plane.Distance(new(.02, 0, 0))) < 1e-9, "a touched part that only moved meanwhile is cut where it is now");
        q = Scene(); q.Begin(); q.Tick(-.1, 1); q.Tick(.1, 1.02, advancing: false); q.ClearContacts(); q.Handoff(1.04, fresh: false);
        Check(ArbitrarySlicer.Begins == 0, "another kitten starts with nothing waiting");
    }

    private static void Ground()
    {
        var r = Scene(); Vessel.IsDisposed = true; r.Begin(); r.Tick(-.1, 1);
        r._ground.Touch(1.015, r._swingPath.Stroke); r.Tick(.1, 1.02);
        Check(ClutterSlicer.Begins == 1 && r._audio.Slices == 1, "a touched tree or rock is cut");
        ClutterSlicer.Refuses = true; r._ground.Touch(1.03, r._swingPath.Stroke); r.Tick(.2, 1.04);
        Check(r._declinedVesselContacts == 1 && r._audio.Slices == 1, "one that is refused makes no sound");
        r = Scene(); r.Begin(); r.Tick(-.1, 1); r._ground.Touch(1.001, r._swingPath.Stroke); r.Tick(.1, 1.02);
        Check(ClutterSlicer.Begins == 1 && ArbitrarySlicer.Begins == 1, "a tree and a part on one way are both cut");
    }

    private static void PlaneEvidence()
    {
        var r = SceneWithTransformedSubpart(out var root, out var matrix); r.Begin();
        double3 At(double x, double y, double z) => new double3(x, y, z).Transform(matrix);
        r.DrawPose(At(-.1, -.5, -.05), At(-.1, .5, .15), 9.1); r.Handoff(9.1);
        r.DrawPose(At(.1, -.4, .05), At(.1, .6, .25), 9.12); r.Handoff(9.12); r.Handoff(9.2, fresh: false);
        Check(ArbitrarySlicer.Begins == 1 && r._cuts[0].Thing == root, "a touched inner part cuts the part it belongs to");
        var plane = ArbitrarySlicer.All[0].Plane; var point = r._renderer.LastPoint.Transform(matrix);
        Check(Math.Abs(plane.Distance(new(point.X, point.Y, point.Z))) < 1e-8, "the cut goes through the place that was touched");
        var expected = double3.NormalizeOrZero(double3.Cross(double3.TransformNormal(new(0, 1, .2), matrix), double3.TransformNormal(new(.2, .1, .1), matrix)));
        Check(Math.Abs(double3.Dot(double3.NormalizeOrZero(new(plane.Normal.X, plane.Normal.Y, plane.Normal.Z)), expected)) > .9999, "and lies along the blade and the way it went, also in a turned, mirrored and stretched part");
    }

    private static void Diagnostics()
    {
        var r = Scene(); r.Begin(); r.Tick(-.1, 1); r.Tick(.1, 1.01, advancing: false);
        Check(r._confirmedVesselContacts == 1 && r._admittedVesselCuts == 0 && r._declinedVesselContacts == 0 && r._sliceStatus.Length == 0, "a touch that waits is counted without a message");
        r.Handoff(1.02, fresh: false); Check(r._admittedVesselCuts == 1 && r._declinedVesselContacts == 0, "and counted as a cut when it is one");
        Check(r.SwingCost.Worst > 0 && r.SwingDiagnostics.Contains("1 vessels"), "the cost of looking is measured");
        r.ResetVesselContactDiagnostics(); Check(r._confirmedVesselContacts + r._admittedVesselCuts + r._declinedVesselContacts == 0 && r._lastVesselContactOutcome.Length == 0, "the counts can be reset");
        r = Scene(); r.Begin(); r.Tick(-.1, 1); ArbitrarySlicer.BeginError = "fixture source capture refused"; r.Tick(.1, 1.02);
        Check(r._cuts.Count == 0 && r._declinedVesselContacts == 1 && r._lastContactDecline.Contains("fixture source capture refused") && r._audio.Slices == 0, "a cutter that cannot begin says why and makes no sound");
    }

    private static void SwooshRuntimeChecks()
    {
        var r = Scene(); r.Begin();
        r.UpdateManualSwingSwoosh(0);
        r.MoveManualSwing(new(2, 0), 1); r.UpdateManualSwingSwoosh(1);
        Check(r._audio.Swooshes == 0, "manual swoosh runtime stays silent on press and sub-threshold motion");
        r.MoveManualSwing(new(4, 0), 2); r.MoveManualSwing(new(4, 0), 3);
        r.UpdateManualSwingSwoosh(3);
        Check(r._audio.Swooshes == 1 && r._audio.SwooshEmitter == r._pose.BladeEmitter
            && r._audio.SwooshVolume == r._settings.Volume,
            "duplicate UI/native samples produce one settled swoosh at the fresh emitter and configured volume");
        r.MoveManualSwing(new(4, 0), 4); r.UpdateManualSwingSwoosh(4);
        Check(r._audio.Swooshes == 1, "stationary held manual input does not retrigger the sound");

        r = Scene(); r.Begin(); r.MoveManualSwing(new(4, 0), 10); r._pose.ClashHeld = true;
        r.UpdateManualSwingSwoosh(11); r._pose.ClashHeld = false; r.UpdateManualSwingSwoosh(12);
        Check(r._audio.Swooshes == 0, "clash-final-frame movement is discarded and cannot sound after clash release");
        r.MoveManualSwing(new(6, 0), 13); r.UpdateManualSwingSwoosh(13);
        Check(r._audio.Swooshes == 0, "post-clash motion must cross a fresh threshold");
        r.MoveManualSwing(new(8, 0), 14); r.UpdateManualSwingSwoosh(14);
        Check(r._audio.Swooshes == 1, "fresh held movement resumes the swoosh after a clash");

        r = Scene(); r.Begin(); r._pose.ClashHeld = true;
        r.MoveManualSwing(new(4, 0), 15); r._pose.ClashHeld = false;
        r.UpdateManualSwingSwoosh(15);
        Check(r._audio.Swooshes == 0, "movement sampled during clash is discarded even when the clash ends before handoff");
        r.MoveManualSwing(new(6, 0), 16); r.UpdateManualSwingSwoosh(16);
        Check(r._audio.Swooshes == 0, "same-handoff clash recovery still requires four fresh pixels");
        r.MoveManualSwing(new(8, 0), 17); r.UpdateManualSwingSwoosh(17);
        Check(r._audio.Swooshes == 1, "fresh motion after same-handoff clash recovery produces one cue");

        r = Scene(); r.Begin(); r.MoveManualSwing(new(4, 0), 20); Universe.SimulationSpeed = 0;
        r.UpdateManualSwingSwoosh(21); Universe.SimulationSpeed = 1; r.UpdateManualSwingSwoosh(22);
        Check(r._audio.Swooshes == 0, "pause discards a pending sample rather than replaying it on resume");
        r.MoveManualSwing(new(8, 0), 23); r.UpdateManualSwingSwoosh(23);
        Check(r._audio.Swooshes == 1, "fresh motion after pause can trigger once supported speed resumes");

        foreach (var block in new (string Name, Action<SaberRuntime> Apply, Action<SaberRuntime> Clear)[] {
            ("warp", _ => Universe.SimulationSpeed = 6, _ => Universe.SimulationSpeed = 1),
            ("modal", _ => Program.ModalOpen = true, _ => Program.ModalOpen = false),
            ("mouse latch", _ => Program.HasMouseInputLatch = true, _ => Program.HasMouseInputLatch = false),
            ("stale pose", x => x._pose.HasFreshBodyFrame = false, x => x._pose.HasFreshBodyFrame = true),
            ("missing blade segment", x => x._pose.BladeSegmentAvailable = false, x => x._pose.BladeSegmentAvailable = true),
            ("hidden controls", x => x.OverlayVisible = false, x => x.OverlayVisible = true),
            ("owner switch", _ => Program.ControlledVehicle = new KittenEva(), x => Program.ControlledVehicle = x._owner),
        })
        {
            r = Scene(); r.Begin(); r.MoveManualSwing(new(4, 0), 100);
            block.Apply(r); r.UpdateManualSwingSwoosh(101); block.Clear(r);
            r.UpdateManualSwingSwoosh(102);
            Check(r._audio.Swooshes == 0, $"runtime {block.Name} invalidation drops pending motion");
            r.MoveManualSwing(new(8, 0), 103); r.UpdateManualSwingSwoosh(103);
            Check(r._audio.Swooshes == 1, $"runtime {block.Name} recovery accepts fresh movement");
        }

        r = Scene(); r.Begin(); r.MoveManualSwing(new(4, 0), 200); r._freshPoseThisTick = false;
        r.UpdateManualSwingSwoosh(201); r._freshPoseThisTick = true;
        Check(r._audio.Swooshes == 0, "a non-fresh settled handoff cannot emit a swoosh");
        r.MoveManualSwing(new(8, 0), 202); r.UpdateManualSwingSwoosh(202);
        Check(r._audio.Swooshes == 1, "fresh rendered pose and fresh movement are both required at consumption");

        r = Scene(); r.Begin(); r.MoveManualSwing(new(4, 0), 300);
        r.ReleaseManualSwing(); r.UpdateManualSwingSwoosh(301);
        r._overlayDrag.Advance(.1, out _, out _); r.UpdateManualSwingSwoosh(302);
        Check(r._audio.Swooshes == 0,
            "release and automatic pose return never trigger a manual swoosh without a held mouse gesture");
    }
    private static void Check(bool value, string message) { if (!value) throw new Exception(message); Console.WriteLine("PASS: " + message); }
}
