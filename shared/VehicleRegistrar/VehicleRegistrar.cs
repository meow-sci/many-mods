using System.Reflection;
using System.Xml.Linq;
using KSA;
using StarMap.API;

namespace MeowSci.Vehicles;

/// <summary>Synchronizes native KSA templates before the game's first VehicleSaves scan.</summary>
public abstract class VehicleRegistrar(params string[] folders)
{
    // StarMap discovers public inherited methods on the mod's entry class.
    [StarMapBeforeMain]
    public void RegisterVehicles() => Register(GetType().Assembly, folders);

    /// <summary>For mods with their own BeforeMain hook. Pass the entry assembly and folder names under Vehicles.</summary>
    public static void Register(Assembly owner, params string[] vehicleFolders)
    {
        foreach (var folder in vehicleFolders)
        {
            try
            {
                Install(Path.GetDirectoryName(owner.Location)!, folder);
            }
            catch (Exception ex)
            {
                // A broken optional vehicle must not prevent another mod or KSA from starting.
                Console.WriteLine($"[VehicleRegistrar] {owner.GetName().Name}/{folder} failed: {ex.Message}");
            }
        }
    }

    private static void Install(string modRoot, string folder)
    {
        if (string.IsNullOrWhiteSpace(folder) || folder.EndsWith('.') || folder != folder.Trim() ||
            folder.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || folder.Contains('\\'))
            throw new ArgumentException("Expected one vehicle folder name.", nameof(folder));

        // Same path as VehicleSaves.SaveFolderPath, without initializing KSA's XML serializer before Main.
        var instance = Constants.DocumentsFolderPath;
        var vehicles = Path.Combine(instance, "Vehicles");
        var destination = Path.Combine(vehicles, folder);
        var source = Path.Combine(modRoot, "Vehicles", folder);
        var meta = Path.Combine(source, "meta.toml");
        var xml = Path.Combine(source, "vehicle.xml");
        if (!File.Exists(meta) || !File.Exists(xml))
            throw new InvalidDataException($"Expected meta.toml and vehicle.xml in {source}");

        var name = SaveMetaData.FromDirectory(new DirectoryInfo(source))?.Name;
        if (string.IsNullOrWhiteSpace(name) || name == "Unnamed")
            throw new InvalidDataException($"Missing vehicle name in {meta}");

        var root = XDocument.Load(xml).Root;
        if (root?.Name != "VehicleSaveData" || root.Element("RootPartRef") == null)
            throw new InvalidDataException($"Expected VehicleSaveData with a RootPartRef in {xml}");

        // The registered folder belongs to the mod. Never redirect an update by save ID.
        if (Directory.Exists(destination))
        {
            if (File.GetAttributes(destination).HasFlag(FileAttributes.ReparsePoint))
                throw new IOException($"Refusing to update a linked vehicle directory: {destination}");

            var updated = SyncFile(xml, destination);
            updated |= SyncFile(meta, destination);
            Console.WriteLine($"[VehicleRegistrar] {(updated ? "Updated" : "Current")} {name} in {destination}");
            return;
        }

        // KSA indexes saves by metadata name, even if the containing folder has another name.
        Directory.CreateDirectory(vehicles);
        foreach (var existing in new DirectoryInfo(vehicles).EnumerateDirectories())
        {
            if (!File.Exists(Path.Combine(existing.FullName, "meta.toml"))) continue;
            string? existingName;
            try
            {
                existingName = SaveMetaData.FromDirectory(existing)?.Name;
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[VehicleRegistrar] Cannot read {existing.FullName}: {ex.Message}");
                continue;
            }

            if (string.Equals(existingName, name, StringComparison.OrdinalIgnoreCase))
            {
                Console.WriteLine($"[VehicleRegistrar] Preserved {name} in {existing.FullName}");
                return;
            }
        }

        // Stage outside Vehicles so a partial copy is never visible to the native directory scan.
        var staging = Path.Combine(instance, $".vehicle-{Guid.NewGuid():N}");
        Directory.CreateDirectory(staging);
        try
        {
            File.Copy(meta, Path.Combine(staging, "meta.toml"));
            File.Copy(xml, Path.Combine(staging, "vehicle.xml"));
            Directory.Move(staging, destination);
            Console.WriteLine($"[VehicleRegistrar] Installed {name} in {destination}");
        }
        finally
        {
            if (Directory.Exists(staging)) Directory.Delete(staging, recursive: true);
        }
    }

    private static bool SyncFile(string source, string folder)
    {
        var target = Path.Combine(folder, Path.GetFileName(source));
        var bytes = File.ReadAllBytes(source);
        if (File.Exists(target) && bytes.AsSpan().SequenceEqual(File.ReadAllBytes(target)))
            return false;

        // Publish only a completed file, keeping the prior copy intact if writing fails.
        var temp = Path.Combine(folder, $".{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllBytes(temp, bytes);
            File.Move(temp, target, overwrite: true);
            return true;
        }
        finally
        {
            File.Delete(temp);
        }
    }
}
