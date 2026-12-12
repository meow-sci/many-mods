using System.IO.Compression;

namespace Purr2D2.Persistence;

/// <summary>What sliced pieces take on disk.</summary>
internal readonly record struct SlicePieceUsage(int Saves, int LibraryFiles, long Bytes)
{
    internal bool Any => Saves + LibraryFiles > 0;
}

/// <summary>
/// The sliced pieces of one save, in one file beside its universe.xml. The game replaces and deletes a save's whole
/// folder, so pieces never outlive the save they belong to. Versions before this one wrote every piece ever cut into
/// the mod's own folder, the library; it is only read and deleted now.
/// </summary>
internal static class SlicePieceFiles
{
    internal const string FileName = "purr2d2-pieces.zip";
    private const string TemporaryPrefix = ".purr2d2-pieces-";
    /// <summary>Far above any piece the slicer writes; keeps a damaged file from filling the memory.</summary>
    internal const int MaximumPieceBytes = 512 * 1024 * 1024;

    internal sealed record Piece(string Id, byte[] Xml, byte[]? Glb);

    /// <summary>Names come from save files, so only what the slicer itself makes may become a file name.</summary>
    internal static bool IsSafeId(string? id) => id is { Length: > 0 and <= 160 }
        && id.All(c => char.IsAsciiLetterOrDigit(c) || c == '_');

    /// <summary>Publishes the file only once it is complete. Nothing to save leaves no file.</summary>
    internal sealed class Writer(string directory) : IDisposable
    {
        private readonly string _path = Path.Combine(directory, FileName);
        private readonly string _temporary = Path.Combine(directory, TemporaryPrefix + Guid.NewGuid().ToString("N") + ".tmp");
        private ZipArchive? _archive;
        internal int Count { get; private set; }

        internal static byte[] Pack(byte[] bytes)
        {
            using var packed = new MemoryStream();
            using (var gzip = new GZipStream(packed, CompressionLevel.Fastest)) gzip.Write(bytes);
            return packed.ToArray();
        }

        /// <summary>Parts are packed by the caller, so several can be packed at once; gzip also carries their checksum.</summary>
        internal void Add(string id, byte[] packedXml, byte[]? packedGlb)
        {
            if (!IsSafeId(id)) throw new InvalidDataException("Invalid piece name.");
            _archive ??= new(new FileStream(_temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None), ZipArchiveMode.Create);
            Entry(id + ".xml.gz", packedXml);
            if (packedGlb != null) Entry(id + ".glb.gz", packedGlb);
            Count++;
            void Entry(string name, byte[] bytes)
            {
                using var stream = _archive.CreateEntry(name, CompressionLevel.NoCompression).Open();
                stream.Write(bytes);
            }
        }

        internal void Commit()
        {
            if (_archive == null) { File.Delete(_path); return; }
            _archive.Dispose(); _archive = null;
            File.Move(_temporary, _path, overwrite: true);
        }

        public void Dispose()
        {
            try { _archive?.Dispose(); }
            finally { if (File.Exists(_temporary)) File.Delete(_temporary); }
        }
    }

    /// <summary>Finds pieces in the save's own file, then in the library. A missing or unreadable file holds no pieces.</summary>
    internal sealed class Reader : IDisposable
    {
        private readonly ZipArchive? _archive;
        private readonly string? _library;
        internal string? Problem { get; }

        internal Reader(string? directory, string? library)
        {
            _library = library;
            if (directory == null) return;
            string path = Path.Combine(directory, FileName);
            if (!File.Exists(path)) return;
            FileStream? file = null;
            try { file = File.OpenRead(path); _archive = new(file, ZipArchiveMode.Read); }
            catch (Exception error) when (error is not OutOfMemoryException)
            { file?.Dispose(); Problem = $"{path}: {error.Message}"; }
        }

        /// <returns>Null when neither place has the piece. Throws when it is there but damaged.</returns>
        internal Piece? Read(string id)
        {
            if (!IsSafeId(id)) return null;
            if (_archive?.GetEntry(id + ".xml.gz") is { } xml)
                return new(id, Unpack(xml), _archive.GetEntry(id + ".glb.gz") is { } glb ? Unpack(glb) : null);
            if (_library == null) return null;
            string path = Path.Combine(_library, id + ".xml"), mesh = Path.Combine(_library, id + ".glb");
            if (!File.Exists(path)) return null;
            return new(id, Load(path), File.Exists(mesh) ? Load(mesh) : null);
        }

        private static byte[] Load(string path) => new FileInfo(path).Length > MaximumPieceBytes
            ? throw new InvalidDataException("The piece is too large.") : File.ReadAllBytes(path);

        private static byte[] Unpack(ZipArchiveEntry entry)
        {
            using var gzip = new GZipStream(entry.Open(), CompressionMode.Decompress);
            using var bytes = new MemoryStream();
            var buffer = new byte[81920];
            for (int read; (read = gzip.Read(buffer)) > 0;)
            {
                if (bytes.Length + read > MaximumPieceBytes) throw new InvalidDataException("The piece is too large.");
                bytes.Write(buffer, 0, read);
            }
            return bytes.ToArray();
        }

        public void Dispose() => _archive?.Dispose();
    }

    internal static SlicePieceUsage Measure(string? saves, string? library)
    {
        int files = 0, old = 0; long bytes = 0;
        foreach (var file in InSaves(saves)) { bytes += file.Length; files++; }
        foreach (var file in InLibrary(library)) { bytes += file.Length; old++; }
        return new(files, old, bytes);
    }

    /// <summary>Deletes every piece of every save and the whole library. One file that cannot be deleted does not keep the others.</summary>
    internal static (SlicePieceUsage Deleted, int Failed) DeleteAll(string? saves, string? library)
    {
        int files = 0, old = 0, failed = 0; long bytes = 0;
        foreach (var file in InSaves(saves).ToArray()) if (Delete(file)) files++;
        foreach (var file in InLibrary(library).ToArray()) if (Delete(file)) old++;
        return (new(files, old, bytes), failed);

        bool Delete(FileInfo file)
        {
            try
            {
                long length = file.Length;
                if (file.IsReadOnly) file.IsReadOnly = false;
                file.Delete(); bytes += length;
                return true;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { failed++; return false; }
        }
    }

    private static IEnumerable<FileInfo> InSaves(string? saves)
    {
        if (saves == null) yield break;
        DirectoryInfo[] folders = [];
        try { if (Directory.Exists(saves)) folders = new DirectoryInfo(saves).GetDirectories(); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
        foreach (var save in folders)
            foreach (var file in Files(save))
                if (file.Name.Equals(FileName, StringComparison.OrdinalIgnoreCase)
                    || file.Name.StartsWith(TemporaryPrefix, StringComparison.OrdinalIgnoreCase)) yield return file;
    }

    private static IEnumerable<FileInfo> InLibrary(string? library) => library == null ? []
        : Files(new(library)).Where(file => file.Name.StartsWith("Purr2D2_", StringComparison.OrdinalIgnoreCase));

    private static FileInfo[] Files(DirectoryInfo directory)
    {
        try { return directory.Exists ? directory.GetFiles() : []; }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return []; }
    }
}
