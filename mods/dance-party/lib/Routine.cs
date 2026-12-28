using KSA;

namespace MeowSci.DancePartyLib;

public sealed record Routine(string Name, bool HidePack, Func<Stream> Open)
{
    public static List<Routine> Catalog()
    {
        var routines = new List<Routine>();
        var assembly = typeof(Routine).Assembly;
        foreach (string name in assembly.GetManifestResourceNames().Order(StringComparer.Ordinal))
            if (name.EndsWith(".eva", StringComparison.OrdinalIgnoreCase))
                routines.Add(new(Path.GetFileNameWithoutExtension(name), name == "Windmill Floss.eva",
                    () => assembly.GetManifestResourceStream(name) ?? throw new FileNotFoundException(name)));

        string folder = Path.Combine(Constants.DocumentsFolderPath, "dance-party", "animations");
        try
        {
            if (Directory.Exists(folder))
                foreach (string file in Directory.GetFiles(folder, "*.eva").Order(StringComparer.Ordinal))
                    routines.Add(new(Path.GetFileNameWithoutExtension(file), false, () => File.OpenRead(file)));
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            Console.WriteLine($"dance-party: cannot read {folder}: {ex.Message}");
        }
        return routines;
    }
}
