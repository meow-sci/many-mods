using System.Text;
using System.Xml.Linq;
using Brutal.Numerics;
using Purr2D2.Cutting;
using Purr2D2.Rendering;
using Purr2D2.Slicing;
using static SliceCutOracle;

/// <summary>What is written to disk: names, materials, identities and old saves.</summary>
internal static class SliceFragmentChecks
{
    internal static void Run(string fixtures) { Surfaces(); Identity(); Foliage(); Saved(fixtures); Limits(); }

    private static SliceInput Sample(Func<SliceMaterialData, SliceMaterialData>? change = null)
    {
        SliceMaterialData[] materials = [new("Metal", false), new("Metal", false), new("Metal", true), new(FragmentAssetWriter.CapMaterial, false)];
        if (change != null) materials[0] = change(materials[0]);
        var groups = materials.Select((_, i) => SliceShape.Box(new(i, 0, 0), new(i + 1, 1, 1)).Source(i)).ToArray();
        return new(groups, new(new(0, 1, 0), .4), materials.Index().ToDictionary(m => m.Index, m => m.Item), 12);
    }

    private static void Surfaces()
    {
        var asset = Cut(Sample(), recut: true).Slice.Fragments[0]; var xml = XDocument.Parse(Encoding.UTF8.GetString(asset.Xml)); var part = xml.Root!.Element("Part")!; var visual = xml.Root.Element("SubPart")!; var shown = visual.Element("Components")!;
        Require(asset.Uploads.Length == 3, "equal materials are drawn together, glass and cut faces on their own");
        Require(asset.Uploads.Count(u => u.Name.EndsWith("_cap", StringComparison.Ordinal)) == 1 && asset.Uploads.All(u => u.Name.StartsWith(asset.Id + "_s", StringComparison.Ordinal)), "surfaces are named after their fragment");
        Require((string?)part.Element("SubParts")!.Element("SubPart")!.Attribute("Ref") == (string?)visual.Attribute("Id") && shown.Elements("PartModelGlass").Count() == 1
            && (string?)shown.Element("MeshView")!.Element("Mesh")!.Attribute("Ref") == asset.Id + "_hull", "one subpart owns the surfaces and the picking mesh");
        Require((double)part.Element("InertMasses")!.Element("CustomMass")!.Element("Mass")!.Attribute("Kg")! == asset.MassKg && asset.Sparks.Length is > 0 and <= 24, "mass and sparks are exported");
        var wood = SliceGeometryWork.Calculate(Sample() with { CutKind = SliceCutKind.Wood }, default, _ => { }).Fragments[0]; var woodXml = XDocument.Parse(Encoding.UTF8.GetString(wood.Xml));
        Require(wood.Uploads.Count(u => u.Name.EndsWith("_cap", StringComparison.Ordinal)) == 2 && FragmentTopology.Read(woodXml).CutKind == SliceCutKind.Wood
            && woodXml.Descendants("Material").Any(m => (string?)m.Attribute("Ref") == FragmentAssetWriter.WoodCapMaterial), "wood has its own cut face, and stays wood");
        Console.WriteLine("PASS: surfaces, names and properties of saved fragments");
    }

    private static void Identity()
    {
        static string Id(SliceInput input) => SliceGeometryWork.Calculate(input, default, _ => { }).Fragments[0].Id;
        var sample = Sample(); string id = Id(sample);
        var first = SliceGeometryWork.Calculate(sample, default, _ => { }); var second = SliceGeometryWork.Calculate(Sample(), default, _ => { });
        Require(first.Fragments.Zip(second.Fragments).All(f => f.First.Id == f.Second.Id && f.First.Glb.AsSpan().SequenceEqual(f.Second.Glb) && f.First.Xml.AsSpan().SequenceEqual(f.Second.Xml)), "the same cut gives the same files");
        string[] others = [Id(sample with { MassKg = 13 }), Id(sample with { Plane = new(new(0, 1, 0), .4001) }), Id(sample with { CutKind = SliceCutKind.Wood }), Id(Sample(m => m with { Id = "Other" })), Id(Sample(m => m with { Glass = true, Id = "Other" })),
            Id(Sample(m => m with { ClutterColor = 0x80a0c003u })), Id(Sample(m => m with { ClutterColor = 0x80a0c007u })), Id(Sample(m => m with { ClutterLuminosity = ClutterSurfaceTint.Luminosity(.5f) })),
            Id(Sample() with { Groups = [.. sample.Groups.Skip(1), SliceShape.Box(new(0, 0, 0), new(1, 1, 1.001f)).Source()] })];
        Require(others.Append(id).Distinct().Count() == others.Length + 1, "everything that is exported is part of the identity");
        using var cancelled = new CancellationTokenSource(); cancelled.Cancel(); bool stopped = false;
        try { SliceGeometryWork.Calculate(sample, cancelled.Token, _ => { }); } catch (OperationCanceledException) { stopped = true; }
        Require(stopped, "a cut can be cancelled");
        Console.WriteLine("PASS: identities of fragments");
    }

