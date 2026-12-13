using System.Text;
using System.Xml.Serialization;
using System.Xml.Linq;
using KSA;
using Purr2D2.Rendering;
using Purr2D2.Cutting;

// Runs against real KSA types and managed content collections, without a renderer or physics world.
internal static class FragmentTemplateChecks
{
    private static void Main()
    {
        FrameHooksChecks.Run();
        SliceDiagnosticsChecks.Run();
        SliceWorkerDiagnosticsChecks.Run();
        SliceWorkerHooksChecks.Run();
        QuietSliceHooksChecks.Run();
        EnvironmentLightingChecks.Run();
        ClutterFoliageHostChecks.Run();
        SwimmingAnimationHostChecks.Run();
        SaberWaterHostChecks.Run();
        CapEmissionHostChecks.Run();
        FragmentContentHostChecks.Run();
        SliceSourceMassHostChecks.Run();
        SpinDampingHostChecks.Run();
        NativeInteriorShellChecks.Run();
        CheckWoodMaterial();
        var xml = Encoding.UTF8.GetBytes("""
            <Assets>
              <SubPart Id="fragment_solid"><Components>
                <MeshView Key="pick"><Mesh Ref="pick_mesh"/></MeshView>
                <PartModel Key="skin"><Mesh Ref="skin_mesh"/><Material Ref="metal"/><ShadowCaster>true</ShadowCaster></PartModel>
                <PartModelGlass Key="window"><Mesh Ref="window_mesh"/><Material Ref="glass"/></PartModelGlass>
              </Components></SubPart>
              <Part Id="fragment">
                <Components><Collider Key="collider"><Colliders><ConvexHull Key="hull"><Mesh Ref="collision_mesh"/></ConvexHull></Colliders></Collider></Components>
                <SubParts><SubPart Ref="fragment_solid" Key="fragment_solid"/></SubParts>
                <InertMasses><CustomMass><Mass Kg="42"/><MassSpecificInertia Ixx="1" Iyy="2" Izz="3"/></CustomMass></InertMasses>
              </Part>
            </Assets>
            """);
        bool rejected = false;
        try { FragmentTemplateLoader.Read(new XmlSerializer(typeof(AssetBundle)), xml, "fragment", 2); }
        catch (InvalidDataException) { rejected = true; }
        if (!rejected) throw new Exception("The component-loss regression must be detected before registration.");
        var serializer = FragmentTemplateLoader.CreateSerializer();
        var bundle = FragmentTemplateLoader.Read(serializer, xml, "fragment", 2);
        var root = bundle.Assets.OfType<PartTemplate>().Single(p => p.Id == "fragment");
        var visual = bundle.Assets.OfType<PartTemplate>().Single(p => p.Id == "fragment_solid");
        if (!root.IsHidden || !visual.IsHidden || root.IsSubPart || !visual.IsSubPart)
            throw new Exception("Generated debris must stay instantiable as parts/subparts but be absent from both editor catalogs.");
        if (root.Components.OfType<MeshViewModule.Template>().Any()
            || visual.Components.OfType<MeshViewModule.Template>().Single().MeshView.Ref != "pick_mesh")
            throw new Exception("Picking must stay on the visual subpart for native hover raycasts.");
        var hull = root.Components.OfType<ColliderModule.Template>().Single().Colliders.OfType<ConvexHullColliderTemplate>().Single();
        if (hull.Mesh?.Ref != "collision_mesh" || root.SubPartInstances.Count != 1
            || root.InertMasses.Single() is not CustomMassTemplate mass || mass.Mass.Kg != 42)
            throw new Exception("Fragment references, subparts or mass were not preserved.");
        if (!double.IsNaN(mass.Mass)) throw new Exception("Worker must not initialize native template data.");
        // Repeat to catch serializer state leaking across cuts; no global cache is involved.
        FragmentTemplateLoader.Read(serializer, xml, "fragment", 2);
        var document = XDocument.Parse(Encoding.UTF8.GetString(xml));
        var picker = document.Root!.Element("SubPart")!.Element("Components")!.Element("MeshView")!;
        picker.Remove();
        Reject(document, "Missing picking geometry must be rejected.");
        document.Root.Element("Part")!.Element("Components")!.Add(picker);
        Reject(document, "Picking geometry on the root is invisible to native hover raycasts.");
        picker.Remove();
        document.Root.Add(new XElement("SubPart", new XAttribute("Id", "orphan"), new XElement("Components", picker)));
        Reject(document, "An unattached template cannot supply the picking geometry.");
        var generated = SliceSample.Fragment();
        var merged = FragmentTemplateLoader.Read(serializer, generated.Xml, generated.Id, generated.Uploads.Length);
        var mergedRoot = merged.Assets.OfType<PartTemplate>().Single(p => p.Id == generated.Id);
        var mergedVisual = merged.Assets.OfType<SubPartTemplate>().Single();
        if (!mergedRoot.IsHidden || !mergedVisual.IsHidden)
            throw new Exception("Newly sliced roots and visual subparts must be hidden from the vehicle editor.");
        if (mergedRoot.SubPartInstances.Count != 1 || mergedRoot.SubPartInstances.Single().Ref != mergedVisual.Id
            || mergedVisual.Components.OfType<PartModelModule.Template>().Count() != 3
            || mergedVisual.Components.OfType<PartModelGlassModule.Template>().Count() != 1
            || mergedVisual.Components.OfType<MeshViewModule.Template>().Single().MeshView.Ref != generated.Id + "_hull")
            throw new Exception("Actual KSA XML loader lost merged fragment material/glass/picking modules.");
        FragmentTopology.Remember(XDocument.Parse(Encoding.UTF8.GetString(generated.Xml)));
        if (FragmentTopology.Find(generated.Id) == null) throw new Exception("Generated XML did not restore its durable topology.");
        // Hiding is repeated when native tags were already resolved by OnDataLoad.
        var parts = merged.Assets.OfType<PartTemplate>().ToArray(); var structural = new EditorTag("Structural");
        parts[0].EditorTags.Add(structural);
        FragmentTemplateLoader.HideFromEditor(merged); FragmentTemplateLoader.HideFromEditor(merged);
        if (parts.Any(p => !p.IsHidden || p.EditorTags.Count(t => t == EditorTag.Hidden) != 1) || !parts[0].EditorTags.Contains(structural))
            throw new Exception("Debris visibility must be idempotent and preserve native tags.");
        Console.WriteLine("PASS: actual KSA XML retains visual-subpart picking, render/glass/collider modules and mass; missing, misplaced and unattached picking and the plain serializer are rejected");
        Console.WriteLine("PASS: actual KSA XML decodes generated merged fragment with one visual SubPart, four render surfaces and durable topology metadata");
        Console.WriteLine("PASS: debris roots/subparts are editor-hidden; hiding again preserves native tags");

        void Reject(XDocument input, string message)
        {
            try { FragmentTemplateLoader.Read(serializer, Encode(input), "fragment", 2); }
            catch (InvalidDataException) { return; }
            throw new Exception(message);
        }
        static byte[] Encode(XDocument input) => Encoding.UTF8.GetBytes(input.ToString());
    }

