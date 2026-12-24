using System;
using System.IO;
using KSA;

namespace MeowSci.Home2.Game;

/// <summary>Vehicle designs from files and from the game's lists of saved and stock ones.</summary>
internal static class Designs
{
    /// <param name="source">A path under the folder that holds the mods, or the name of a design.</param>
    public static Part Load(string source)
    {
        string file = Path.Combine(Path.GetDirectoryName(Mod.Folder.TrimEnd(Path.DirectorySeparatorChar))!, source);
        if (source.EndsWith(".xml", StringComparison.OrdinalIgnoreCase))
            return File.Exists(file) ? LoadTree(file).Root! : throw new FileNotFoundException($"there is no {file}: is that mod installed?");
        VehicleSave? save = DefaultVehicleSaves.FindSave(source);
        if (save == null)
            foreach (VehicleSave known in VehicleSaves.AsSpan())
                if (known.Id == source) save = known;
        VehicleSaveData data = save?.VehicleSaveData ?? throw new ArgumentException($"there is no design '{source}'");
        return Build(data, source).Root!;
    }

    /// <summary>What <c>UncompressedVehicleSave.Load</c> does, for any file.</summary>
    public static PartTree LoadTree(string file)
    {
        using var reader = new StreamReader(file);
        var data = (VehicleSaveData)VehicleSaves.VehicleSerializer.Deserialize(reader)!;
        data.OnDataLoad(KSA.Mod.Empty);
        return Build(data, Path.GetFileName(file));
    }

    private static PartTree Build(VehicleSaveData data, string name)
    {
        PartInstance root = data.RootPartInstance ?? throw new InvalidDataException($"{name} has no parts");
        if (root.FindMissingParts() is { } missing) throw new InvalidDataException($"{name}: missing parts: {missing}");
        root.DropStaleConnectors();
        PartTree tree = PartTree.Deserialize(new PartTreeData
        {
            Root = root,
            SequenceEnvironments = data.SequenceEnvironments,
            FuelLinks = data.FuelLinks,
            VehicleMission = data.VehicleMission,
        });
        tree.ResourceGroupList.RepairCollapsedStages();
        tree.ApplyTankAssignments();
        return tree;
    }
}
