using System;
using System.IO;
using System.Linq;
using System.Xml.Serialization;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.SpacecatSpiff;

static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
static void Reject(Action action, string message)
{
    bool rejected = false;
    try { action(); } catch (Exception ex) when (ex is InvalidDataException or ArgumentException or InvalidOperationException) { rejected = true; }
    Check(rejected, message);
}
static bool Near(double3 a, double3 b) => (a - b).LengthSquared() < 1e-18;
static Part.Connector TankEndpoint(string name)
{
    var tank = new Part(name, new PartTemplate { Id = "tank" });
    var connector = new Part.Connector(new Part.Connector.TemplateBase { Capabilities = ConnectorCapabilityFlags.BulkFluid }, tank);
    tank.Connectors = [connector];
    return connector;
}

int nodes = SpiffLayout.Anchors.Length;
var harmony = new Harmony("MeowSci.SpacecatSpiff.Tests");
SpiffConnectorPatches.Apply(harmony);
var shared = new PartTemplate();
PartTemplate.Library[shared.Id] = shared;
var kitten = new Part("Hunter", shared);
var untouched = new Part("Banjo", shared);
SpiffConnectors.EnsureDefaults(kitten);
SpiffConnectors.EnsureDefaults(kitten);
Check(kitten.Connectors.Length == nodes && shared.Connectors.Count == 0 && untouched.Connectors.Length == 0,
    "Default anchors must be idempotent and isolated from shared templates and other kittens.");
Check(kitten.Connectors.Select(c => c.Id).SequenceEqual(SpiffLayout.Anchors.Select(a => a.Name)),
    "Default nodes keep their layout order (connections are saved by index).");
var up = SpiffConnectors.Find(kitten, SpiffLayout.Neck)!;
var down = SpiffConnectors.Find(kitten, SpiffLayout.LeftFoot)!;
int downIndex = Array.IndexOf(kitten.Connectors, down);
var torso = SpiffConnectors.Find(kitten, SpiffLayout.Torso)!;
Check(Near(double3.UnitX.Transform(up.Asmb2ParentAsmb), -double3.UnitZ), "Neck normal must be -Z (up into the head).");
Check(Near(double3.UnitX.Transform(down.Asmb2ParentAsmb), double3.UnitZ), "Foot normals must be +Z (down), so foot rockets push head-wards.");
Check(Near(double3.UnitX.Transform(torso.Asmb2ParentAsmb), -double3.UnitX), "Torso normal must point back to the spine.");
Check(Near(SpiffConnectors.Find(kitten, SpiffLayout.RightFoot)!.PositionParentAsmb, new double3(0, 0.108, -0.06)), "Right foot node sits in the right foot.");
Check(up.Capabilities == ConnectorCapabilityFlags.BulkFluid, "Anchors must opt into bulk fuel flow.");
Part.Connection.Connect(up, TankEndpoint("Tank"));
Check(!SpiffConnectors.Update(up, double3.Zero, double3.UnitX, .1) && !SpiffConnectors.Remove(up),
    "Connected anchors must reject edits and removal.");
Check(!SpiffConnectors.RemoveAll(kitten) && kitten.Connectors.Length == nodes, "Remove all must be atomic if occupied.");
kitten.Scale = new double3(2);
Check(SpiffConnectors.Update(down, new double3(.1, .2, -.3), double3.UnitY, .2), "Disconnected edit should work.");
Check(Near(down.Authored.Transform.PositionValue, down.PositionParentAsmb / 2), "Authored offset must survive future scale refresh.");
Reject(() => SpiffConnectors.Update(down, new double3(double.NaN), double3.UnitZ, .1), "NaN must be rejected.");
Reject(() => SpiffConnectors.Add(kitten, "bad", double3.Zero, double3.Zero, .1), "Zero direction must be rejected.");

