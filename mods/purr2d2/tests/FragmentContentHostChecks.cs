using System.Reflection;
using System.Text;
using System.Xml.Linq;
using HarmonyLib;
using KSA;
using Purr2D2.Persistence;
using Purr2D2.Rendering;

/// <summary>Real 5801 collections, native source loader and production runtime registration; no GPU/FMOD/Bepu calls.</summary>
internal static class FragmentContentHostChecks
{
    private static void Main() => Run();

    internal static void Run()
    {
        CheckShippedSource();
        CheckSavedPieces();
        CheckRuntimeRegistration();
        CheckLifecycleHooks();
        ModLibrary.TagTable.ClearCollections();
    }

    private static void CheckShippedSource()
    {
        ModLibrary.TagTable.ClearCollections();
        var mod = new KSA.Mod { Id = "purr2d2", DirectoryPath = Directory.GetCurrentDirectory() };
        var source = Source(mod);
        Add(source, mod, "fixture-core.xml", """
            <Assets><Texture Id="EmptyNormal" Path="unused.png"/><Texture Id="EmptyWhite" Path="unused.png"/>
            <EditorTagDef Id="Hidden"/><EditorTagDef Id="Structural"/><ChannelGroup Id="SfxChannel"/></Assets>
            """);
        string[] files = Directory.GetFiles("Assets", "*.xml").Order(StringComparer.Ordinal).ToArray();
        foreach (string file in files) Add(source, mod, file, File.ReadAllText(file));
        // ShaderReference.OnDataLoad touches ShaderModuleUtils' native shaderc
        // initializer even with ReadPayloads=false. Isolate only that known native
        // boundary; every row still uses the real serializer/registry/resolver.
        var shaderBoundary = new Harmony("purr2d2.tests.content-shader-boundary");
        shaderBoundary.Patch(AccessTools.Method(typeof(ShaderReference), nameof(ShaderReference.OnDataLoad)),
            prefix: new HarmonyMethod(typeof(FragmentContentHostChecks), nameof(SkipNativeShaderInitialization)));
        try { Load(source); }
        finally { shaderBoundary.UnpatchAll(shaderBoundary.Id); }
        foreach (var row in source.Rows.Where(r => r.Name == "Shader"))
        {
            var shader = ModLibrary.Get<ShaderReference>((string)row.Attribute("Id")!);
            Check(shader.LocalPath == (string?)row.Attribute("Path") && File.Exists(mod.GetPath(shader.LocalPath)),
                "shipped native shader rows retain their actual IDs and source paths");
        }
        var hilt = ModLibrary.Get<PartTemplate>("Purr2D2_DroppedHilt");
        Check(hilt.IsHidden && hilt.Components.OfType<ColliderModule.Template>().Single().Colliders.Count == 1
            && hilt.InertMasses.Count == 1, "shipped hilt retains hidden tag, collider and mass");
        foreach (string id in new[] { "Purr2D2_PracticeBillet", "Purr2D2_PracticeTube" })
        {
            var part = ModLibrary.Get<PartTemplate>(id);
            Check(part.SubPartInstances.Count == 1 && part.SubPartInstances[0].Value != null
                && part.SubPartInstances[0].Key == id + "_Placed" && part.Connectors.Count == 2
                && part.Components.OfType<ColliderModule.Template>().Single().Colliders.Count == 1,
                "shipped practice part retains resolved placement, stable placement key, connectors and collider");
        }
        foreach (var row in source.Rows.Where(r => r.Name == "Sound"))
        {
            var sound = ModLibrary.Get<SoundBehavior>((string)row.Attribute("Id")!) as SoundReference;
            Check(sound != null && sound.ChannelGroupRef?.Value?.Id == "SfxChannel"
                && sound.SpatialSoundData?.Value != null && sound.SoundFiles.Count > 0
                && sound.SoundFiles.All(f => f.Value != null), "shipped sounds resolve hoisted files, channel and spatial data");
        }
        foreach (var row in source.Rows.Where(r => r.Name == "PbrMaterial"))
        {
            var material = ModLibrary.Get<PbrMaterialReference>((string)row.Attribute("Id")!);
            Check(material.DiffuseReference?.Value != null && material.NormalReference?.Value != null
                && material.PBRMap?.Value != null, "all shipped PBR maps resolve");
        }
        var cape = ModLibrary.Get<Gltf2Reference>("Purr2D2_Cape_Glb");
        Check(cape.Source?.Value != null && cape.MaterialReferences?.Count == 1
            && cape.MaterialReferences[0].AssetId == "Purr2D2_Cloth_Light", "cape source and material mapping survive native content loading");
        Console.WriteLine($"PASS: all {files.Length} shipped XML manifests decode/register/resolve through actual KSA ContentLoader, with names-only atlases; only native shader initialization is isolated");
    }