    private static void CheckWoodMaterial()
    {
        using var stream = File.OpenRead("Assets/purr2d2.xml");
        var assets = (AssetBundle)new XmlSerializer(typeof(AssetBundle)).Deserialize(stream)!;
        var wood = assets.Assets.OfType<PbrMaterialReference>().Single(m => m.Id == FragmentAssetWriter.WoodCapMaterial);
        var metal = assets.Assets.OfType<PbrMaterialReference>().Single(m => m.Id == FragmentAssetWriter.CapMaterial);
        if (wood.DiffuseReference?.Ref != "Purr2D2_WoodCutSurface_Diffuse"
            || wood.NormalReference?.Ref != "Purr2D2_WoodCutSurface_Normal"
            || wood.PBRMap?.Ref != "Purr2D2_WoodCutSurface_AoRoughMetal"
            || wood.EmissiveMap != null || wood.AlphaMap != null || metal.EmissiveMap?.Ref != "EmptyWhite")
            throw new Exception("Native asset XML lost opaque nonemissive wood maps or changed the generic metal material.");
        var generated = SliceSample.Fragment(wood: true);
        var decoded = FragmentTemplateLoader.Read(FragmentTemplateLoader.CreateSerializer(), generated.Xml, generated.Id, generated.Uploads.Length);
        var woodModel = decoded.Assets.OfType<PartTemplate>().SelectMany(p => p.Components).OfType<PartModelModule.Template>()
            .Single(p => p.Material?.Ref == FragmentAssetWriter.WoodCapMaterial);
        if (woodModel.Mesh?.Ref.EndsWith("_cap", StringComparison.Ordinal) != true || !woodModel.ShadowCaster)
            throw new Exception("Native generated wood cap XML lost its real opaque shadow-casting model.");
        Console.WriteLine("PASS: actual native XML loader retains separate opaque nonemissive wood texture maps, original generic metal emission and generated solid wood cap model");
    }
}
