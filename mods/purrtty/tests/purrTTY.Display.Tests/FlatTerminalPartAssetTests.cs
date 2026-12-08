using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using NUnit.Framework;

namespace purrTTY.Display.Tests;

/// <summary>
/// Checks the shipped Flat Terminal part offline, as KSA will load it: every file path and Ref in
/// FlatTerminal.xml resolves, every mesh is in the GLB with untransformed nodes, PartModel keys are
/// unique, and both orientations place the shared Screen, Marker and StatusLight sub-parts in the
/// screen frame the in-world terminal binding (TerminalScreen) assumes.
/// </summary>
[TestFixture]
public sealed class FlatTerminalPartAssetTests
{
    private static string Root => Path.Combine(TestContext.CurrentContext.TestDirectory, "FlatTerminal");

    private static XDocument Xml() => XDocument.Load(Path.Combine(Root, "FlatTerminal.xml"));

    private static JsonDocument GlbJson(string path)
    {
        byte[] bytes = File.ReadAllBytes(path);
        Assert.That(Encoding.ASCII.GetString(bytes, 0, 4), Is.EqualTo("glTF"));
        int jsonLength = BitConverter.ToInt32(bytes, 12);
        Assert.That(Encoding.ASCII.GetString(bytes, 16, 4), Is.EqualTo("JSON"));
        return JsonDocument.Parse(bytes.AsMemory(20, jsonLength));
    }

    private static HashSet<string> Ids(XDocument doc, string element) =>
        doc.Root!.Elements(element).Select(e => (string)e.Attribute("Id")!).ToHashSet();

    [Test]
    public void EveryPath_Exists()
    {
        foreach (var path in Xml().Descendants().Select(e => (string?)e.Attribute("Path")).OfType<string>())
        {
            Assert.That(File.Exists(Path.Combine(Root, path)), Is.True, path);
        }
    }

    [Test]
    public void EveryMeshRef_IsAnUntransformedMeshInTheAtlas()
    {
        var doc = Xml();
        var atlas = doc.Root!.Element("MeshAtlas")!;
        using var glb = GlbJson(Path.Combine(Root, (string)atlas.Attribute("Path")!));
        var meshes = glb.RootElement.GetProperty("meshes").EnumerateArray()
            .Select(m => m.GetProperty("name").GetString()!).ToHashSet();

        foreach (var node in glb.RootElement.GetProperty("nodes").EnumerateArray())
        {
            // KSA never reads node transforms: geometry must be baked.
            foreach (var key in new[] { "translation", "rotation", "scale", "matrix" })
            {
                Assert.That(node.TryGetProperty(key, out _), Is.False, $"{node.GetProperty("name")} has {key}");
            }
        }

        var refs = doc.Descendants("Mesh").Select(e => (string)e.Attribute("Ref")!).Distinct().ToList();
        Assert.That(refs, Is.Not.Empty);
        Assert.That(refs, Is.SubsetOf(meshes));
    }

    [Test]
    public void MaterialAndTextureRefs_Resolve()
    {
        var doc = Xml();
        var textures = Ids(doc, "Texture");
        var materials = Ids(doc, "PbrMaterial");
        foreach (var material in doc.Root!.Elements("PbrMaterial"))
        {
            foreach (var slot in new[] { "Diffuse", "Normal", "AoRoughMetal" })
            {
                Assert.That(textures, Does.Contain((string)material.Element(slot)!.Attribute("Ref")!), slot);
            }

            if (material.Element("Emissive") is { } emissive)
            {
                Assert.That(textures, Does.Contain((string)emissive.Attribute("Ref")!));
            }
        }

        Assert.That(doc.Descendants("Material").Select(e => (string)e.Attribute("Ref")!).Distinct(), Is.SubsetOf(materials));
    }

    [Test]
    public void SubPartRefs_ResolveAndModelKeysAreUnique()
    {
        var doc = Xml();
        var subParts = Ids(doc, "SubPart");
        var placed = doc.Root!.Elements("Part").Descendants("SubPart").Select(e => (string)e.Attribute("Ref")!).Distinct();
        Assert.That(placed, Is.SubsetOf(subParts));

        // KSA caches PartModel by Key alone, process-wide.
        var keys = doc.Descendants("PartModel").Select(e => (string)e.Attribute("Key")!).ToList();
        Assert.That(keys, Is.Unique);
        Assert.That(keys, Has.All.StartsWith("purrTTY_"));
    }

    private static IEnumerable<XElement> HeadParts() =>
        Xml().Root!.Elements("Part").Where(p => p.Attribute("Parent") == null);