    /// <summary>Pieces written beside a save come back as the meshes and templates they were.</summary>
    private static void CheckSavedPieces()
    {
        ModLibrary.TagTable.ClearCollections();
        string directory = Path.GetFullPath(Path.Combine("artifacts/checks", "saved-pieces-" + Guid.NewGuid().ToString("N")));
        string saves = Path.Combine(directory, "saves"), save = Path.Combine(saves, "one"), library = Path.Combine(directory, "library");
        Directory.CreateDirectory(save); Directory.CreateDirectory(library);
        var mod = new KSA.Mod { Id = "FixtureSaved" };
        try
        {
            var current = SliceSample.Fragment();
            var (debrisId, debrisXml) = AuthoredDebrisAssets.Build(new(
                [new("FixtureAuthoredMesh", "FixtureMetal", false)], default, new(1, 2, 3), 1, 12));
            using (var writer = new SlicePieceFiles.Writer(save))
            {
                writer.Add(current.Id, SlicePieceFiles.Writer.Pack(current.Xml), SlicePieceFiles.Writer.Pack(current.Glb));
                writer.Add(debrisId, SlicePieceFiles.Writer.Pack(debrisXml), null);
                Check(!File.Exists(Path.Combine(save, SlicePieceFiles.FileName)), "an unfinished piece file is not visible as one");
                writer.Commit();
            }
            Check(Directory.GetFiles(save).Single().EndsWith(SlicePieceFiles.FileName, StringComparison.Ordinal), "one file beside the save holds its pieces");
            using (var reader = new SlicePieceFiles.Reader(save))
            {
                var piece = reader.Read(current.Id)!;
                Check(piece.Xml.SequenceEqual(current.Xml) && piece.Glb!.SequenceEqual(current.Glb), "a saved piece keeps every byte");
                var loaded = FragmentLoader.LoadSaved(piece.Id, piece.Xml, piece.Glb!, mod);
                Check(loaded.Uploads.Length == current.Uploads.Length && loaded.Uploads.Zip(current.Uploads)
                        .All(pair => pair.First.Name == pair.Second.Name && pair.First.Bytes.AsSpan().SequenceEqual(pair.Second.Bytes)),
                    "a restored piece uploads exactly what the cut uploaded");
                Check(loaded.Colliders.Length == 1 && loaded.Meshes[loaded.Colliders[0].Mesh].Id == current.Id + "_collision",
                    "a restored piece keeps its collision mesh");
                Check(loaded.Bundle.Assets.OfType<PartTemplate>().All(part => part.IsHidden), "restored pieces stay out of the vehicle editor");
                CheckExport(current.Id, current.Xml, loaded, current.Glb.Length);

                var debris = reader.Read(debrisId)!;
                var bundle = FragmentLoader.LoadSavedDebris(debrisId, debris.Xml);
                Check(debris.Glb == null && FragmentLoader.ExportedMeshes(debris.Xml).Length == 0
                    && FragmentLoader.MissingReference(bundle, []) == "FixtureAuthoredMesh",
                    "Furce debris has no meshes of its own and is refused when the part it came from is gone");
                var mesh = new MeshReference { Id = "FixtureAuthoredMesh" }; mesh.OnDataLoad(mod); FragmentAssetRegistration.Register(mesh);
                Check(FragmentLoader.MissingReference(bundle, []) == "FixtureMetal", "a missing material is found before anything is registered");
                var metal = new PbrMaterialReference { Id = "FixtureMetal" }; metal.OnDataLoad(mod); FragmentAssetRegistration.Register(metal);
                Check(FragmentLoader.MissingReference(bundle, []) == null, "debris loads while its source meshes and materials exist");
                Check(reader.Read("Purr2D2_Fragment_unknown") == null && reader.Read("../one/universe") == null && reader.Read("") == null,
                    "unknown pieces are absent, and a name from a save cannot lead out of the folder");
            }

            // The fallback for a game that changed its loader, and the normal way, read the same.
            Check(MemoryGltf.Supported, "this game version's glTF loader can read from memory");
            using (var memory = MemoryGltf.Open(current.Glb)) using (var file = MemoryGltf.FromTemporaryFile(current.Glb))
                for (int i = 0; i < current.MeshNames.Length; i++)
                    Check(FragmentLoader.Interleave(FragmentLoader.LoadMesh(memory, i, "m", mod)).Bytes.AsSpan()
                        .SequenceEqual(FragmentLoader.Interleave(FragmentLoader.LoadMesh(file, i, "m", mod)).Bytes), "meshes are the same from memory and from a file");

            // Whatever is wrong with a piece, reading it ends in an exception the caller can turn into "left out".
            var unknown = XDocument.Parse(Encoding.UTF8.GetString(current.Xml)); unknown.Root!.Element("Part")!.Add(new XElement("UnexpectedGeneratedComponent"));
            var topology = XDocument.Parse(Encoding.UTF8.GetString(current.Xml)); topology.Root!.Element("Purr2D2SliceTopology")!.SetAttributeValue("CutKind", "Cheese");
            foreach (var (what, xml) in new[] { ("cut-off XML", "<Assets><Part"), ("no XML", "nothing"), ("an unknown component", unknown.ToString()), ("an unknown kind of cut", topology.ToString()) })
                Fails(() => FragmentLoader.LoadSaved(current.Id, Encoding.UTF8.GetBytes(xml), current.Glb, mod), what);
            Fails(() => FragmentLoader.LoadSaved("Purr2D2_Fragment_other", current.Xml, current.Glb, mod), "another piece's description");
            Fails(() => FragmentLoader.LoadSaved(current.Id, current.Xml, SliceSample.Fragment(wood: true).Glb, mod), "another piece's meshes");
            foreach (int length in new[] { 0, 3, 11, 27, 200, current.Glb.Length / 2, current.Glb.Length - 4 })
                Fails(() => FragmentLoader.LoadSaved(current.Id, current.Xml, current.Glb[..length], mod), $"a mesh file of {length} bytes");
            var wild = (byte[])current.Glb.Clone(); wild.AsSpan(wild.Length - 4).Fill(0x7f);
            Fails(() => FragmentLoader.LoadSaved(current.Id, current.Xml, wild, mod), "an index outside the mesh");

            CheckDamagedFiles(save, current, debrisId);
            CheckDeletion(saves, save, library, current.Id);
            CheckFixture(current, mod);
            CheckPruning();
            Console.WriteLine("PASS: saved and Furce pieces load through the real KSA loader and export again; damaged ones are refused; missing ones are taken out of a save's data; deletion leaves the saves");
        }
        finally { Directory.Delete(directory, recursive: true); }

        void CheckExport(string id, byte[] xml, FragmentLoader.SavedFragment loaded, int atMost)
        {
            string[] names = FragmentLoader.ExportedMeshes(xml);
            byte[] glb = FragmentLoader.Export(names.Select(name => loaded.Meshes.Single(mesh => mesh.Id == name)).ToArray());
            Check(glb.Length <= atMost, "an exported piece is no larger than the cut's own file");
            var again = FragmentLoader.LoadSaved(id, xml, glb, mod);
            Check(again.Meshes.Zip(loaded.Meshes).All(pair => pair.First.Id == pair.Second.Id
                && FragmentLoader.Interleave(pair.First).Bytes.AsSpan().SequenceEqual(FragmentLoader.Interleave(pair.Second).Bytes)),
                "a piece exported from the game's meshes and loaded again is unchanged");
        }
    }

