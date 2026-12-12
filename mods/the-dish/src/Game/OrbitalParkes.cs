using System;
using System.IO;
using Brutal.Numerics;
using KSA;

namespace MeowSci.TheDish.Game;

/// <summary>
/// The Parkes that flies to orbit (docs/part.md, "The tank, and flying on it") as a craft file in the mod's folder, and
/// the game's own steps to open it in the vehicle editor. Nothing is written to the player's saved vehicles.
/// Game thread only.
/// </summary>
internal static class OrbitalParkes
{
    internal const string Name = "Orbital Parkes";

    /// <summary>The craft's path in the mod's folder (TheDish.csproj ships the one the game tests fly).</summary>
    private const string File = "Vehicles/OrbitalParkes.xml";

    /// <summary>False in the frame the editor closes in, and before there is a universe.</summary>
    public static bool CanOpen => Universe.CurrentSystem != null && Program.EditorFlag == (Program.Editor != null);

    /// <summary>
    /// Opens the editor on the craft, as the launch menu's "Open in editor" does (VehicleLaunchMenu.OpenInEditor). In an
    /// editor that is open already it becomes the craft, or a loose group beside the one there: nothing is replaced.
    /// The craft is read first, so a failure leaves the player where they were.
    /// </summary>
    public static bool OpenInEditor()
    {
        if (!CanOpen) return false;
        PartTree tree;
        try { tree = Load(); }
        catch (Exception ex)
        {
            Console.WriteLine($"the-dish: {Name}: {ex}");
            TimedAlert.Create($"{Name} could not be loaded", Color.Red);
            return false;
        }

        if (Program.Editor == null)
        {
            Program.LaunchMenuFlag = false;
            Program.Editor = new VehicleEditor(Program.ControlledVehicle, newVehicle: true);
            Program.ControlledVehicle = null;
            Program.EditorFlag = true;
        }
        VehicleEditor editor = Program.Editor;
        if (editor.ExistingVehicle == null && editor.EditingSpace.Parts == null) editor.EditingSpace.Id = Name;
        editor.LoadVehicle(tree);
        return true;
    }

    /// <summary>What UncompressedVehicleSave.Load does, for a file outside the saved vehicles' folder.</summary>
    private static PartTree Load()
    {
        string path = Path.Combine(Path.GetDirectoryName(typeof(OrbitalParkes).Assembly.Location) ?? AppContext.BaseDirectory, File);
        using var reader = new StreamReader(path);
        var data = (VehicleSaveData)VehicleSaves.VehicleSerializer.Deserialize(reader)!;
        data.OnDataLoad(KSA.Mod.Empty);
        PartInstance root = data.RootPartInstance ?? throw new InvalidDataException("the craft file has no parts");
        if (root.FindMissingParts() is { } missing) throw new InvalidDataException($"missing parts: {missing}");
        root.DropStaleConnectors();
        PartTree tree = PartTree.Deserialize(new PartTreeData
        {
            Root = root,
            SequenceEnvironments = data.SequenceEnvironments,
            FuelLinks = data.FuelLinks,
            VehicleMission = data.VehicleMission,
        });
        tree.ResourceGroupList.RepairCollapsedStages();
        return tree;
    }
}
