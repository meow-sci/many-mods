namespace MeowSci.OutOfOptions.Rovers;

/// <summary>Ready-made designs supplied by explicitly registered mods, indexed once on the main thread.
/// A registration is atomic, and a name always identifies exactly one vehicle directory.</summary>
internal sealed class DesignCatalog
{
    private readonly Dictionary<string, string[]> _roots = new(StringComparer.OrdinalIgnoreCase);
    private readonly SortedDictionary<string, string> _directories = new(StringComparer.Ordinal);

    private readonly Dictionary<string, string> _labels = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _problems = new(StringComparer.Ordinal);
    private readonly HashSet<string> _assetRoots = new(StringComparer.OrdinalIgnoreCase);
    public IReadOnlyList<string> Roots => _roots.Keys.Concat(_assetRoots).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.Ordinal).ToArray();
    public IReadOnlyList<string> Names { get; private set; } = [];
    public int Version { get; private set; }

    /// <summary>The native XML registry has already validated IDs. Index each declared craft without scanning directories.</summary>
    public void RegisterAsset(string id, string label, string? directory, string? problem)
    {
        if (_directories.ContainsKey(id)) return;
        _directories.Add(id, directory ?? "");
        if (!string.IsNullOrWhiteSpace(label)) _labels[id] = label;
        if (problem != null) _problems[id] = problem;
        if (directory != null && Path.GetDirectoryName(directory) is { } parent) _assetRoots.Add(parent);
        Changed();
    }

    public string? Label(string id) => _labels.GetValueOrDefault(id);
    public string? Problem(string id) => _problems.GetValueOrDefault(id);

    public IDisposable Register(string directory)
    {
        if (!Path.IsPathFullyQualified(directory))
            throw new ArgumentException("Design root must be absolute.", nameof(directory));
        string root = Path.TrimEndingDirectorySeparator(Path.GetFullPath(directory));
        if (_roots.ContainsKey(root))
            throw new InvalidOperationException($"Design root already registered: {root}");
        var designs = Directory.EnumerateDirectories(root)
            .Select(path => (Name: Path.GetFileName(path), Path: path))
            .Where(design => File.Exists(Path.Combine(design.Path, "vehicle.xml")))
            .ToArray();
        foreach (var design in designs)
            if (_directories.TryGetValue(design.Name, out string? existing))
                throw new InvalidOperationException($"Design '{design.Name}' is already registered from {existing}");
        foreach (var design in designs)
            _directories.Add(design.Name, design.Path);
        _roots.Add(root, [.. designs.Select(d => d.Name)]);
        Changed();
        return new Registration(this, root);
    }

    public string? Find(string name) => _directories.TryGetValue(name, out var directory) && directory.Length > 0 ? directory : null;

    private void Remove(string root)
    {
        if (!_roots.Remove(root, out string[]? names)) return;
        foreach (string name in names) _directories.Remove(name);
        Changed();
    }

    private void Changed()
    {
        Names = [.. _directories.Keys];
        Version++;
    }

    private sealed class Registration(DesignCatalog catalog, string root) : IDisposable
    {
        private bool _disposed;
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            catalog.Remove(root);
        }
    }
}
