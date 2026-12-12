using System.Diagnostics;
using System.Text;
using System.Xml.Linq;
using Brutal;
using Brutal.GltfApi;
using Brutal.VulkanApi;
using Brutal.VulkanApi.Abstractions;
using KSA;
using Purr2D2.Core;
using Purr2D2.Slicing;

namespace Purr2D2.Rendering;

internal sealed record LoadedFragment(CpuFragmentAsset Data, MeshReference[] Meshes, AssetBundle Bundle,
    (int Mesh, CpuMeshUpload Upload)[] ColliderUploads);
internal sealed record LoadedSlice(CpuSlice Data, LoadedFragment[] Fragments);

internal static partial class RuntimeFragmentAssets
{
    internal static (string Directory, KSA.Mod Mod) CaptureWorkerContext()
    {
        if (!_initialized || _mod == null) throw new InvalidOperationException("Runtime slice assets are unavailable.");
        return (Path.Combine(_mod.DirectoryPath, "Generated", "Slices"), _mod);
    }

    /// <summary>Worker-only CPU loading. The native loader reads private GLB buffers and
    /// creates detached meshes, exactly as MeshAtlasFileReference.Load does at startup.
    /// OnDataLoad on MeshReference only sets its own identity/mod pointer; no registry,
    /// renderer, shared mesh allocator, world, or global shape pool is accessed here, so several cuts may load at once:
    /// files are written under StorageGate, and the serializer and the topology cache may be used by any thread.</summary>
    internal static LoadedSlice LoadDetached(CpuSlice data, string directory, KSA.Mod mod, CancellationToken cancel)
    {
        Directory.CreateDirectory(directory);
        var serializer = FragmentTemplateLoader.CreateSerializer();
        var loaded = new LoadedFragment[data.Fragments.Length];
        for (int i = 0; i < loaded.Length; i++)
        {
            cancel.ThrowIfCancellationRequested();
            var fragment = data.Fragments[i];
            string glbPath = Path.Combine(directory, fragment.Id + ".glb"), xmlPath = Path.Combine(directory, fragment.Id + ".xml");
            lock (StorageGate)
            {
                RefreshDiskUsage(directory);
                long additional = (File.Exists(glbPath) ? 0 : fragment.Glb.Length) + (File.Exists(xmlPath) ? 0 : fragment.Xml.Length);
                if ((additional > 0 && _diskBytes + additional > Volatile.Read(ref _diskCapacity))
                    || (!File.Exists(xmlPath) && _diskEntries >= Volatile.Read(ref _entryCapacity)))
                    throw new InvalidDataException("Persistent slice asset budget is full. Increase the disk or entry limit in Settings; existing save assets are retained.");
                try { WriteImmutable(glbPath, fragment.Glb); WriteImmutable(xmlPath, fragment.Xml); }
                finally { RefreshDiskUsage(directory); }
            }
            var meshes = new MeshReference[fragment.MeshNames.Length];
            using (var gltf = new GltfLoader(glbPath))
                for (int m = 0; m < meshes.Length; m++)
                {
                    cancel.ThrowIfCancellationRequested();
                    var mesh = new MeshReference { Id = fragment.MeshNames[m], Simple = false, Interleaved = true };
                    mesh.OnDataLoad(mod);
                    mesh.Load(gltf, m, createDeviceMesh: false); // CPU only; never invokes Bind/Shared.Build.
                    meshes[m] = mesh;
                    // Fragments are often hit again as soon as they appear.
                    Purr2D2.Slicing.Detection.TriangleTree.Prepare(mesh.PositionsCompare);
                }
            var bundle = FragmentTemplateLoader.Read(serializer, fragment.Xml, fragment.Id, fragment.Uploads.Length);
            FragmentTopology.Remember(XDocument.Parse(Encoding.UTF8.GetString(fragment.Xml)));
            // Bytes are durable; stop retaining large duplicate GLB/XML buffers in the handoff.
            loaded[i] = new(fragment with { Glb = [], Xml = [] }, meshes, bundle,
                ColliderUploads(bundle, meshes, fragment.Uploads.Length));
        }
        return new(data with { Fragments = loaded.Select(f => f.Data).ToArray() }, loaded);
    }