uint next = 1;
PartInstance saved = kitten.GetReferenceWithChildren(ref next);
Check(saved.Components.OfType<SpiffAnchorModule.SaveData>().Single().Payload.StartsWith(SpiffConnectorData.Marker, StringComparison.Ordinal), "The real serialization postfix must emit metadata.");
Check(saved.ConnectedIndices.SequenceEqual(new[] { 0 }), "Connected indexes must remain stock-shaped.");
var serializer = SpiffAnchorSerializers.Create(typeof(PartInstance));
using var writer = new StringWriter();
serializer.Serialize(writer, saved);
using var reader = new StringReader(writer.ToString());
var loaded = (PartInstance)serializer.Deserialize(reader)!;
foreach (var nativeSerializer in new[] { GameSaves.UniverseSerializer, VehicleSaves.VehicleSerializer })
{
    object root = nativeSerializer == GameSaves.UniverseSerializer
        ? new UniverseData { Root = saved } : new VehicleSaveData { Root = saved };
    using var nativeWriter = new StringWriter(); nativeSerializer.Serialize(nativeWriter, root);
    using var nativeReader = new StringReader(nativeWriter.ToString());
    object restored = nativeSerializer.Deserialize(nativeReader)!;
    var nativePart = restored is UniverseData world ? world.Root! : ((VehicleSaveData)restored).Root!;
    Check(new Part(nativePart, null).Connectors.Length == nodes, "Both patched native serializer getters round-trip anchors.");
}
string payload = saved.Components.OfType<SpiffAnchorModule.SaveData>().Single().Payload;
StaleConnectorChecks.Run(shared.Id, payload, Check);
// The saved mode rides in the anchor record.
SpiffModeStore.Capturer = root => ReferenceEquals(root, kitten) ? "{\"Version\":1}" : "";
uint modeIds = 1;
var withMode = kitten.GetReferenceWithChildren(ref modeIds);
Check(withMode.Components.OfType<SpiffAnchorModule.SaveData>().Single().Mode == "{\"Version\":1}", "The mode record is saved with the anchors.");
using (var modeWriter = new StringWriter())
{
    serializer.Serialize(modeWriter, withMode);
    using var modeReader = new StringReader(modeWriter.ToString());
    var modeLoaded = new Part((PartInstance)serializer.Deserialize(modeReader)!, null);
    Check(SpiffModeStore.TryTake(modeLoaded, out var mode) && mode == "{\"Version\":1}" && !SpiffModeStore.TryTake(modeLoaded, out _),
        "A loaded root part hands its saved mode over exactly once.");
}
Check(!SpiffModeStore.TryTake(new Part(loaded, null), out _), "Records saved in EVA mode carry no mode.");
SpiffModeStore.Capturer = root => throw new InvalidOperationException("boom");
Check(kitten.GetReferenceWithChildren(ref modeIds).Components.OfType<SpiffAnchorModule.SaveData>().Single().Mode == "",
    "A failing mode capture never fails the save.");
SpiffModeStore.Capturer = null;
var duplicate = new PartInstance { Components = { new SpiffAnchorModule.SaveData { Payload = payload }, new SpiffAnchorModule.SaveData { Payload = payload } } };
Reject(() => new Part("", shared, duplicate), "Duplicate anchor records must fail closed.");
Reject(() => new Part("", shared, new PartInstance { Components = { new SpiffAnchorModule.SaveData() } }),
    "Empty anchor envelopes must fail closed.");
var copied = new Part("", shared, loaded);
Check(copied.Id == "Hunter", "Constructor prefix must prevent metadata leaking into runtime ids.");
Check(copied.Connectors.Length == nodes && SpiffConnectors.GetOwned(copied).Count == nodes,
    "Constructor postfix must restore anchors before stock connection indexing.");
foreach (int index in loaded.ConnectedIndices) Part.Connection.Connect(copied.Connectors[index], TankEndpoint("CopyTank"));
Check(copied.Connectors[0].Connection != null && Near(copied.Connectors[downIndex].PositionParentAsmb, down.PositionParentAsmb),
    "XML/copy round-trip must preserve occupancy index and edited poses.");
Check(copied.Connectors[0] != up, "Copies own independent connector instances.");

// KSA 5707: save load reaches the private constructor without the public 4-argument one.
PartTemplate.Library[shared.Id] = shared;
var reloaded = new Part(loaded, null);
Check(reloaded.Id == "Hunter" && reloaded.Connectors.Length == nodes && SpiffConnectors.GetOwned(reloaded).Count == nodes,
    "Save load through Part(PartInstance, Part) must decode the marker exactly once.");
foreach (int index in loaded.ConnectedIndices) Part.Connection.Connect(reloaded.Connectors[index], TankEndpoint("ReloadTank"));
Check(reloaded.Connectors[0].Connection != null, "Loaded anchors must accept stock connection regeneration by index.");