    private static void CheckDamagedFiles(string save, CpuFragmentAsset current, string debrisId)
    {
        string path = Path.Combine(save, SlicePieceFiles.FileName); byte[] good = File.ReadAllBytes(path);
        File.WriteAllBytes(path, good[..(good.Length / 2)]);
        using (var reader = new SlicePieceFiles.Reader(save))
            Check(reader.Problem != null && reader.Read(current.Id) == null, "a piece file that was cut short holds no pieces and says why");
        // Anywhere in a piece's packed data: gzip's checksum notices, and the other pieces are untouched.
        int refused = 0;
        for (int at = 200; at < current.Glb.Length / 4; at += 997)
        {
            var damaged = (byte[])good.Clone(); damaged[at] ^= 0x55; File.WriteAllBytes(path, damaged);
            using var reader = new SlicePieceFiles.Reader(save);
            try { _ = reader.Read(current.Id); } catch (Exception error) when (error is InvalidDataException or IOException) { refused++; }
            if (reader.Problem == null) Check(reader.Read(debrisId) != null, "one damaged piece does not take the others with it");
        }
        Check(refused > 0, "damaged pieces are refused");
        File.Delete(path);
        using (var reader = new SlicePieceFiles.Reader(save)) Check(reader.Problem == null && reader.Read(current.Id) == null, "a save without pieces is ordinary");
        File.WriteAllBytes(path, good);
        using (var empty = new SlicePieceFiles.Writer(save)) empty.Commit();
        Check(!File.Exists(path), "a save that has no pieces any more keeps no file");
        File.WriteAllBytes(path, good);
        using (var abandoned = new SlicePieceFiles.Writer(save)) abandoned.Add(debrisId, [1], null);
        Check(File.ReadAllBytes(path).SequenceEqual(good) && Directory.GetFiles(save).Length == 1, "a failed write leaves the earlier file and nothing else");
    }

