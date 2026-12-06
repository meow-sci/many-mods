using System.Text;
using System.Text.Json;
using System.Xml.Linq;
using NUnit.Framework;

namespace purrTTY.Display.Tests;

/// <summary>
/// Checks the shipped Flat Terminal part offline, as KSA will load it: every file path and Ref in
/// FlatTerminal.xml resolves, every mesh is in the GLB with untransformed nodes, PartModel keys are
/// unique, and the Screen placement turns the screen frame into part space the way the in-world
/// terminal binding (TerminalScreen) assumes.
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

    [Test]
    public void ScreenPlacement_MapsTheScreenFrameIntoPartSpace()
    {
        var placement = Xml().Root!.Element("Part")!.Element("SubParts")!.Elements("SubPart")
            .Single(e => (string?)e.Attribute("Key") == "Screen");
        Assert.That((string)placement.Attribute("Ref")!, Is.EqualTo("purrTTY_Screen_SubPart"));

        var transform = placement.Element("Transform")!;
        double Read(string element, string axis, double fallback) =>
            (double?)transform.Element(element)?.Attribute(axis) ?? fallback;

        // KSA's QuaternionEx.CreateFromXyzRadians, as decompiled.
        double ax = Read("Rotation", "X", 0), ay = Read("Rotation", "Y", 0), az = Read("Rotation", "Z", 0);
        double c1 = Math.Cos(ax / 2), c2 = Math.Cos(ay / 2), c3 = Math.Cos(az / 2);
        double s1 = Math.Sin(ax / 2), s2 = Math.Sin(ay / 2), s3 = Math.Sin(az / 2);
        double w = c1 * c2 * c3 + s1 * s2 * s3;
        double x = -c1 * s2 * s3 + c2 * c3 * s1;
        double y = c1 * c3 * s2 + s1 * c2 * s3;
        double z = c1 * c2 * s3 - s1 * c3 * s2;

        static (double, double, double) Rotate(double qx, double qy, double qz, double qw, (double X, double Y, double Z) v)
        {
            // v' = v + 2w(q x v) + 2 q x (q x v)
            double tx = 2 * (qy * v.Z - qz * v.Y), ty = 2 * (qz * v.X - qx * v.Z), tz = 2 * (qx * v.Y - qy * v.X);
            return (v.X + qw * tx + (qy * tz - qz * ty),
                    v.Y + qw * ty + (qz * tx - qx * tz),
                    v.Z + qw * tz + (qx * ty - qy * tx));
        }

        // Screen right/up/out land on part -Y/-X/-Z: the bezel's (x, y, z) -> (-y, -x, -z) bake.
        AssertVector(Rotate(x, y, z, w, (1, 0, 0)), (0, -1, 0));
        AssertVector(Rotate(x, y, z, w, (0, 1, 0)), (-1, 0, 0));
        AssertVector(Rotate(x, y, z, w, (0, 0, 1)), (0, 0, -1));

        // The panel plane sits 28.5 mm out from the mounting back, inside the 31.5 mm bezel.
        Assert.That(Read("Position", "Z", 0), Is.EqualTo(-0.0285).Within(1e-9));
        Assert.That(Read("Scale", "X", 1), Is.EqualTo(0.252).Within(1e-9));
        Assert.That(Read("Scale", "Y", 1), Is.EqualTo(0.200).Within(1e-9));
    }

    private static void AssertVector((double X, double Y, double Z) actual, (double X, double Y, double Z) expected)
    {
        Assert.That(actual.X, Is.EqualTo(expected.X).Within(1e-6));
        Assert.That(actual.Y, Is.EqualTo(expected.Y).Within(1e-6));
        Assert.That(actual.Z, Is.EqualTo(expected.Z).Within(1e-6));
    }
}
