using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using MeowSci.KsaAbstractions;

namespace MeowSci.Influenced.Core;

/// <summary>One logo image of a brand.</summary>
public sealed class BrandLogo
{
    public BrandLogo(string brand, string fileName, string path, int width, int height, LogoOrientation chosen)
    {
        Brand = brand;
        FileName = fileName;
        Path = path;
        Width = width;
        Height = height;
        Chosen = chosen;
    }

    public string Brand { get; }
    public string FileName { get; }

    /// <summary>Absolute path of the PNG (the decal and thumbnail caches key on it).</summary>
    public string Path { get; }

    public int Width { get; }
    public int Height { get; }

    /// <summary>The orientation the player chose (<see cref="LogoOrientation.Auto"/> = by aspect ratio).</summary>
    public LogoOrientation Chosen { get; internal set; }

    /// <summary>The orientation used for layout.</summary>
    public LogoOrientation Orientation => LogoShape.Resolve(Chosen, Width, Height);

    /// <summary>Width / height of the image (1 when unreadable).</summary>
    public double Aspect => Width > 0 && Height > 0 ? (double)Width / Height : 1.0;
}

/// <summary>A brand: a name and the logos imported for it.</summary>
public sealed class Brand
{
    public Brand(string name, string directory, IReadOnlyList<BrandLogo> logos)
    {
        Name = name;
        Directory = directory;
        Logos = logos;
    }

    public string Name { get; }
    public string Directory { get; }
    public IReadOnlyList<BrandLogo> Logos { get; }
}

/// <summary>
/// The brands on disk: <c>&lt;root&gt;/&lt;brand name&gt;/*.png</c>, with each brand's per-logo orientation
/// choices in <c>brand.json</c> beside its images. A brand's name is its folder name. Game-free.
/// </summary>
public sealed class BrandStore
{
    private const string MetadataFile = "brand.json";
    private const string TrashFolder = ".trash";
    private static readonly char[] Forbidden = System.IO.Path.GetInvalidFileNameChars()
        .Concat(new[] { '/', '\\', ':', '*', '?', '"', '<', '>', '|' }).Distinct().ToArray();

