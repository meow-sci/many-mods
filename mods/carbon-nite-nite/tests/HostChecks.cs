using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Xml.Linq;
using System.Xml.Serialization;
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
    foreach (var row in data.Parent!.Elements("SubPart").ToArray())
    {
        row.Name = "SubPartTemplate";
        var sub = (SubPartTemplate)visuals.Deserialize(row.CreateReader())!;
        Require(template.SubPartInstances.Count(s => s.Ref == sub.Id) == 1, $"Missing placement for {sub.Id}");
    }
    foreach (var slot in template.SubPartInstances)
        slot.Value = new SubPartTemplate { Id = slot.Ref };
    template.Components.RemoveAll(c => c is not (IVASeat.IVASeatTemplate or Cryotube.Template));
    var part = new Part("Tube", template);
    var tree = part.Tree = PartTree.CreateFromNewSinglePart(part);
    var tube = Cryotube.For(part)!;
    var kitten = new KittenRosterEntryData("TestKitten", "unused");
    Universe.KittenRoster.Kittens.Add(kitten);
    tube.Seat.AssignedKittenHash = kitten.NameHash;
    var zone = new HabitatZone { Wearers = 1 };
    zone.Seats.Add(tube.Seat);
    // Only a vehicle identity is needed. The EVA prefix must return before stock flight code.
    var vessel = tree.OwningVehicle = (Vehicle)RuntimeHelpers.GetUninitializedObject(typeof(Vehicle));
    kitten.AcuteDose = new Sieverts(.01);
    kitten.LifetimeDose = new Sieverts(.12);
    foreach (var supply in Enum.GetValues<LifeSupportSupply>())
        kitten.Condition.SetTimeWithout(supply, new UniverseTime(2.0));
    Require(zone.CountKittens() == 2 && tube.Sleep(tube.Seat), "Cannot freeze awake occupant");
    Require(tube.Frozen && tube.Busy && !tube.Wake() && zone.CountKittens() == 1, "Cycle lock / wearer count");
    Require(vessel.CheckEva(kitten, tube.Seat) == EvaCheck.Incapacitated, "EVA allowed");
    Require(Vehicle.MoveCrew(tree, kitten.NameHash, tube.Seat) == CrewMoveResult.Incapacitated, "Transfer allowed");
    Cryotube.Advance(7);
    var pose = AccessTools.Method(typeof(Cryotube), "Pose").CreateDelegate<Action>(tube);
    Part Piece(string key) => part.SubParts.ToArray().Single(x => x.Id == key);
    pose();
    Require(Piece("Imprint").Scale.Z == 1 && Piece("North").Scale.X == 1 &&
        Piece("Vacant").Scale.X < .01 && Piece("Occupied").Scale.X == 1, "Frozen pose");
    Require(tube.Phase == 1 && !tube.Busy, "Freeze timing");

    var now = new UniverseTime(86400.0 * 365);
    AccessTools.Field(typeof(Universe), "_lastSimStep").SetValue(null, new SimStep
        { PreviousTime = UniverseTime.Zero, NextTime = now, DeltaTime = now.Seconds() });
    var tick = AccessTools.Method(typeof(Cryotube).Assembly.GetType("OutOfOptions.CarbonNiteNite.Simulation"), "Tick");
    Require((KeyHash)tick.Invoke(null, [tube.Seat])! == KeyHash.Zero, "Sleeper included in crew statistics");
    Require(kitten.GetAcuteDose(now).Value() == .01 && kitten.LifetimeDose.Value() == .12, "Dose changed");
    foreach (var supply in Enum.GetValues<LifeSupportSupply>())
        Require(kitten.Condition.GetTimeWithout(supply, now).Seconds() == 2, $"Changed {supply}");
    var counts = new object?[] { zone, null, 0, 0 };
    AccessTools.Method(typeof(LifeSupport), "CountCrew").Invoke(null, counts);
    Require((int)counts[2]! == 1 && (int)counts[3]! == 2, "Incorrect forecast or seat count");

    uint id = 93;
    var instance = new PartInstance();
    instance.Components.Add(tube.GetSaveData(ref id, tree.States)!);
    var xml = new XmlSerializer(typeof(PartInstance), XmlHelper.AttributeOverrides);
    using var buffer = new StringWriter();
    xml.Serialize(buffer, instance);
    var restored = (PartInstance)xml.Deserialize(new StringReader(buffer.ToString()))!;
    Require(restored.Components.Single() is Cryotube.SaveData { Sleeper: "TestKitten" }, "Saved identity lost");
    Require(tube.Wake(), "Wake rejected");
    Cryotube.Advance(2.6);
    pose();
    Require(Piece("Film").Scale.X is > .3 and < .8 && Piece("Roll").Scale.X == 1, "Sheet roll");
    Cryotube.Advance(3);
    pose();
    Require(Piece("Door").PositionParentAsmb == Piece("Pane").PositionParentAsmb &&
        Piece("Pane").PositionParentAsmb.Length() > .5 && Piece("Lights").Scale.X == 1, "Open pose");
    Cryotube.Advance(2);
    Require(zone.CountKittens() == 2 && !tube.Frozen && !tube.Busy && tube.Phase == 0, "Wake failed");
    tube.ApplySaveData(restored.Components.Single(), tree.States);
    Require(tube.Frozen && zone.CountKittens() == 1, "Reload failed");
    tube.Seat.AssignedKittenHash = KeyHash.Make("SecondKitten");
    Require(!tube.Frozen && zone.CountKittens() == 2, "Stale state affected a replacement");
    Console.WriteLine("PASS: native XML, seat identity, cycle, EVA, transfer, forecast and one year of suspended condition");
}
