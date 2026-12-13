using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using System.Xml.Linq;
using Brutal;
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
    // What a save needs to describe a piece, a few KB each; meshes are exported from the game's own copies.
    private static readonly ConcurrentDictionary<string, byte[]> Descriptions = new(StringComparer.Ordinal);

    internal static KSA.Mod CaptureWorkerContext() =>
        _initialized && _mod != null ? _mod : throw new InvalidOperationException("Runtime slice assets are unavailable.");

    /// <summary>Worker-only CPU loading from the memory the cut was written to; nothing touches the disk. The native
    /// loader creates detached meshes, exactly as MeshAtlasFileReference.Load does at startup. No registry, renderer,
    /// shared mesh allocator, world, or global shape pool is accessed here, so several cuts may load at once: the
    /// serializer and the topology cache may be used by any thread.</summary>
    internal static LoadedSlice LoadDetached(CpuSlice data, KSA.Mod mod, CancellationToken cancel)
    {
        var serializer = FragmentTemplateLoader.CreateSerializer();
        var loaded = new LoadedFragment[data.Fragments.Length];
        for (int i = 0; i < loaded.Length; i++)
        {
            cancel.ThrowIfCancellationRequested();
            var fragment = data.Fragments[i];
            var meshes = new MeshReference[fragment.MeshNames.Length];
            using (var gltf = MemoryGltf.Open(fragment.Mesh))
                for (int m = 0; m < meshes.Length; m++)
                {
                    cancel.ThrowIfCancellationRequested();
                    meshes[m] = FragmentLoader.LoadMesh(gltf, m, fragment.MeshNames[m], mod);
                }
            var bundle = FragmentTemplateLoader.Read(serializer, fragment.Xml, fragment.Id, fragment.Uploads.Length);
            FragmentTopology.Remember(XDocument.Parse(Encoding.UTF8.GetString(fragment.Xml)));
            Descriptions[fragment.Id] = fragment.Xml;
            // The meshes are loaded; stop retaining large duplicate buffers in the handoff.
            loaded[i] = new(fragment with { Mesh = GlbParts.Empty, Xml = [] }, meshes, bundle,
                FragmentLoader.ColliderUploads(bundle, meshes, fragment.Uploads.Length));
        }
        return new(data with { Fragments = loaded.Select(f => f.Data).ToArray() }, loaded);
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
        private readonly bool _assetsOnly;
        /// <param name="assetsOnly">Only register the pieces, as for a save that is about to build its own vehicles of them.</param>
        internal UploadJob(LoadedSlice source, bool assetsOnly = false)
        {
            _source = source; _assetsOnly = assetsOnly; _steps = Prepare().GetEnumerator(); _activeUploadJobs++; UploadJobs.Add(this);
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
                if (_registering != null) FailedPreparations[_registering] = Error + " Asset registration was interrupted; restart to use it again.";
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
                if (_cancelled || _assetsOnly) continue;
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