    private static readonly JsonSerializerOptions Options = new()
    {
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter<LogoOrientation>() },
    };

    private sealed class Metadata
    {
        public Dictionary<string, LogoOrientation> Orientations { get; set; } = new(StringComparer.OrdinalIgnoreCase);
    }

    private List<Brand> _brands = new();

    public BrandStore(string root) => Root = root;

    /// <summary>The folder holding one sub-folder per brand.</summary>
    public string Root { get; }

    public IReadOnlyList<Brand> Brands => _brands;

    /// <remarks>A plain loop: the window looks the brand up every frame and must not allocate.</remarks>
    public Brand? Find(string? name)
    {
        if (string.IsNullOrEmpty(name))
            return null;
        for (var i = 0; i < _brands.Count; i++)
            if (string.Equals(_brands[i].Name, name, StringComparison.OrdinalIgnoreCase))
                return _brands[i];
        return null;
    }

    /// <summary>The library a brand's logos are imported into (a copy, never overwriting).</summary>
    public SharedFileLibrary Library(Brand brand)
        => new(brand.Name, brand.Name, LogoShape.Extensions, Root, maxFileBytes: 32L * 1024 * 1024);

    /// <summary>Re-reads every brand from disk.</summary>
    public void Refresh()
    {
        var brands = new List<Brand>();
        try
        {
            Directory.CreateDirectory(Root);
            foreach (var dir in Directory.EnumerateDirectories(Root).OrderBy(d => d, StringComparer.OrdinalIgnoreCase))
            {
                var name = System.IO.Path.GetFileName(dir);
                if (string.IsNullOrEmpty(name) || name.StartsWith('.'))
                    continue;
                brands.Add(ReadBrand(name, dir));
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"influenced: reading brands failed: {ex.Message}");
        }
        _brands = brands;
    }

    private static Brand ReadBrand(string name, string dir)
    {
        var metadata = ReadMetadata(dir);
        var logos = new List<BrandLogo>();
        foreach (var file in Directory.EnumerateFiles(dir).OrderBy(f => f, StringComparer.OrdinalIgnoreCase))
        {
            var fileName = System.IO.Path.GetFileName(file);
            if (fileName.StartsWith('.') || !LogoShape.IsImageFile(fileName))
                continue;
            LogoShape.TryReadImageSize(file, out var width, out var height);
            metadata.Orientations.TryGetValue(fileName, out var chosen);
            logos.Add(new BrandLogo(name, fileName, System.IO.Path.GetFullPath(file), width, height,
                Enum.IsDefined(chosen) ? chosen : LogoOrientation.Auto));
        }
        return new Brand(name, dir, logos);
    }

    private static Metadata ReadMetadata(string dir)
    {
        var path = System.IO.Path.Combine(dir, MetadataFile);
        try
        {
            if (File.Exists(path))
            {
                var metadata = JsonSerializer.Deserialize<Metadata>(File.ReadAllText(path), Options);
                if (metadata?.Orientations != null)
                    return new Metadata
                    {
                        Orientations = new Dictionary<string, LogoOrientation>(metadata.Orientations,
                            StringComparer.OrdinalIgnoreCase),
                    };
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Console.WriteLine($"influenced: {path} unreadable: {ex.Message}");
        }
        return new Metadata();
    }

    /// <summary>A brand name usable as a folder name, or an error.</summary>
    public static string? ValidateName(string? name, out string? error)
    {
        error = null;
        var trimmed = (name ?? "").Trim();
        if (trimmed.Length == 0) { error = "Give the brand a name."; return null; }
        if (trimmed.Length > 64) { error = "Brand names are at most 64 characters."; return null; }
        if (trimmed.StartsWith('.') || trimmed.IndexOfAny(Forbidden) >= 0)
        { error = "Brand names cannot start with '.' or contain / \\ : * ? \" < > |"; return null; }
        return trimmed;
    }

    /// <summary>Creates an empty brand; returns its name, or null with an error.</summary>
    public string? Create(string? name, out string? error)
    {
        var valid = ValidateName(name, out error);
        if (valid == null)
            return null;
        if (Find(valid) != null) { error = $"A brand called '{valid}' already exists."; return null; }
        try
        {
            Directory.CreateDirectory(System.IO.Path.Combine(Root, valid));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = $"Could not create the brand: {ex.Message}";
            return null;
        }
        Refresh();
        return valid;
    }

    /// <summary>Renames a brand's folder; returns the new name, or null with an error.</summary>
    public string? Rename(Brand brand, string? newName, out string? error)
    {
        var valid = ValidateName(newName, out error);
        if (valid == null)
            return null;
        if (string.Equals(valid, brand.Name, StringComparison.Ordinal))
            return valid;
        if (Find(valid) is { } other && !ReferenceEquals(other, brand))
        { error = $"A brand called '{valid}' already exists."; return null; }
        try
        {
            var target = System.IO.Path.Combine(Root, valid);
            if (string.Equals(valid, brand.Name, StringComparison.OrdinalIgnoreCase))
            {
                // A case-only rename on a case-insensitive file system goes through a temporary name.
                var temp = target + ".renaming";
                Directory.Move(brand.Directory, temp);
                Directory.Move(temp, target);
            }
            else
                Directory.Move(brand.Directory, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = $"Could not rename the brand: {ex.Message}";
            return null;
        }
        Refresh();
        return valid;
    }

    /// <summary>
    /// Moves a brand's folder into <c>&lt;root&gt;/.trash</c> (recoverable by hand), so a mis-click never
    /// destroys the player's only copy of a logo.
    /// </summary>
    public bool Delete(Brand brand, out string? error)
    {
        error = null;
        try
        {
            var trash = System.IO.Path.Combine(Root, TrashFolder);
            Directory.CreateDirectory(trash);
            var target = System.IO.Path.Combine(trash, $"{brand.Name} {DateTime.Now:yyyy-MM-dd HH-mm-ss}");
            Directory.Move(brand.Directory, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = $"Could not remove the brand: {ex.Message}";
            return false;
        }
        Refresh();
        return true;
    }

    /// <summary>Moves one logo into the trash folder.</summary>
    public bool DeleteLogo(BrandLogo logo, out string? error)
    {
        error = null;
        try
        {
            var trash = System.IO.Path.Combine(Root, TrashFolder, logo.Brand);
            Directory.CreateDirectory(trash);
            var target = System.IO.Path.Combine(trash,
                $"{System.IO.Path.GetFileNameWithoutExtension(logo.FileName)} {DateTime.Now:yyyy-MM-dd HH-mm-ss}{System.IO.Path.GetExtension(logo.FileName)}");
            File.Move(logo.Path, target);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            error = $"Could not remove the logo: {ex.Message}";
            return false;
        }
        Refresh();
        return true;
    }

    /// <summary>Records the orientation the player chose for one logo.</summary>
    public void SetOrientation(BrandLogo logo, LogoOrientation orientation)
    {
        if (Find(logo.Brand) is not { } brand)
            return;
        var metadata = ReadMetadata(brand.Directory);
        if (orientation == LogoOrientation.Auto)
            metadata.Orientations.Remove(logo.FileName);
        else
            metadata.Orientations[logo.FileName] = orientation;
        try
        {
            File.WriteAllText(System.IO.Path.Combine(brand.Directory, MetadataFile),
                JsonSerializer.Serialize(metadata, Options));
            logo.Chosen = orientation;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.WriteLine($"influenced: saving {brand.Name}/{MetadataFile} failed: {ex.Message}");
        }
    }
}