    // KSA 6005+: ColliderModule.Template.OnDataLoad calls MeshReference.AddToInterleavedBuffers
    // for every mesh collider. Its native DeviceMeshInterleaved constructor would advance the
    // fixed shared-buffer high-water counters after Shared.Build (refusing all later growth) and
    // is never uploaded, while AeroVoxelizer reads collider meshes from the shared buffers every
    // frame. Collider meshes therefore get arena-backed, uploaded device meshes before template
    // initialization, which makes the native call a no-op. Worker-only, pure CPU data.
    internal static (int Mesh, CpuMeshUpload Upload)[] ColliderUploads(AssetBundle bundle, MeshReference[] meshes, int renderMeshes)
    {
        var ids = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var part in bundle.Assets.OfType<PartTemplate>())
            foreach (var colliders in part.Components.OfType<ColliderModule.Template>())
                foreach (var collider in colliders.Colliders.OfType<MeshColliderTemplate>())
                    if (!string.IsNullOrEmpty(collider.Mesh?.Ref)) ids.Add(collider.Mesh.Ref);
        var result = new List<(int, CpuMeshUpload)>();
        for (int m = 0; m < meshes.Length; m++)
        {
            if (!ids.Remove(meshes[m].Id)) continue;
            if (m < renderMeshes) throw new InvalidDataException("A generated collider mesh is also a render surface.");
            result.Add((m, InterleaveCollider(meshes[m])));
        }
        if (ids.Count != 0) throw new InvalidDataException("A generated mesh collider names a mesh outside its fragment.");
        return result.ToArray();
    }

    // The exact byte layout DeviceMeshInterleaved.Bind writes for position/normal/UV0 + u32 indices.
    private static CpuMeshUpload InterleaveCollider(MeshReference mesh)
    {
        var host = mesh.HostMesh;
        var positions = host.GetVertexSpan<Brutal.Numerics.float3>(RenderCore.MeshAttribute.Position);
        var normals = host.GetVertexSpan<Brutal.Numerics.float3>(RenderCore.MeshAttribute.Normal);
        var uvs = host.GetVertexSpan<Brutal.Numerics.float2>(RenderCore.MeshAttribute.Uv0);
        var indices = host.IndexBuffer;
        if (positions.Length == 0 || normals.Length != positions.Length || uvs.Length != positions.Length
            || indices == null || indices.IsEmpty || indices.Stride != 4)
            throw new InvalidDataException("Generated collider mesh does not meet the native position/normal/UV/u32 contract.");
        int vertexBytes = checked(positions.Length * 32), indexBytes = checked(indices.Count * 4);
        var bytes = new byte[vertexBytes + indexBytes];
        for (int v = 0; v < positions.Length; v++)
        {
            var target = bytes.AsSpan(v * 32, 32);
            System.Runtime.InteropServices.MemoryMarshal.Write(target, in positions[v]);
            System.Runtime.InteropServices.MemoryMarshal.Write(target[12..], in normals[v]);
            System.Runtime.InteropServices.MemoryMarshal.Write(target[24..], in uvs[v]);
        }
        indices.AsSpan<byte>().CopyTo(bytes.AsSpan(vertexBytes));
        return new(mesh.Id, vertexBytes, indexBytes, bytes);
    }

    private static void WriteImmutable(string path, byte[] bytes)
    {
        if (File.Exists(path))
        {
            if (!File.ReadAllBytes(path).AsSpan().SequenceEqual(bytes)) throw new InvalidDataException("Persistent slice asset was modified: " + path);
            return;
        }
        string temporary = path + ".tmp-" + Guid.NewGuid().ToString("N");
        try { File.WriteAllBytes(temporary, bytes); File.Move(temporary, path); }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    /// <summary>Main-thread-only, bounded registration/upload/preflight. No synchronous GPU fence wait.</summary>
    internal sealed class UploadJob : IDisposable
    {
        private readonly LoadedSlice _source;
        private readonly IEnumerator<Pace> _steps;
        private readonly List<StagingPool> _pending = new(); // Submitted copies, oldest first.
        private string? _registering;
        private DetachedSliceFragment? _nativePreparing;
        private readonly List<SliceMeshArena.Allocation> _allocations = new(); // Reserved, not yet published.
        private SliceMeshGrowthDemand? _growthDemand;
        internal SliceMeshGrowthDemand? GrowthDemand => _growthDemand;
        private bool _cancelled, _disposed;
        internal readonly List<PreparedPhysicsFragment> Fragments = new();
        internal bool Done { get; private set; }
        internal string? Error { get; private set; }
        internal string SlowestStep { get; private set; } = "none";
        internal double SlowestStepMs { get; private set; }
        /// <summary>Main-thread time of each kind of step: how often it ran, its total and its longest run.</summary>
        internal readonly Dictionary<string, (int Count, double TotalMs, double MaximumMs)> Steps = new(StringComparer.Ordinal);
        private string _step = "asset setup";
        // Work of one frame. Short steps share it; a step that used a good part of it ends the frame,
        // because the next one could be just as long and no step can be interrupted.
        private const double FrameBudgetMs = 2, LongStepMs = .5;
        private enum Pace { Step, EndFrame }
        internal UploadJob(LoadedSlice source)
        {
            _source = source; _steps = Prepare().GetEnumerator(); _activeUploadJobs++; UploadJobs.Add(this);
        }
        internal void Advance()
        {
            if (Done) return;
            long start = Stopwatch.GetTimestamp(), stepStarted = start;
            try
            {
                if (_growthPending) { TryDrainForGrowth(); return; }
                while (true)
                {
                    bool more = _steps.MoveNext();
                    long now = Stopwatch.GetTimestamp();
                    double elapsed = Stopwatch.GetElapsedTime(stepStarted, now).TotalMilliseconds;
                    stepStarted = now;
                    Steps.TryGetValue(_step, out var times);
                    Steps[_step] = (times.Count + 1, times.TotalMs + elapsed, Math.Max(times.MaximumMs, elapsed));
                    if (elapsed > SlowestStepMs) { SlowestStepMs = elapsed; SlowestStep = _step; }
                    if (!more) { Done = true; _steps.Dispose(); break; }
                    if (_steps.Current == Pace.EndFrame || elapsed > LongStepMs
                        || Stopwatch.GetElapsedTime(start, now).TotalMilliseconds > FrameBudgetMs) break;
                }
            }
            catch (Exception error)
            {
                Error = error.Message; Done = true;
                _growthDemand?.Cancel();
                if (_registering != null) FailedPreparations[_registering] = Error + " Asset registration was interrupted; restart to reload it.";
                _steps.Dispose();
            }
        }
        private IEnumerable<Pace> Prepare()
        {
            // Every fragment's meshes are placed and uploaded together, so the fragments share the
            // frames that only wait for the GPU.
            var regions = new List<UploadRegion>();
            var reserved = new Dictionary<string, SliceMeshArena.Allocation>(StringComparer.Ordinal);
            foreach (var loaded in _source.Fragments)
            {
                if (_cancelled) yield break;
                var data = loaded.Data;
                if (FailedPreparations.TryGetValue(data.Id, out var failed)) throw new InvalidOperationException(failed);
                if (reserved.ContainsKey(data.Id) || FindTemplate(data.Id) != null) continue;
                uint vertexBytes = checked((uint)(data.Uploads.Sum(u => (long)u.VertexBytes)
                    + loaded.ColliderUploads.Sum(c => (long)c.Upload.VertexBytes)));
                uint indexBytes = checked((uint)(data.Uploads.Sum(u => (long)u.IndexBytes)
                    + loaded.ColliderUploads.Sum(c => (long)c.Upload.IndexBytes)));
                if (_arena == null) throw new InvalidOperationException("The runtime slice mesh arena is unavailable.");
                SliceMeshArena.Allocation? allocation;
                while (!_arena.TryAllocate(vertexBytes, indexBytes, out allocation) || allocation == null)
                {
                    _growthDemand ??= new(vertexBytes, indexBytes);
                    if (!RequestGrowth(_growthDemand, out string reason)) throw new InvalidOperationException(reason);
                    _step = "waiting for mesh growth";
                    yield return Pace.EndFrame;
                    if (_cancelled) yield break;
                }
                _allocations.Add(allocation); reserved.Add(data.Id, allocation);
                _growthDemand?.Cancel(); _growthDemand = null;
                uint vertex = allocation.VertexOffset, index = allocation.IndexOffset;
                for (int i = 0; i < loaded.Meshes.Length; i++)
                {
                    if (_cancelled) yield break;
                    _step = "mesh binding";
                    var mesh = loaded.Meshes[i];
                    var upload = i < data.Uploads.Length ? data.Uploads[i]
                        : Array.Find(loaded.ColliderUploads, c => c.Mesh == i).Upload;
                    if (upload != null)
                    {
                        var device = MakeDeviceMesh(mesh.HostMesh, vertex, index);
                        if ((uint)device.VerticesSize != upload.VertexBytes || (uint)device.IndicesSize != upload.IndexBytes)
                            throw new InvalidDataException("Prepared mesh and upload sizes disagree.");
                        mesh.DeviceMeshesInterleaved = [device];
                        regions.Add(new(upload.Bytes, 0, upload.VertexBytes, vertex, false));
                        regions.Add(new(upload.Bytes, upload.VertexBytes, upload.IndexBytes, index, true));
                        vertex += (uint)upload.VertexBytes; index += (uint)upload.IndexBytes;
                    }
                    yield return Pace.Step;
                }
            }
            int region = 0, consumed = 0;
            while (region < regions.Count)
            {
                if (_cancelled) break; // Submitted copies still finish below.
                _step = "GPU upload";
                _pending.Add(SubmitBatch(regions, ref region, ref consumed));
                // One batch per frame; the next one does not wait for this one's fence.
                yield return Pace.EndFrame;
                ReleaseFinishedCopies();
            }
            _step = "GPU upload wait";
            while (!ReleaseFinishedCopies()) yield return Pace.EndFrame;

            foreach (var loaded in _source.Fragments)
            {
                // Published registration must drain to keep native IDs complete.
                // Before publication, cancellation may abandon the reserved region
                // after completing only its already-submitted GPU copies.
                if (_cancelled) yield break;
                var data = loaded.Data;
                // Another cut, or this cut's other side, may have registered identical content meanwhile.
                var template = FindTemplate(data.Id);
                if (template == null)
                {
                    if (FailedPreparations.TryGetValue(data.Id, out var failed)) throw new InvalidOperationException(failed);
                    // Nothing becomes visible in the native registry before every upload completed.
                    // From this point an interrupted registration can still leave native references;
                    // the allocation must remain pinned even if the fragment never spawns.
                    var allocation = reserved[data.Id];
                    _arena!.Publish(allocation); _allocations.Remove(allocation);
                    _registering = data.Id;
                    foreach (var mesh in loaded.Meshes)
                    {
                        _step = "mesh registration";
                        FragmentAssetRegistration.Register(mesh);
                        yield return Pace.Step;
                    }
                    var registration = new FragmentAssetRegistration(loaded.Bundle, _mod!);
                    while (!registration.Done)
                    {
                        _step = registration.Step;
                        registration.AdvanceOne();
                        yield return Pace.Step;
                    }
                    template = ModLibrary.Get<PartTemplate>(data.Id);
                    _registeredTemplates++;
                    _registering = null; // A preflight failure can retry a completely registered template.
                }
                if (_cancelled) continue;
                var prepared = new PreparedFragment(template, data.Id, data.Frame.SourceToFragment, data.Extents, data.MassKg);
                // These native global shape pools must never be touched by the CPU worker.
                foreach (var component in template.Components.OfType<ColliderModule.Template>())
                    foreach (var collider in component.Colliders)
                    {
                        _step = "native collider preparation";
                        collider.Resolve();
                        if (!collider.GetShape().Exists) throw new InvalidOperationException("Prepared fragment collider could not be cooked.");
                        yield return Pace.Step;
                        if (_cancelled) break;
                    }
                if (_cancelled) continue;
                _step = "native fragment construction";
                _nativePreparing = new(prepared);
                yield return Pace.Step;
                if (_cancelled)
                {
                    _nativePreparing.Dispose(); _nativePreparing = null;
                    yield return Pace.Step;
                    continue;
                }
                _step = "native fragment tree preparation";
                _nativePreparing.PrepareTree();
                yield return Pace.Step;
                prepared = prepared with { NativeReady = true };
                Prepared[data.Id] = prepared;
                Fragments.Add(new(prepared, data.Frame, data.PositiveSide, _nativePreparing));
                _nativePreparing = null;
                _registering = null;
            }
        }
        private static PartTemplate? FindTemplate(string id)
        {
            if (FragmentAssetRegistration.TryGetAsset<PartTemplate>(id, out var restored)) return restored;
            return Prepared.TryGetValue(id, out var cached) ? cached.Template : null;
        }
        /// <summary>Releases copies whose fence has signalled, so Dispose cannot stall. True when none is left.</summary>
        private bool ReleaseFinishedCopies()
        {
            while (_pending.Count > 0 && _pending[0].WaitFor(0)) { _pending[0].Dispose(); _pending.RemoveAt(0); }
            return _pending.Count == 0;
        }
        internal void Cancel() { _cancelled = true; _growthDemand?.Cancel(); }
        // A requested growth pauses iteration before another batch is recorded. Every
        // extant private pool was submitted immediately; zero-timeout polling drains
        // it without invoking Dispose's submit path on any unrecorded work.
        internal bool TryDrainForGrowth() => ReleaseFinishedCopies();
        // Called only at shutdown or after Done. Normal cancellation drains preparation in
        // the background of subsequent frames so partially registered IDs remain reusable.
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _growthDemand?.Cancel();
            try
            {
                _steps.Dispose();
                // Native StagingPool.Dispose waits for submitted copies before returning.
                // Never retire an unpublished range before that ownership boundary.
                foreach (var pool in _pending) pool.Dispose();
                _pending.Clear();
                foreach (var allocation in _allocations) _arena!.RetireUnpublished(allocation);
                _allocations.Clear();
                _nativePreparing?.Dispose(); _nativePreparing = null;
                foreach (var fragment in Fragments) fragment.Native.Dispose();
            }
            finally { _activeUploadJobs--; UploadJobs.Remove(this); }
        }
    }

    private readonly record struct UploadRegion(byte[] Bytes, int Start, int Count, uint Destination, bool Index);
    private static unsafe StagingPool SubmitBatch(List<UploadRegion> regions, ref int region, ref int consumed)
    {
        // Filling a batch is one memory copy on the main thread, well under a millisecond.
        const int MaximumBatch = 4 * 1024 * 1024;
        long remaining = -consumed;
        for (int i = region; i < regions.Count && remaining < MaximumBatch; i++) remaining += regions[i].Count;
        int batch = (int)Math.Min(remaining, MaximumBatch);
        var renderer = Program.GetRenderer();
        var pool = renderer.Allocator.CreateStagingPool(renderer.Graphics, 1);
        try
        {
            var staging = pool.AddStagingBuffer(new ByteSize((uint)batch));
            var commands = pool.NextCommandBuffer(); commands.Begin();
            using (var mapped = staging.Map())
            {
                var destination = mapped.AsSpan(); int written = 0;
                while (region < regions.Count && written < batch)
                {
                    var item = regions[region];
                    int count = Math.Min(item.Count - consumed, batch - written);
                    item.Bytes.AsSpan(item.Start + consumed, count).CopyTo(destination.Slice(written, count));
                    var copy = new VkBufferCopy { SrcOffset = new ByteSize((uint)written), DstOffset = new ByteSize(item.Destination + (uint)consumed), Size = new ByteSize((uint)count) };
                    commands.CopyBuffer(staging.VkBuffer, item.Index ? DeviceMeshInterleaved.Shared.IndexAllocation.VkBuffer : DeviceMeshInterleaved.Shared.VertexAllocation.VkBuffer, copy);
                    written += count; consumed += count;
                    if (consumed == item.Count) { region++; consumed = 0; }
                }
            }
            var barrier = new VkMemoryBarrier { SrcAccessMask = VkAccessFlags.TransferWriteBit, DstAccessMask = VkAccessFlags.VertexAttributeReadBit | VkAccessFlags.IndexReadBit };
            commands.PipelineBarrier(VkPipelineStageFlags.TransferBit, VkPipelineStageFlags.VertexInputBit, VkDependencyFlags.None,
                new ReadOnlySpan<VkMemoryBarrier>(ref barrier), default, default);
            commands.End(); pool.Submit();
            return pool;
        }
        catch { pool.Dispose(); throw; }
    }
}
