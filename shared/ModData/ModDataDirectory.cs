using MeowSci.KsaAbstractions;

namespace MeowSci.ModData;

/// <summary>A mod's data under the active KSA instance. Pass Constants.DocumentsFolderPath as the instance.</summary>
public sealed class ModDataDirectory
{
    public string DirectoryPath { get; }

    private ModDataDirectory(string path) => DirectoryPath = path;

    public static string GetPath(string instance, string modId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(instance);
        ValidateName(modId);
        if (modId.StartsWith('.')) throw new ArgumentException("Expected a mod id.", nameof(modId));
        return Path.Combine(Path.GetFullPath(instance), ".mods", modId);
    }

    public static ModDataDirectory Open(string instance, string modId) =>
        new(Directory.CreateDirectory(GetPath(instance, modId)).FullName);

    public string FilePath(string name)
    {
        ValidateName(name);
        return Path.Combine(DirectoryPath, name);
    }

    public ModDataDirectory CreateDirectory(string name) => new(Directory.CreateDirectory(FilePath(name)).FullName);

    /// <summary>Absolute paths of direct files only. Use Library for filtered media catalogs.</summary>
    public string[] ScanFiles() => Directory.GetFiles(DirectoryPath).Order(StringComparer.Ordinal).ToArray();

    /// <summary>Use Scan, Import and FullPath on the returned extension-filtered file library.</summary>
    public SharedFileLibrary Library(string name, string label, string[] extensions, long maxFileBytes = long.MaxValue)
    {
        ValidateName(name);
        return new SharedFileLibrary(name, label, extensions, DirectoryPath, maxFileBytes);
    }

    private static void ValidateName(string name)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(name);
        if (name is "." or ".." || name.EndsWith(' ') || name.EndsWith('.') ||
            name.IndexOfAny(['/', '\\', ':']) >= 0 || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
            throw new ArgumentException("Expected a single directory or file name.", nameof(name));
    }
}
