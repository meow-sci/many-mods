namespace MeowSci.Zoomies.Rovers;

/// <summary>Ready-made designs supplied by explicitly registered mods, indexed once on the main thread.
/// A registration is atomic, and a name always identifies exactly one vehicle directory.</summary>
internal sealed class DesignCatalog
{
    private readonly Dictionary<string, string[]> _roots = new(StringComparer.OrdinalIgnoreCase);
    private readonly SortedDictionary<string, string> _directories = new(StringComparer.Ordinal);

    public IReadOnlyList<string> Roots => _roots.Keys.Order(StringComparer.Ordinal).ToArray();
    public IReadOnlyList<string> Names { get; private set; } = [];
    public int Version { get; private set; }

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

    public string? Find(string name) => _directories.GetValueOrDefault(name);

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
