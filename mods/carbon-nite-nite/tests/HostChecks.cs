using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Xml.Linq;
using System.Xml.Serialization;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using OutOfOptions.CarbonNiteNite;

// Compile against the pinned snapshot. KSA's type scanner also resolves runtime-only
// dependencies absent from the reference set. No game process or save is opened.
var game = Environment.GetEnvironmentVariable("KSA_GAME_DIR") ??
    Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "Ahwoo", "Games", "Kitten Space Agency");
AssemblyLoadContext.Default.Resolving += (ctx, name) =>
{
    var path = Path.Combine(game, name.Name + ".dll");
    return File.Exists(path) ? ctx.LoadFromAssemblyPath(path) : null;
};
Check();

static void Require(bool ok, string message)
{
    if (!ok) throw new InvalidOperationException(message);
}

static void Check()
{
    Require(Cryotube.UseDistant(55, false) && Cryotube.UseDistant(64, true) &&
        !Cryotube.UseDistant(64, false) && !Cryotube.UseDistant(76, true), "LOD hysteresis");
    var panel = new DotMatrix();
    Require(panel.Layout("A", 0) && panel.Count == 18 && !panel.Layout("A", 1), "Glyph or layout cache");
    Require(panel.Layout("0123456789", 1) && !panel.Layout("0123456789", 2), "Ten characters should fit");
    Require(panel.Layout("ABCDEFGHIJKL", 3) && !panel.Layout("ABCDEFGHIJKL", 4) &&
        panel.Layout("ABCDEFGHIJKL", 4.5) && panel.Count <= DotMatrix.Capacity, "Long names should scroll");
    static Readout Screen(double phase, bool waking = false) => Readout.Cycle(phase, waking, "Fuzz", 7);
    Require(Screen(0).Color != Screen(.1).Color && Screen(.1).Text == "Fuzz" &&
        Screen(.15).Text == "GRABBING" && Screen(.5).Text == "SEALING" &&
        Screen(.9) is { Text: "-196°C", Scan: > 0 } && Screen(.95).Scan > Screen(.9).Scan &&
        Screen(1, true).Text == "THAWING" && Screen(1, true).Color != Screen(.92, true).Color, "Cycle messages");
    Require(panel.Layout(Screen(Cryotube.Contact).Text, 0) && panel.Count == 3 * 34 &&
        !panel.Layout(Screen(.26).Text, .42) && Screen(.26).Color != Screen(.28).Color &&
        Screen(.337).Text == "♥♥♥" && Screen(.338).Text == "SEALING" &&
        Screen(.26, true).Text == "THAWING", "Three pulsing hearts during the capture line only");
    Require(Readout.Cycle(.67, false, "", 2).Text == "♥♥♥" &&
        Readout.Cycle(.69, false, "", 2).Text == "SEALING" &&
        Readout.Cycle(.24, false, "", 30).Text == "GRABBING", "Voice duration must be independent of cycle speed");
    Require(Cryotube.ArmExtension(.37, true) == 0 &&
        Cryotube.ArmExtension(.34, true) is > 0 and < 1 &&
        Cryotube.ArmExtension(Cryotube.Docked, true) == 1 &&
        Cryotube.ArmExtension(Cryotube.Contact, true) == 1 &&
        Cryotube.ArmExtension(.16, true) is > 0 and < 1 &&
        Cryotube.ArmExtension(Cryotube.ReachStart, true) == 0, "Brace, push, release and stow");
    bool InReach(double x, double y, double z) =>
        AccessTools.Method(typeof(Cryotube), "Approach").Invoke(null, [new double3(x, y, z), 0d]) == null;
    Require(InReach(0, 0, -15) && InReach(1, -2, -13), "Rejected an approach in range");
    Require(!InReach(0, 0, -15.0001) && !InReach(1, 0, -15), "Range must be radial");
    Require(!InReach(0, 0, 0) && !InReach(0, 0, 1) && !InReach(0, 2, -.5) &&
        !InReach(double.NaN, 0, -4), "Accepted a side, rear or invalid approach");
    var cap = AccessTools.Method(typeof(Cryotube), "RangePoint").CreateDelegate<Func<double, double, double3>>();
    foreach (var u in new[] { -1, -.5, 0, .5, 1 })
    foreach (var v in new[] { -1, -.5, 0, .5, 1 })
    {
        var point = cap(u, v);
        Require(Math.Abs(point.Length() - 15) < 1e-9, "Guide missed the range sphere");
        var inner = point * .99999;
        Require(InReach(inner.X, inner.Y, inner.Z), "Guide falls outside capture area");
        Require(Math.Abs(point.X - u * (.85 - .65 * point.Z)) < 1e-9 &&
                Math.Abs(point.Y - v * (.55 - .65 * point.Z)) < 1e-9, "Incorrect guide flare");
    }
    var harmony = new Harmony("test.carbon-nite-nite");
    Cryotube.Install(harmony);
    harmony.PatchAll(typeof(Cryotube).Assembly);
    var templates = new XmlSerializer(typeof(PartTemplate), XmlHelper.BuildAttributeOverrides());
    var data = XDocument.Load(Path.Combine(AppContext.BaseDirectory, "CarbonNiteNite.xml")).Root!.Element("Part")!;
    data.Name = "PartTemplate";
    templates.UnknownAttribute += (_, e) => throw new Exception(e.Attr.Name);
    templates.UnknownElement += (_, e) => throw new Exception(e.Element.Name);
    var template = (PartTemplate)templates.Deserialize(data.CreateReader())!;
    // Validate the component vocabulary before substituting unrendered placements.
    var visuals = new XmlSerializer(typeof(SubPartTemplate), XmlHelper.BuildAttributeOverrides());
    visuals.UnknownAttribute += (_, e) => throw new Exception(e.Attr.Name);
    visuals.UnknownElement += (_, e) => throw new Exception(e.Element.Name);
    SubPartTemplate? hatch = null;
    var lamps = new List<LightModule.TemplateData>();
    foreach (var row in data.Parent!.Elements("SubPart").ToArray())
    {
        row.Name = "SubPartTemplate";
        var sub = (SubPartTemplate)visuals.Deserialize(row.CreateReader())!;
        if (sub.Id == "CNN_Hatch") hatch = sub;
        if (sub.Id == "CNN_Lights_Visual") lamps.AddRange(sub.Components.OfType<LightModule.TemplateData>());
        bool prototype = sub.Id.EndsWith("Far_Visual", StringComparison.Ordinal) || sub.Id is "CNN_Dot_Visual" or "CNN_Reach_Visual" or "CNN_Brace_Visual"
            or "CNN_Catnap_Visual" or "CNN_Flip_Visual";
        Require(template.SubPartInstances.Count(s => s.Ref == sub.Id) == (prototype ? 0 : 1), $"Missing placement for {sub.Id}");
    }
    Require(lamps.Count == 2 && lamps.Any(l => l.Key == "CNN_Interior") &&
        lamps.Any(l => l.Key == "CNN_InteriorFill"), "Expected two switched rail lights");
    foreach (var lamp in lamps)
    {
        lamp.Transform.OnDataLoad(null!);
        var origin = lamp.Transform.PositionValue;
        var aim = double3.UnitX.Transform(lamp.Transform.RotationValue);
        var center = new double3(0, 0, -.78) - origin;
        Require((lamp.Key == "CNN_Interior" ? origin.X : -origin.X) > .68 && origin.Z < -.91,
            "Spotlights must sit above and below the foil");
        Require(lamp.Type == LightModule.TemplateData.LightType.Spot &&
            lamp.InnerAngle.Value > 0 && lamp.OuterAngle.Value > lamp.InnerAngle.Value &&
            lamp.OuterAngle.Value < Math.PI / 2 && center.Length() < lamp.Range.Value &&
            double3.Dot(aim, center.Normalized()) > Math.Cos(lamp.InnerAngle.Value),
            "Light cone misses the middle of the foil");
    }
    foreach (var slot in template.SubPartInstances)
        slot.Value = slot.Ref == "CNN_Hatch" ? hatch! : new SubPartTemplate { Id = slot.Ref };
    template.Components.RemoveAll(c => c is not (IVASeat.IVASeatTemplate or Cryotube.Template));
    // Populate the native vector caches just as the game's content loader does.
    foreach (var connector in template.Connectors) connector.OnDataLoad(null!);
    // The wake cost is split across two small batteries on this test part.
    template.Components.Add(new Battery.Template { Key = "A", MaximumCapacity = new(20d) });
    template.Components.Add(new Battery.Template { Key = "B", MaximumCapacity = new(30d) });
    var part = new Part("Tube", template);
    var tree = part.Tree = PartTree.CreateFromNewSinglePart(part);
    Require(part.CrashTolerancePascals == 1e12, "Cryotube must resolve to a 1 TPa crash tolerance");
    const double impactPascals = 1e9;
    Require(!PartStructuralLimits.HasFailed(impactPascals, part.CrashTolerancePascals) &&
        PartStructuralLimits.HasFailed(impactPascals, PartStructuralLimits.DeriveCrashTolerance(330, 1)),
        "A 1 GPa impact should spare the cryotube and break a reference-density part");
    // The original collar stays at index zero so existing vehicle XML still mates.
    var nodes = part.Connectors;
    Require(nodes.Length == 6 && nodes[0].Id == "PressureCollar" &&
        nodes[0].Flags == Part.Connector.Flag.ToSurface, "Rear surface mount changed");
    void CheckNode(string key, double3 position, double3 outward)
    {
        var node = nodes.Single(c => c.Id == key);
        Require(node.Flags == 0 && (node.PositionParentAsmb - position).Length() < 1e-5 &&
            (double3.UnitX.Transform(node.Asmb2ParentAsmb) - outward).Length() < 1e-5,
            $"Bad stack connector {key}");
    }
    CheckNode("Top", new(.949, 0, -.50), double3.UnitX);
    CheckNode("Bottom", new(-.949, 0, -.50), -double3.UnitX);
    CheckNode("Left", new(0, -.7125, -.50), -double3.UnitY);
    CheckNode("Right", new(0, .7125, -.50), double3.UnitY);
    CheckNode("Back", double3.Zero, double3.UnitZ);
    Require(nodes[0].Aligned?.Connectors.Contains(nodes.Single(c => c.Id == "Back")) == true,
        "Rear stack and surface mounts must share a site");
    var tube = Cryotube.For(part)!;
    var imprintPortrait = AccessTools.PropertyGetter(typeof(Cryotube), "ShowImprintPortrait")
        .CreateDelegate<Func<bool>>(tube);
    Require(tube.FreezeJoules == 100 && tube.WakeJoules == 50 && tube.AvailableJoules == 50, "Part energy configuration");
    var spend = AccessTools.Method(typeof(Cryotube), "TrySpend").CreateDelegate<Func<float, bool>>(tube);
    Require(!spend(tube.FreezeJoules) && tube.AvailableJoules == 50, "Short charge partially spent");
    Require(!tube.ShowCone, "Guide must be hidden by default");
    tube.ToggleCone();
    Require(tube.ShowCone, "Guide toggle failed");
    var kitten = new KittenRosterEntryData("TestKitten", "unused");
    Universe.KittenRoster.Kittens.Add(kitten);
    tube.Seat.AssignedKittenHash = kitten.NameHash;
    var zone = new HabitatZone { Wearers = 1 };
    zone.Seats.Add(tube.Seat);
    // Resolve through a real vessel lookup without initializing the renderer.
    var vessel = tree.OwningVehicle = (Vehicle)RuntimeHelpers.GetUninitializedObject(typeof(Vehicle));
    vessel.Parts = tree;
    const string vehicleId = "StasisTest";
    AccessTools.Property(typeof(Astronomical), "Id").SetValue(vessel, vehicleId);
    AccessTools.Property(typeof(Astronomical), "Hash").SetValue(vessel, KeyHash.Make(vehicleId));
    var system = (CelestialSystem)RuntimeHelpers.GetUninitializedObject(typeof(CelestialSystem));
    AccessTools.Field(typeof(CelestialSystem), "_all").SetValue(system, new LookupCollection<Astronomical>("Tests"));
    system.All.Register(vessel);
    AccessTools.Property(typeof(Universe), "CurrentSystem").SetValue(null, system);
    kitten.TransferToVehicle(vehicleId);
    Require(!kitten.IsFrozen() && !imprintPortrait(), "A seat alone cannot create stasis");
    var berth = new Core.SpanBuilder(stackalloc char[64]);
    berth.Append("Crew · ".AsSpan());
    SeatPicker.AppendSeatName(tree, tube.Seat, ref berth);
    Require(berth.Written.SequenceEqual("Crew · Cryotube".AsSpan()), "Unexpected seat label");
    kitten.AcuteDose = new Sieverts(.01);
    kitten.LifetimeDose = new Sieverts(.12);
    foreach (var supply in Enum.GetValues<LifeSupportSupply>())
        kitten.Condition.SetTimeWithout(supply, new UniverseTime(2.0));
    Require(zone.CountKittens() == 2 && Vehicle.FindSupplyCarrier(zone, UniverseTime.Zero) == Vehicle.SupplyCarrier.Able,
        "Awake occupant missing");
    AccessTools.Method(typeof(Cryotube), "Start").Invoke(tube, [kitten.NameHash, false]);
    AccessTools.Method(typeof(Cryotube), "Seal").Invoke(tube, null);
    Require(tube.Frozen && tube.Busy && !tube.Wake() && zone.CountKittens() == 1, "Cycle lock / wearer count");
    Require(!imprintPortrait(), "The face must remain visible until the foil takes shape");
    Require(Vehicle.FindSupplyCarrier(zone, UniverseTime.Zero) == Vehicle.SupplyCarrier.NoCrew,
        "Frozen crew cannot carry supplies");
    Require(kitten.IsFrozen(), "Matching sleeper was not recognized");
    kitten.TransferToVehicle(KittenRosterEntryData.EvaAssignmentId);
    Require(!kitten.IsFrozen(), "Stale seat overrode EVA");
    kitten.TransferToVehicle("MissingVessel");
    Require(!kitten.IsFrozen(), "Stale seat overrode transfer");
    kitten.TransferToVehicle(vehicleId);
    Require(vessel.CheckEva(kitten, tube.Seat) == EvaCheck.Incapacitated, "EVA allowed");
    Require(Vehicle.MoveCrew(tree, kitten.NameHash, tube.Seat) == CrewMoveResult.Incapacitated, "Transfer allowed");
    var pose = AccessTools.Method(typeof(Cryotube), "Pose").CreateDelegate<Action>(tube);
    Part Piece(string key) => part.SubParts.ToArray().Single(x => x.Id == key);
    // The arm and the pulled suit must have the whole entrance for the entire retrieval.
    double last = 0;
    foreach (double phase in new[] { Cryotube.ReachStart, Cryotube.Contact, Cryotube.Docked })
    {
        Cryotube.Advance((phase - last) * 7);
        last = phase;
        pose();
        var door = Piece("Door");
        var direction = double3.UnitY.Transform(door.Asmb2ParentAsmb);
        var hinge = new double3(0, -.53, -.977);
        var latch = hinge + 1.04 * direction;
        Require(Math.Abs(Math.Acos(direction.Y) * 180 / Math.PI - 155) < .001 && direction.Z < 0 &&
            (hinge.Transform(door.Asmb2ParentAsmb) + door.PositionParentAsmb - hinge).Length() < 1e-6 &&
            door.Asmb2ParentAsmb == Piece("Pane").Asmb2ParentAsmb &&
            !InReach(latch.X, latch.Y + .45, latch.Z + 1), "Door pivot or hinge-side clearance");
    }
    Cryotube.Advance(7);
    pose();
    Require(Math.Abs(Piece("Imprint").PositionParentAsmb.Z + .567) < 1e-6, "Incorrect foil recess");
    Require(Piece("Imprint").Scale.Z == 1 && Piece("North").Scale.X == 1 &&
        Piece("Vacant").Scale.X < .01 && Piece("Occupied").Scale.X == 1, "Frozen pose");
    Require(tube.Phase == 1 && !tube.Busy && imprintPortrait(), "Freeze timing and portrait");

    var now = new UniverseTime(86400.0 * 365);
    AccessTools.Field(typeof(Universe), "_lastSimStep").SetValue(null, new SimStep
        { PreviousTime = UniverseTime.Zero, NextTime = now, DeltaTime = now.Seconds() });
    var tick = AccessTools.Method(typeof(Cryotube).Assembly.GetType("OutOfOptions.CarbonNiteNite.Simulation"), "Tick");
    Require((KeyHash)tick.Invoke(null, [tube.Seat])! == KeyHash.Zero, "Sleeper included in crew statistics");
    Require(kitten.GetAcuteDose(now).Value() == .01 && kitten.LifetimeDose.Value() == .12, "Dose changed");
    foreach (var supply in Enum.GetValues<LifeSupportSupply>())
        Require(kitten.Condition.GetTimeWithout(supply, now).Seconds() == 2, $"Changed {supply}");
    void CheckStatus(bool frozen)
    {
        var message = new Core.SpanBuilder(stackalloc char[64]);
        SeatPicker.AppendSeatName(tree, tube.Seat, ref message);
        message.Append(" · ".AsSpan());
        var native = kitten.Condition.GetWorstRung(now, out _);
        var line = KittenConditionUi.Format(kitten, now, ref message);
        Require(kitten.IsFrozen() == frozen && line.Rung == native &&
            message.Written.SequenceEqual("Cryotube · Carbonite".AsSpan()) == frozen &&
            (!frozen || line.Status == ConditionLineStatus.Shown), "Stasis label or native health rung changed");
    }
    var seat = tube.Seat;
    var tickCrew = tick.CreateDelegate<Func<IVASeat, KeyHash>>();
    var dots = new PartModel.PerInstanceData[DotMatrix.Capacity];
    void Steady(string label)
    {
        Require(tube.Message(1).Text == label, "Incorrect placard");
        void Frame()
        {
            Cryotube.Advance(.016);
            pose();
            zone.CountKittens();
            tickCrew(seat);
            CheckStatus(tube.Frozen);
            Require(imprintPortrait() == tube.Frozen, "Steady portrait mismatch");
            var readout = tube.Message(2);
            panel.Layout(readout.Text, 2);
            panel.Write(dots, double4x4.Identity, default, readout);
        }
        for (int i = 0; i < 1000; i++) Frame();
        long before = GC.GetAllocatedBytesForCurrentThread();
        for (int i = 0; i < 10000; i++) Frame();
        long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
        Console.WriteLine($"{label} rendered {panel.Count} dots, {allocated} managed bytes over 10,000 iterations");
        Require(allocated == 0 && dots[0].EmissiveColor == tube.Message(2).Color &&
            dots[0].StateBitFlag == 128, "Unexpected allocation or light state");
    }
    Steady(kitten.Name);
    seat.AssignedKittenHash = KeyHash.Zero;
    Steady("VACANT");
    seat.AssignedKittenHash = kitten.NameHash;
    pose();
    var counts = new object?[] { zone, null, 0, 0 };
    AccessTools.Method(typeof(LifeSupport), "CountCrew").Invoke(null, counts);
    Require((int)counts[2]! == 1 && (int)counts[3]! == 2, "Incorrect forecast or seat count");

    Require(Enum.IsDefined(tube.Pattern), "Invalid random pattern");
    tube.PreviewImprint(Imprint.Catnap);
    uint id = 93;
    var instance = new PartInstance();
    instance.Components.Add(tube.GetSaveData(ref id, tree.States)!);
    var xml = new XmlSerializer(typeof(PartInstance), XmlHelper.AttributeOverrides);
    using var buffer = new StringWriter();
    xml.Serialize(buffer, instance);
    var restored = (PartInstance)xml.Deserialize(new StringReader(buffer.ToString()))!;
    Require(restored.Components.Single() is Cryotube.SaveData { Sleeper: "TestKitten", ShowCone: true, Pattern: (byte)Imprint.Catnap }, "Saved identity lost");
    // The isolated host has no camera or EVA physics. Check refusal before
    // payment and a lost hatch during thaw. The game scenarios exercise launch.
    Universe.Rules.LifeSupport = false;
    tree.EnsureDerived(DerivedData.EvaSeats);
    var airlock = tree.EVADoors.Modules[0];
    Require(airlock.AlignedSeat == tube.Seat, "Hatch is not aligned");
    airlock.AlignedSeat = null;
    Require(tube.CheckWake(50) == "Cryotube hatch unavailable." && !tube.Wake() &&
        tube.AvailableJoules == 50 && tube.Frozen, "Missing hatch spent charge");
    airlock.AlignedSeat = tube.Seat;
    Require(tube.CheckWake(49) == "Low battery" && tube.CheckWake(50) == null &&
        tube.AvailableJoules == 50 && !tube.Busy, "Wake button eligibility or preview spent charge");
    Require(tube.Wake() && tube.AvailableJoules == 0 && !tube.Wake(), "Exact charge wake or double spend");
    Cryotube.Advance(2.6);
    pose();
    Require(Piece("Film").Scale.X is > .3 and < .8 && Piece("Roll").Scale.X == 1, "Sheet roll");
    Require(!imprintPortrait() && tube.Frozen, "Return the face before EVA without unlocking Move");
    Cryotube.Advance(2.6);
    pose();
    Require(tube.ArmVisible && tube.Frozen && Piece("Door").PositionParentAsmb == Piece("Pane").PositionParentAsmb &&
        Piece("Pane").PositionParentAsmb.Length() > .5 && Piece("Lights").Scale.X == 1, "Open pose");
    airlock.AlignedSeat = null;
    Cryotube.Advance(2);
    Require(zone.CountKittens() == 1 && tube.Frozen && !tube.Busy && !tube.ArmVisible && tube.Phase == 1,
        "Lost hatch lost passenger or left the arm extended");
    CheckStatus(true);
    airlock.AlignedSeat = tube.Seat;
    Require(tube.ShowCone, "Wake discarded the guide preference");
    tube.ToggleCone();
    Require(!tube.ShowCone, "Guide failed to hide");
    tube.ApplySaveData(restored.Components.Single(), tree.States);
    Require(tube.Frozen && imprintPortrait() && tube.Pattern == Imprint.Catnap && tube.ShowCone && zone.CountKittens() == 1, "Reload failed");
    CheckStatus(true);
    Require(!tube.Wake() && !tube.Busy && tube.Frozen && tube.AvailableJoules == 0 && spend(0),
        "Unpowered wake changed the occupant or zero cost refused");
    tube.ApplySaveData(new Cryotube.SaveData { Sleeper = kitten.Name }, tree.States);
    Require(tube.Frozen && tube.Pattern == Imprint.Classic, "Legacy saves must use the original foil");
    tube.Seat.AssignedKittenHash = KeyHash.Make("SecondKitten");
    CheckStatus(false);
    Require(!tube.Frozen && !imprintPortrait() && zone.CountKittens() == 2, "Stale state affected a replacement");
    tube.Seat.AssignedKittenHash = KeyHash.Zero;
    Require(vessel.Crew.Length == 1 && vessel.GetFirstAvailableSeat() == null &&
        vessel.AddCrewToFirstAvailableSeat(kitten.NameHash) == CrewSeatResult.NoFreeSeat &&
        tube.Seat.AssignedKittenHash == KeyHash.Zero, "Empty tube accepted automatic boarding");
    var checkDoor = AccessTools.Method(typeof(KittenEva), "CheckDoorSeat")
        .CreateDelegate<Func<Vehicle, EVADoor, BoardingCheck>>();
    Require(checkDoor(vessel, airlock) == BoardingCheck.SeatTaken, "Manual boarding through the tube hatch");
    airlock.AlignedSeat = null;
    Require(checkDoor(vessel, airlock) == BoardingCheck.NoFreeSeat, "Unaligned hatch offered a tube");
    Console.WriteLine("PASS: five stack connectors, 15 m guide, native XML, seat identity, cycle, EVA, transfer, forecast and one year of suspended condition");
}