    /// <summary>A piece as the current save version stores it. When it stops loading, existing saves do too.</summary>
    private static void CheckFixture(CpuFragmentAsset current, KSA.Mod mod)
    {
        string path = $"tests/fixtures/saved-piece-v{SaveData.Version}";
        if (Environment.GetEnvironmentVariable("PURR2D2_WRITE_FIXTURE") == "1")
        { File.WriteAllBytes(path + ".xml", current.Xml); File.WriteAllBytes(path + ".glb", current.Glb); }
        Check(File.Exists(path + ".xml"), "a new save version needs an example: delete the old tests/fixtures/saved-piece-v* and run this once with PURR2D2_WRITE_FIXTURE=1");
        byte[] xml = File.ReadAllBytes(path + ".xml"), glb = File.ReadAllBytes(path + ".glb");
        string id = (string)XDocument.Parse(Encoding.UTF8.GetString(xml)).Root!.Element("Part")!.Attribute("Id")!;
        try { Check(FragmentLoader.LoadSaved(id, xml, glb, mod).Uploads.Length == 4, "every surface of the example is there"); }
        catch (Exception error) { throw new Exception("Pieces in existing saves no longer load: raise SaveData.Version.", error); }
    }

    private static void CheckDeletion(string saves, string save, string library, string id)
    {
        // A save of an older version: its own file and its pieces in the library, nobody else's.
        string other = Path.Combine(saves, "other"), file = Path.Combine(save, SlicePieceFiles.FileName); Directory.CreateDirectory(other);
        byte[] pieces = File.ReadAllBytes(file); File.WriteAllBytes(Path.Combine(other, SlicePieceFiles.FileName), pieces);
        foreach (string name in new[] { id + ".xml", id + ".glb", "Purr2D2_Fragment_other.xml", "Purr2D2_Fragment_other.glb" }) File.WriteAllText(Path.Combine(library, name), name);
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(library)!, "outside.xml"), "not a piece");
        var (one, none) = SlicePieceFiles.DeleteSave(save, library, [id, "Purr2D2_Fragment_unknown", "../outside", ""]);
        Check(one is { Saves: 1, LibraryFiles: 2 } && none == 0 && !File.Exists(file) && File.Exists(Path.Combine(other, SlicePieceFiles.FileName))
            && Directory.GetFiles(library).Select(Path.GetFileName).Order().SequenceEqual(["Purr2D2_Fragment_other.glb", "Purr2D2_Fragment_other.xml"])
            && File.Exists(Path.Combine(Path.GetDirectoryName(library)!, "outside.xml")), "an outdated save's pieces go, those of other saves stay");
        Check(SlicePieceFiles.DeleteSave(Path.Combine(saves, "none"), null, [id]) is { Deleted.Any: false, Failed: 0 }, "an outdated save without pieces is fine");
        File.WriteAllBytes(file, pieces); Directory.Delete(other, recursive: true);

        File.WriteAllText(Path.Combine(save, "universe.xml"), "the save"); File.WriteAllText(Path.Combine(save, "purr2d2.json"), "kittens");
        File.WriteAllText(Path.Combine(save, ".purr2d2-pieces-left.tmp"), "left by a crash"); File.WriteAllText(Path.Combine(library, "note.txt"), "not a piece");
        Directory.CreateDirectory(Path.Combine(saves, "two"));
        var usage = SlicePieceFiles.Measure(saves, library);
        Check(usage is { Saves: 2, LibraryFiles: 2, Bytes: > 0 }, "the window shows what pieces take on disk");
        File.SetAttributes(Path.Combine(save, SlicePieceFiles.FileName), FileAttributes.ReadOnly);
        var (deleted, failed) = SlicePieceFiles.DeleteAll(saves, library);
        Check(deleted == usage && failed == 0 && !SlicePieceFiles.Measure(saves, library).Any, "deletion removes every piece file");
        Check(Directory.GetFiles(save).Select(Path.GetFileName).Order().SequenceEqual(new[] { "purr2d2.json", "universe.xml" })
            && File.Exists(Path.Combine(library, "note.txt")), "deletion touches nothing but pieces");
        Check(SlicePieceFiles.DeleteAll(Path.Combine(saves, "none"), null) is { Deleted.Any: false, Failed: 0 }, "deleting nothing is fine");
    }

    private static void CheckPruning()
    {
        const string gone = "Purr2D2_Fragment_gone", here = "Purr2D2_Fragment_here", debris = "Purr2D2_ForceDebris_gone";
        static PartInstance Part(string id, params PartInstance[] children) => new() { InstanceOf = id, Children = children.ToList() };
        static VehicleData Vehicle(string id, PartInstance? root) => new() { Id = id, RootPartInstance = root };
        var data = new UniverseData(); var system = new CelestialSystemData(); data.CelestialSystems.Add(system);
        system.Vehicles.AddRange([Vehicle("rocket", Part("Tank", Part("Engine"), Part(gone, Part("Fin")), Part("Pod", Part(here)))),
            Vehicle("piece", Part(here)), Vehicle("lost", Part(gone)), Vehicle("debris", Part(debris)), Vehicle("other mod", Part("Unknown_Part")), Vehicle("empty", null)]);
        Check(SavedPieceData.Referenced(data).Order().SequenceEqual(new[] { debris, gone, here }.Order()), "every generated piece of a save is found, at any depth");
        Check(SavedPieceData.Prune(data, id => id == here) == (2, 1), "only unavailable generated pieces are taken out");
        Check(system.Vehicles.Select(v => v.Id).SequenceEqual(["rocket", "piece", "other mod", "empty"])
            && system.Vehicles[0].RootPartInstance!.Children!.Select(p => p.InstanceOf).SequenceEqual(["Engine", "Pod"]), "every other vessel and part stays");
        Check(SavedPieceData.Prune(data, id => id == here) == (0, 0) && SavedPieceData.Prune(null, _ => false) == (0, 0)
            && SavedPieceData.Referenced(new UniverseData()).Length == 0, "nothing to take out is fine");
    }

    private static void Fails(Action action, string what)
    {
        try { action(); }
        catch (Exception error) when (error is not (NullReferenceException or AccessViolationException or OutOfMemoryException)) { return; }
        throw new Exception("A saved piece with " + what + " must be refused.");
    }

    private static void CheckRuntimeRegistration()
    {
        ModLibrary.TagTable.ClearCollections();
        var mod = new KSA.Mod { Id = "FixtureRuntime" };
        var current = SliceSample.Fragment();
        var bundle = FragmentTemplateLoader.Read(FragmentTemplateLoader.CreateSerializer(), current.Xml, current.Id, current.Uploads.Length);
        foreach (string mesh in current.MeshNames) Register(new MeshReference { Id = mesh });
        foreach (string material in SliceSample.Materials.Values.Select(m => m.Id).Append(FragmentAssetWriter.CapMaterial).Distinct())
            Register(new PbrMaterialReference { Id = material });
        var registration = new FragmentAssetRegistration(bundle, mod);
        var root = bundle.Assets.OfType<PartTemplate>().Single(p => p.Id == current.Id);
        var mass = (CustomMassTemplate)root.InertMasses.Single();
        // All identities publish first, the complete reference pass follows, then
        // native initialization. No OnDataLoad is allowed to observe empty Values.
        for (int i = 0; i < bundle.Assets.Count; i++)
        {
            registration.AdvanceOne();
            Check(double.IsNaN(mass.Mass) && root.Mod == null
                && !FragmentAssetRegistration.TryGetAsset<PartTemplate>(root.Id, out _),
                "registration must not initialize native template fields or expose incomplete templates for reuse");
        }
        registration.AdvanceOne();
        Check(double.IsNaN(mass.Mass) && root.SubPartInstances[0].Value != null,
            "all placement references resolve before any native template initialization");
        var visual = root.SubPartInstances[0].Value!;
        Check(visual.Components.OfType<MeshViewModule.Template>().Single().MeshView.Value != null
            && visual.Components.OfType<PartModelModule.Template>().All(m => m.Mesh?.Value != null && m.Material?.Value != null),
            "render/picking references resolve before OnDataLoad");
        while (!registration.Done) registration.AdvanceOne();
        Check(FragmentAssetRegistration.TryGetAsset<SubPartTemplate>(visual.Id.ToLowerInvariant(), out var foundVisual)
            && ReferenceEquals(foundVisual, visual)
            && !FragmentAssetRegistration.TryGetAsset<MeshReference>(visual.Id, out _)
            && !FragmentAssetRegistration.TryGetAsset<PartTemplate>("missing", out _),
            "bound-collection lookup preserves case-insensitive ID semantics and rejects missing/wrong-type assets");
        typeof(SerializedId).GetProperty(nameof(SerializedId.LoadFailed))!.SetValue(visual, true);
        Check(!FragmentAssetRegistration.TryGetAsset<PartTemplate>(visual.Id, out _), "failed native templates are never reused");
        typeof(SerializedId).GetProperty(nameof(SerializedId.LoadFailed))!.SetValue(visual, false);
        Check(!double.IsNaN(mass.Mass) && root.Mod == mod && root.IsHidden && visual.IsHidden,
            "bounded native initialization completes only after reference resolution");
        ModLibrary.TagTable.ClearCollections();
        var unresolved = FragmentTemplateLoader.Read(FragmentTemplateLoader.CreateSerializer(), current.Xml, current.Id, current.Uploads.Length);
        var failure = new FragmentAssetRegistration(unresolved, mod);
        Invalid(() => { while (!failure.Done) failure.AdvanceOne(); }, "unavailable render meshes must prevent initialization");
        Check(unresolved.Assets.OfType<PartTemplate>().All(p => p.Mod == null)
            && !FragmentAssetRegistration.TryGetAsset<PartTemplate>(current.Id, out _),
            "unresolved bundle never calls OnDataLoad and failed published identities cannot be reused");
        var unknown = XDocument.Parse(Encoding.UTF8.GetString(current.Xml));
        unknown.Root!.Element("Part")!.Add(new XElement("UnexpectedGeneratedComponent"));
        Invalid(() => FragmentTemplateLoader.Read(FragmentTemplateLoader.CreateSerializer(), Encoding.UTF8.GetBytes(unknown.ToString()), current.Id, current.Uploads.Length),
            "unknown generated data must never be silently lost");
        Console.WriteLine("PASS: production runtime registration publishes identities, resolves all references before OnDataLoad, initializes incrementally, and rejects missing dependencies/unknown XML");

        void Register(SerializedId asset) { asset.OnDataLoad(mod); FragmentAssetRegistration.Register(asset); }
    }


    private static bool SkipNativeShaderInitialization() => false;

    private static void CheckLifecycleHooks()
    {
        ModLibrary.TagTable.ClearCollections();
        var harmony = new Harmony("purr2d2.tests.content-lifecycle");
        int initialized = 0, completed = 0;
        string directory = Path.GetFullPath(Path.Combine("artifacts/checks", "fragment-lifecycle-" + Guid.NewGuid().ToString("N")));
        Directory.CreateDirectory(Path.Combine(directory, "purr2d2"));
        var bootSource = typeof(ModLibrary).GetField("_bootSource", BindingFlags.NonPublic | BindingFlags.Static)!;
        var read = typeof(ContentLoader).GetMethod(nameof(ContentLoader.ReadSource),
            [typeof(string), typeof(string), typeof(ModManifest), typeof(ContentErrors), typeof(IContentLoadProgress)])!;
        var load = typeof(ModLibrary).GetMethod(nameof(ModLibrary.LoadAll), [typeof(IContentLoadProgress)])!;
        try
        {
            string modDirectory = Path.Combine(directory, "purr2d2");
            File.WriteAllText(Path.Combine(modDirectory, "mod.toml"), "name = \"Fixture\"\nassets = [\"core.xml\"]\n");
            File.WriteAllText(Path.Combine(modDirectory, "core.xml"), """
                <Assets><EditorTagDef Id="Hidden"/><PbrMaterial Id="FixtureMetal"/><Mesh Id="FixtureAuthoredMesh"/></Assets>
                """);
            string slices = Path.Combine(modDirectory, "Generated", "Slices");
            Directory.CreateDirectory(slices);
            var (goodId, goodXml) = AuthoredDebrisAssets.Build(new(
                [new("FixtureAuthoredMesh", "FixtureMetal", false)], default, new(1, 2, 3), 1, 12));
            File.WriteAllBytes(Path.Combine(slices, goodId + ".xml"), goodXml);
            File.WriteAllText(Path.Combine(slices, "bad.xml"), "<Assets>");
            FragmentContentSource.InstallSourceHook(harmony, _ => initialized++, () => completed++);
            FragmentContentSource.InstallSourceHook(harmony, _ => initialized += 100, () => completed += 100);
            Check(Harmony.GetPatchInfo(read)!.Postfixes.Count(p => p.owner == harmony.Id) == 1
                && Harmony.GetPatchInfo(load)!.Postfixes.Count(p => p.owner == harmony.Id) == 1,
                "duplicate startup installation must keep one source and one load-completion patch");
            var manifest = new ModManifest(); manifest.Mods.Add(new ModEntry { Id = "purr2d2" });
            var errors = new ContentErrors();
            var source = ContentLoader.ReadSource(directory, directory, manifest, errors, null);
            Check(errors.Count == 0 && source.Mods.Count == 1 && initialized == 1 && completed == 0,
                "real native ReadSource invokes startup initialization exactly once before loading");
            // A second source read is explicitly refused instead of reserving again.
            InvalidOperation(() => ContentLoader.ReadSource(directory, directory, manifest, new ContentErrors(), null),
                "re-reading content must fail rather than reserve a second arena");
            Check(initialized == 1, "repeated ReadSource cannot repeat startup initialization");
            bootSource.SetValue(null, source);
            harmony.Patch(load, prefix: new HarmonyMethod(typeof(FragmentContentHostChecks), nameof(SkipNativeLoad)));
            ModLibrary.LoadAll(null);
            Check(completed == 0 && ReferenceEquals(bootSource.GetValue(null), source),
                "a skipped LoadAll must not initialize runtime or consume native content");
            harmony.Unpatch(load, HarmonyPatchType.Prefix, harmony.Id);
            // The snapshot omits the game's .NET 11 logging dependencies. Isolate
            // its console sink while retaining real error collection and propagation.
            harmony.Patch(AccessTools.Method(typeof(ModLibrary), nameof(ModLibrary.PrintContentErrors)),
                prefix: new HarmonyMethod(typeof(FragmentContentHostChecks), nameof(SkipNativeErrorLogging)));
            ModLibrary.LoadAll(null); ModLibrary.LoadAll(null);
            Check(completed == 1 && bootSource.GetValue(null) == null, "the runtime starts once, after the game's content");
            Check(FragmentAssetRegistration.TryGetAsset<PbrMaterialReference>("FixtureMetal", out _)
                && !FragmentAssetRegistration.TryGetAsset<PartTemplate>(goodId, out _) && File.Exists(Path.Combine(slices, goodId + ".xml")),
                "pieces an older version left behind are neither loaded at a game start nor deleted");
            Console.WriteLine("PASS: real startup hooks initialize once, load no pieces, reject duplicate source reads and ignore skipped loads");
        }
        finally
        {
            bootSource.SetValue(null, null);
            harmony.UnpatchAll(harmony.Id);
            FragmentContentSource.RemoveSourceHook();
            Directory.Delete(directory, recursive: true);
        }
        InvalidOperation(() => FragmentContentSource.InstallSourceHook(harmony, _ => initialized++, () => completed++),
            "startup hooks installed after the source was consumed must fail explicitly");
    }

    private static bool SkipNativeLoad() => false;
    private static bool SkipNativeErrorLogging() => false;

    private static void InvalidOperation(Action action, string message)
    {
        try { action(); }
        catch (InvalidOperationException) { return; }
        throw new Exception(message);
    }

    private static ContentSource Source(KSA.Mod mod)
    {
        var source = new ContentSource(); source.Mods.Add(mod); return source;
    }

    private static void Add(ContentSource source, KSA.Mod mod, string path, string xml)
    {
        int fileIndex = source.Rows.Count, rowIndex = 0;
        foreach (var row in XDocument.Parse(xml).Root!.Elements())
        {
            ContentStamps.Stamp(row, mod.Id, 0, path, fileIndex, rowIndex++);
            source.Rows.Add(row);
        }
    }

    private static void Load(ContentSource source)
    {
        var errors = new ContentErrors();
        ContentLoader.Load(source, ModLibrary.TagTable,
            new ContentLoadOptions { Serial = true, ReadPayloads = false, AtlasNamesOnly = true }, null, errors);
        if (errors.Count > 0)
            throw new Exception("Actual native content loading failed:\n" + string.Join("\n", Enumerable.Range(0, errors.Count).Select(i => ContentErrorFormatter.Format(errors[i]))));
    }

    private static void Invalid(Action action, string message)
    {
        try { action(); }
        catch (InvalidDataException) { return; }
        throw new Exception(message);
    }

    private static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception("Fragment content host: " + message);
    }
}
