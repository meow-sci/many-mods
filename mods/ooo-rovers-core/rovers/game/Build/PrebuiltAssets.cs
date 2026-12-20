using System.Xml.Serialization;
using HarmonyLib;
using KSA;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>A ready-made craft from any enabled mod's ordinary KSA asset XML.</summary>
public sealed class OutOfOptionsPrebuilt : SerializedId
{
    [XmlAttribute] public string Name { get; set; } = "";
    [XmlAttribute] public string Path { get; set; } = "";
}

public static class PrebuiltAssets
{
    private static readonly SerializedCollection<OutOfOptionsPrebuilt> Designs = new("Out of Options rover designs");

    public static void Apply(Harmony harmony)
    {
        var tags = AccessTools.TypeByName("KSA.GameContentTags") ?? throw new TypeLoadException("KSA.GameContentTags");
        harmony.Patch(AccessTools.Method(tags, "Build") ?? throw new MissingMethodException("GameContentTags.Build"),
            postfix: new HarmonyMethod(typeof(PrebuiltAssets), nameof(Bind)));
    }

    private static void Bind(ContentTagTable __result) =>
        __result.Bind(nameof(OutOfOptionsPrebuilt), typeof(OutOfOptionsPrebuilt), Designs);

    internal static void Populate(DesignCatalog catalogue)
    {
        foreach (var design in Designs.GetList())
        {
            string? folder = null;
            string? problem = null;
            try
            {
                if (design.LoadFailed || design.Mod is null || string.IsNullOrWhiteSpace(design.Path) || System.IO.Path.IsPathRooted(design.Path))
                    problem = "The design must specify a folder relative to its mod.";
                else
                {
                    string owner = System.IO.Path.GetFullPath(design.Mod.DirectoryPath);
                    folder = System.IO.Path.GetFullPath(design.Mod.GetPath(design.Path));
                    string relative = System.IO.Path.GetRelativePath(owner, folder);
                    if (relative == ".." || relative.StartsWith(".." + System.IO.Path.DirectorySeparatorChar) || System.IO.Path.IsPathRooted(relative))
                    {
                        folder = null;
                        problem = "The design folder must be inside its mod.";
                    }
                    else if (!File.Exists(System.IO.Path.Combine(folder, "vehicle.xml")) || !File.Exists(System.IO.Path.Combine(folder, "meta.toml")))
                        problem = "The design is missing vehicle.xml or meta.toml.";
                }
            }
            catch (Exception ex) { problem = ex.Message; }
            catalogue.RegisterAsset(design.Id, design.Name, folder, problem);
        }
    }
}