    [Test]
    public void BothOrientations_ShareTheSubPartsAndPlaceThemInTheScreenFrame()
    {
        var expected = new Dictionary<string, (double W, double H, double OuterH)>
        {
            ["purrTTY_FlatTerminal_Charcoal"] = (0.252, 0.200, 0.221),         // landscape: panel, bezel height
            ["purrTTY_FlatTerminalPortrait_Charcoal"] = (0.200, 0.252, 0.2716), // portrait
        };
        Assert.That(HeadParts().Select(p => (string)p.Attribute("Id")!), Is.EquivalentTo(expected.Keys));

        foreach (var part in HeadParts())
        {
            var id = (string)part.Attribute("Id")!;
            var placements = part.Element("SubParts")!.Elements("SubPart").ToList();
            // Saved craft pair sub-parts by order: append only.
            Assert.That(placements.Select(e => (string)e.Attribute("Key")!),
                Is.EqualTo(new[] { "Bezel", "Screen", "Marker", "StatusLight" }), id);
            Assert.That(placements.Select(e => (string)e.Attribute("Ref")!).Skip(1),
                Is.EqualTo(new[] { "purrTTY_Screen_SubPart", "purrTTY_FlatTerminal_Marker", "purrTTY_FlatTerminal_StatusLight" }), id);

            foreach (var placement in placements.Skip(1))
            {
                var t = placement.Element("Transform")!;
                var q = Quaternion(t);
                // Screen right/up/out land on part -Y/-X/-Z: the bezel's (x, y, z) -> (-y, -x, -z) bake.
                AssertVector(Rotate(q, (1, 0, 0)), (0, -1, 0));
                AssertVector(Rotate(q, (0, 1, 0)), (-1, 0, 0));
                AssertVector(Rotate(q, (0, 0, 1)), (0, 0, -1));
            }

            var screen = placements[1].Element("Transform")!;
            Assert.That(Read(screen, "Position", "Z", 0), Is.EqualTo(-0.0285).Within(1e-9), id);
            Assert.That(Read(screen, "Scale", "X", 1), Is.EqualTo(expected[id].W).Within(1e-9), id);
            Assert.That(Read(screen, "Scale", "Y", 1), Is.EqualTo(expected[id].H).Within(1e-9), id);

            // The marker's origin is the middle of the top edge (part -X is screen up), on the front face.
            var marker = placements[2].Element("Transform")!;
            Assert.That(-Read(marker, "Position", "X", 0), Is.EqualTo(expected[id].OuterH / 2).Within(1e-9), id);
            Assert.That(Read(marker, "Position", "Y", 0), Is.EqualTo(0).Within(1e-9), id);
            Assert.That(Read(marker, "Position", "Z", 0), Is.EqualTo(-0.0315).Within(1e-9), id);

            // The status light sits on the front face of the bottom border, below the screen.
            var light = placements[3].Element("Transform")!;
            Assert.That(Read(light, "Position", "Z", 0), Is.EqualTo(-0.0315).Within(1e-9), id);
            Assert.That(Read(light, "Position", "X", 0), Is.GreaterThan(expected[id].H / 2 + 0.005), id);
        }
    }

    [Test]
    public void PortraitBezel_IsTheLandscapeBezelTurnedAQuarter()
    {
        var bezel = Xml().Root!.Elements("Part")
            .Single(p => (string?)p.Attribute("Id") == "purrTTY_FlatTerminalPortrait_Charcoal")
            .Element("SubParts")!.Elements("SubPart").First();
        var q = Quaternion(bezel.Element("Transform")!);
        // The landscape bezel is 0.2716 m along part Y and 0.221 m along part X; portrait swaps them.
        var y = Rotate(q, (0, 1, 0));
        Assert.That(Math.Abs(y.X), Is.EqualTo(1).Within(1e-6));
        AssertVector(Rotate(q, (0, 0, 1)), (0, 0, 1));
    }

    private static double Read(XElement transform, string element, string axis, double fallback) =>
        (double?)transform.Element(element)?.Attribute(axis) ?? fallback;

    private static (double X, double Y, double Z, double W) Quaternion(XElement transform)
    {
        // KSA's QuaternionEx.CreateFromXyzRadians, as decompiled.
        double ax = Read(transform, "Rotation", "X", 0), ay = Read(transform, "Rotation", "Y", 0), az = Read(transform, "Rotation", "Z", 0);
        double c1 = Math.Cos(ax / 2), c2 = Math.Cos(ay / 2), c3 = Math.Cos(az / 2);
        double s1 = Math.Sin(ax / 2), s2 = Math.Sin(ay / 2), s3 = Math.Sin(az / 2);
        return (-c1 * s2 * s3 + c2 * c3 * s1, c1 * c3 * s2 + s1 * c2 * s3, c1 * c2 * s3 - s1 * c3 * s2,
                c1 * c2 * c3 + s1 * s2 * s3);
    }

    private static (double X, double Y, double Z) Rotate((double X, double Y, double Z, double W) q, (double X, double Y, double Z) v)
    {
        // v' = v + 2w(q x v) + 2 q x (q x v)
        double tx = 2 * (q.Y * v.Z - q.Z * v.Y), ty = 2 * (q.Z * v.X - q.X * v.Z), tz = 2 * (q.X * v.Y - q.Y * v.X);
        return (v.X + q.W * tx + (q.Y * tz - q.Z * ty),
                v.Y + q.W * ty + (q.Z * tx - q.X * tz),
                v.Z + q.W * tz + (q.X * ty - q.Y * tx));
    }

    private static void AssertVector((double X, double Y, double Z) actual, (double X, double Y, double Z) expected)
    {
        Assert.That(actual.X, Is.EqualTo(expected.X).Within(1e-6));
        Assert.That(actual.Y, Is.EqualTo(expected.Y).Within(1e-6));
        Assert.That(actual.Z, Is.EqualTo(expected.Z).Within(1e-6));
    }
}
