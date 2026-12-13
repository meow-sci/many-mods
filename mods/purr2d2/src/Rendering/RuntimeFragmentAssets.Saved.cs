using System.Diagnostics;
using KSA;
using Purr2D2.Persistence;
using Purr2D2.Slicing;

namespace Purr2D2.Rendering;

internal static partial class RuntimeFragmentAssets
{
    private const int SavedBatch = 32; // Bounds the memory one save or load needs for files on their way.
    private static readonly TimeSpan RestoreLimit = TimeSpan.FromSeconds(60);

    /// <summary>Where earlier versions kept every piece ever cut. Only ever deleted.</summary>
    internal static string? PieceLibrary => _mod == null ? null : Path.Combine(_mod.DirectoryPath, "Generated", "Slices");

    internal static bool IsAvailable(string id) =>
        FragmentAssetRegistration.TryGetAsset<PartTemplate>(id, out var part) && part is { LoadFailed: false };

    /// <summary>Main thread. Writes the pieces this save contains beside it, from the meshes the game holds.</summary>
    internal static (int Saved, int Skipped) SavePieces(UniverseData data, string directory)
    {
        int skipped = 0;
        using var writer = new SlicePieceFiles.Writer(directory);
        foreach (var batch in SavedPieceData.Referenced(data).Order(StringComparer.Ordinal).Chunk(SavedBatch))
        {
            var sources = new List<(string Id, byte[] Xml, MeshReference[] Meshes)>();
            foreach (string id in batch)
            {
                if (!Descriptions.TryGetValue(id, out var xml) || !IsAvailable(id)) { skipped++; continue; }
                MeshReference?[] meshes = FragmentLoader.ExportedMeshes(xml)
                    .Select(name => FragmentAssetRegistration.TryGetAsset<MeshReference>(name, out var mesh) ? mesh : null).ToArray();
                if (meshes.Contains(null)) { skipped++; continue; }
                sources.Add((id, xml, meshes.OfType<MeshReference>().ToArray()));
            }
            var packed = new (byte[] Xml, byte[]? Glb)[sources.Count];
            Parallel.For(0, sources.Count, i => packed[i] = (SlicePieceFiles.Writer.Pack(sources[i].Xml),
                sources[i].Meshes.Length == 0 ? null : SlicePieceFiles.Writer.Pack(FragmentLoader.Export(sources[i].Meshes))));
            for (int i = 0; i < packed.Length; i++) writer.Add(sources[i].Id, packed[i].Xml, packed[i].Glb);
        }
        writer.Commit();
        return (writer.Count, skipped);
    }

    /// <summary>
    /// Main thread, with the game's workers joined and before it builds a save's vehicles. Registers the pieces the
    /// save refers to that this session does not have yet. A piece that cannot be loaded is left out; nothing here
    /// keeps the save from loading.
    /// </summary>
    internal static (int Restored, List<string> Problems) RestorePieces(IReadOnlyList<string> ids, string? directory)
    {
        var problems = new List<string>(); int restored = 0;
        if (!_initialized || _mod == null || !DeviceMeshInterleaved.Shared.IsBuilt) return (0, ["The game's meshes are not ready."]);
        using var reader = new SlicePieceFiles.Reader(directory);
        if (reader.Problem != null) problems.Add(reader.Problem);
        long started = Stopwatch.GetTimestamp();
        foreach (var batch in ids.Where(id => !IsAvailable(id)).Chunk(SavedBatch))
        {
            if (Stopwatch.GetElapsedTime(started) > RestoreLimit) { problems.Add("Loading took too long; the remaining pieces were left out."); break; }
            var files = new List<SlicePieceFiles.Piece>();
            foreach (string id in batch)
                Try(id, () => { if (reader.Read(id) is { } piece) files.Add(piece); });
            var fragments = new FragmentLoader.SavedFragment?[files.Count]; var errors = new string?[files.Count];
            Parallel.For(0, files.Count, i =>
            {
                if (files[i].Glb is not { } glb) return;
                try { fragments[i] = FragmentLoader.LoadSaved(files[i].Id, files[i].Xml, glb, _mod); }
                catch (Exception error) when (error is not OutOfMemoryException) { errors[i] = error.GetBaseException().Message; }
            });
            var jobs = new List<(string Id, UploadJob Job)>();
            for (int i = 0; i < files.Count; i++)
            {
                var (file, fragment) = (files[i], fragments[i]);
                Try(file.Id, () =>
                {
                    if (errors[i] != null) throw new InvalidDataException(errors[i]);
                    if (fragment == null && !file.Id.StartsWith(AuthoredDebrisAssets.Prefix, StringComparison.Ordinal))
                        throw new InvalidDataException("Its mesh file is missing.");
                    var bundle = fragment?.Bundle ?? FragmentLoader.LoadSavedDebris(file.Id, file.Xml);
                    // Checked before anything is registered, so a piece that cannot work leaves no trace.
                    if (FragmentLoader.MissingReference(bundle, fragment?.Meshes.Select(m => m.Id).ToArray() ?? []) is { } missing)
                        throw new InvalidDataException($"The game has no '{missing}'.");
                    Descriptions[file.Id] = file.Xml;
                    if (fragment == null)
                    {
                        var registration = new AuthoredDebrisRegistration(new(file.Id, bundle), _mod);
                        while (!registration.Done) registration.AdvanceOne();
                        return;
                    }
                    var data = new CpuFragmentAsset(file.Id, GlbParts.Empty, [], fragment.Uploads, fragment.Meshes.Select(m => m.Id).ToArray(),
                        default, default, 0, false, []);
                    jobs.Add((file.Id, new(new(new CpuSlice(default!, [data]), [new(data, fragment.Meshes, bundle, fragment.Colliders)]), assetsOnly: true)));
                });
            }
            try
            {
                while (jobs.Exists(entry => !entry.Job.Done))
                {
                    foreach (var (_, job) in jobs) job.Advance();
                    // The buffers are not in use: the game joined its workers, and no frame is being recorded during a load.
                    PumpGrowthAtFrameBoundary();
                    if (Stopwatch.GetElapsedTime(started) > RestoreLimit * 2) break; // A job left unfinished is released below.
                    Thread.Yield();
                }
            }
            finally
            {
                foreach (var (id, job) in jobs)
                {
                    if (job.Error != null) problems.Add($"{id}: {job.Error}");
                    Try(id, job.Dispose);
                }
            }
            restored += files.Count(file => IsAvailable(file.Id));
        }
        return (restored, problems);

        void Try(string id, Action action)
        {
            try { action(); }
            catch (Exception error) when (error is not OutOfMemoryException) { problems.Add($"{id}: {error.GetBaseException().Message}"); }
        }
    }
}