// KSA 5707 PartCloner (Copy Tree, symmetry): copies rebuild template connectors, then reconnect by source index.
var clone = new Part(kitten, null);
Check(clone.Connectors.Length == kitten.Connectors.Length && SpiffConnectors.GetOwned(clone).Count == nodes
    && clone.Connectors.All(c => c.Connection == null) && clone.Connectors[0] != up,
    "Copies must re-create independent, unconnected anchors.");
Check(clone.Connectors.Select(c => c.Id).SequenceEqual(kitten.Connectors.Select(c => c.Id))
    && Near(clone.Connectors[downIndex].PositionParentAsmb, down.PositionParentAsmb) && Near(clone.Connectors[downIndex].Scale, down.Scale),
    "Copies must preserve anchor order, poses and radii.");
Part.Connection.Connect(clone.Connectors[saved.ConnectedIndices[0]], TankEndpoint("CloneTank"));
Check(clone.Connectors[0].Connection != null, "Cloned connections indexed from the source must resolve.");
Check(new Part(untouched, null).Connectors.Length == 0 && new Part(TankEndpoint("Plain").Parent, null).Connectors.Length == 0,
    "Copies of unmodified kittens and stock parts gain no anchors.");
reloaded.Connectors[0].Connection!.Disconnect();
clone.Connectors[0].Connection!.Disconnect();
Check(SpiffConnectors.RemoveAll(reloaded) && SpiffConnectors.RemoveAll(clone), "Loaded and cloned anchors remain removable.");
Reject(() => new Part("bad", shared, new PartInstance { Components = { new SpiffAnchorModule.SaveData { Payload = "spacecat-spiff:v2:unknown" } } }), "Unknown version must fail before stock reconstruction.");
Reject(() => new Part("bad", shared, new PartInstance { Components = { new SpiffAnchorModule.SaveData { Payload = "spacecat-spiff:v1:garbage" } } }), "Malformed marker must fail closed.");
var changedTemplate = new PartTemplate();
changedTemplate.Connectors.Add(new Part.Connector.TemplateBase());
Reject(() => new Part("bad", changedTemplate, loaded), "Changed stock connector indexes must fail closed.");
var data = SpiffAnchorSerializers.Decode(saved, shared)!;
data.Anchors[0].Position = new[] { double.PositiveInfinity, 0d, 0d };
Reject(() => data.Restore(new Part("bad", shared)), "Nonfinite restored coordinates must be rejected.");
Check(!untouched.GetReferenceWithChildren(ref next).Components.OfType<SpiffAnchorModule.SaveData>().Any(),
    "Unmodified kittens must never receive a persistence marker.");
up.Connection!.Disconnect();
Check(SpiffConnectors.RemoveAll(kitten) && kitten.Connectors.Length == 0, "Disconnected removal must restore original connector list.");
var otherKitten = new Part("Polaris", shared);
SpiffConnectors.EnsureDefaults(otherKitten);
Part.Connection.Connect(copied.Connectors[1], otherKitten.Connectors[0]);
Check(!SpiffConnectorUnload.PrepareForUnload() && copied.Connectors.Length == nodes && copied.Connectors[1].Connection != null,
    "Unload must refuse a conversion that would drop bulk-fluid capability and preserve the original anchors.");
copied.Connectors[1].Connection!.Disconnect();
Part.Connection.FailNextSurfaceConnection = true;
Check(!SpiffConnectorUnload.PrepareForUnload() && copied.Connectors.Length == nodes && copied.Connectors[0].Connection != null,
    "A refused replacement must roll back original links and retain serializable anchors.");
Check(SpiffConnectorUnload.PrepareForUnload(), "Ordinary attachments must convert safely on unload.");
Check(copied.Connectors.Length == 0 && copied.Connections.Count == 1 && copied.Tree.Recomputes > 0 && JobSystems.VehicleSolver.Waits > 0,
    "Unload must keep attached equipment, remove owned anchors and refresh graphs after waiting for the solver.");
Check(copied.Connections[0].HasCapabilities(ConnectorCapability.BulkFluid), "Unload must retain bulk propellant flow through the remaining stock tank endpoint.");
SpiffConnectorPatches.Remove(harmony);
StaleConnectorChecks.RunUnpatched(shared.Id, payload, Check);
Console.WriteLine("PASS: runtime node isolation, layout order and normals, saved mode round-trip, scale-safe edits, occupied guards, real Harmony constructor/serializer/5866 stale-connector bridge, XML/index round-trip, malformed saves and restoration.");