    private static void Foliage()
    {
        var leaves = new SliceShape(); // Cards above, below and across the cut.
        foreach (float y in new[] { .1f, .5f, 1.5f }) leaves.Triangle(new(0, y, 2), new(1, y, 2), new(1, y + .4f, 2)).Triangle(new(0, y, 2), new(1, y + .4f, 2), new(0, y + .4f, 2));
        foreach (var (twoSided, keep) in new[] { (false, false), (true, false), (true, true) })
        {
            var materials = new Dictionary<int, SliceMaterialData> { [0] = new("Bark", false), [1] = new("Leaf", false, 7, 9, true, twoSided, keep) };
            var input = new SliceInput([SliceShape.Box(new(0, 0, 0), new(1, 2, 1)).Source()], new(new(0, 1, 0), .7), materials, 10) { Foliage = leaves.Source(1), CutKind = SliceCutKind.Wood, SolidWood = true };
            var (slice, _) = Cut(input); double area = 0;
            foreach (var asset in slice.Fragments)
            {
                var upload = asset.Uploads.Single(u => u.Name.Contains("_fol", StringComparison.Ordinal)); var (positions, normals, _, indices) = Decode(upload); int canonical = twoSided ? indices.Length / 2 : indices.Length;
                for (int i = 0; i < canonical; i += 3) area += float3.Cross(positions[indices[i + 1]] - positions[indices[i]], positions[indices[i + 2]] - positions[indices[i]]).Length() / 2;
                if (twoSided) Require(normals[indices[canonical]] == (keep ? normals[indices[0]] : -normals[indices[0]]), "the backs of leaves are lit as the material says");
            }
            Require(Math.Abs(area - 1.2) < 1e-5, $"leaves are cut, not lost: {area} of 1.2 m²");
            foreach (var asset in slice.Fragments)
                Require(Cut(Restore(asset, new(new(.2, 1, 0), 0)), recut: true).Slice.Fragments.All(f => XDocument.Parse(Encoding.UTF8.GetString(f.Xml)).Descendants("Foliage").All(x => (bool)x.Attribute("DoubleSided")! == twoSided)), "a second cut keeps the leaves' material");
        }
        Console.WriteLine("PASS: leaf cards");
    }

    private static void Saved(string fixtures)
    {
        // The piece FragmentContentHostChecks keeps as an example of the current save version.
        string saved = Directory.GetFiles(fixtures, "saved-piece-v*.xml").Single();
        byte[] xml = File.ReadAllBytes(saved), glb = File.ReadAllBytes(Path.ChangeExtension(saved, ".glb")); var document = XDocument.Parse(Encoding.UTF8.GetString(xml)); string id = (string)document.Root!.Element("Part")!.Attribute("Id")!;
        FragmentTopology.Remember(document); Require(FragmentTopology.Find(id) != null && FragmentTopology.Find("CoreFuelTankA") == null, "saved fragments are recognised, parts are not");
        Cut(Restore(xml, glb, new(new(0, 0, 1), 0), 7), recut: true);
        foreach (var damage in new Action<XDocument>[] { x => x.Root!.Element("Purr2D2SliceTopology")!.Remove(), x => x.Descendants("Run").First().SetAttributeValue("Solid", 9), x => x.Descendants("Surface").First().Remove() })
        {
            var broken = XDocument.Parse(Encoding.UTF8.GetString(xml)); damage(broken); bool refused = false;
            try { FragmentTopology.Read(broken); } catch (InvalidDataException) { refused = true; }
            Require(refused, "a damaged save is not loaded");
        }
        Console.WriteLine("PASS: a saved fragment can be cut, a damaged one is refused");
    }

    private static void Limits()
    {
        // Far more materials than the game's parts have.
        var groups = Enumerable.Range(0, 150).Select(i => SliceShape.Box(new(i, 0, 0), new(i + 1, 1, 1)).Source(i)).ToArray();
        Require(Cut(new(groups, new(new(0, 1, 0), .5), SliceShapeChecks.Materials(150), 10)).Slice.Fragments[0].Uploads.Length == 151, "many materials");
        Console.WriteLine("PASS: a part with 150 materials");
    }
}
