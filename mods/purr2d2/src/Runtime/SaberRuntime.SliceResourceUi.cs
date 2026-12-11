using Brutal.ImGuiApi;
using Purr2D2.Core;

namespace Purr2D2.Runtime;

internal sealed partial class SaberRuntime
{
    private bool _confirmSliceDebrisRemoval;

    private void DrawSliceResourceSettings()
    {
        var usage = _sliceResourceUsage;
        Section("Graphics Memory", first: true);
        Readout("Vertices", $"{SliceMemoryLabel(usage.VertexBytesUsed)} / {SliceMemoryLabel(usage.VertexBytesCapacity)}");
        Readout("Indices", $"{SliceMemoryLabel(usage.IndexBytesUsed)} / {SliceMemoryLabel(usage.IndexBytesCapacity)}");
        Readout("Growth", $"{(usage.GrowthEnabled ? "on" : "off")}, grown {usage.GrowthCount}x{(usage.GrowthPending ? " (waiting)" : "")}");
        Readout("Growth limits", $"{SliceMemoryLabel(usage.VertexBytesMaximum)} / {SliceMemoryLabel(usage.IndexBytesMaximum)}");
        Readout("Game buffers", $"{SliceMemoryLabel((long)usage.GlobalVertexBufferBytes)} / {SliceMemoryLabel((long)usage.GlobalIndexBufferBytes)}",
            "All the game's meshes, not only fragments.");
        Readout("Recoverable", SliceMemoryLabel(usage.ReclaimableVertexBytes + (long)usage.ReclaimableIndexBytes));
        Readout("Recovered", SliceMemoryLabel(usage.ReclaimedVertexBytes + usage.ReclaimedIndexBytes));
        if (!string.IsNullOrWhiteSpace(usage.GrowthStatus) && usage.GrowthStatus != "Ready") Hint(usage.GrowthStatus);

        Section("Fragments");
        Readout("Templates", $"{usage.RuntimeTemplateCount} loaded, {usage.PreparedCacheCount} prepared");
        Readout("Uploads", $"{usage.ActiveUploadJobs} active, {usage.FailedPreparationCount} failed");
        Readout("Hot cut faces", usage.HotCapCount.ToString());
        Readout("Saved assets", $"{SliceMemoryLabel(usage.DiskBytes)} / {SliceMemoryLabel(usage.DiskByteCapacity)}");
        Readout("Asset entries", $"{usage.DiskEntries} / {usage.DiskEntryCapacity}");
        Readout("Physics vehicles", $"{_sliceResourceVehicleCount} / {_settings.SlicePhysicsVehicleLimit}");
        Readout("Slice debris", _sliceResourceDebrisCount.ToString());

        Section("Limits");
        int vertex = _settings.SliceVertexArenaMiB, index = _settings.SliceIndexArenaMiB;
        bool autoGrow = _settings.SliceAutoGrow;
        int vertexMaximum = _settings.SliceVertexMaximumMiB, indexMaximum = _settings.SliceIndexMaximumMiB;
        int disk = _settings.SliceAssetDiskMiB, entries = _settings.SliceAssetEntryLimit;
        int vehicles = _settings.SlicePhysicsVehicleLimit;
        int solids = _settings.SliceSolidLimit, triangles = _settings.SliceTriangleLimit;
        bool changed = false;
        changed |= DragIntRow("Closed solids", "SliceSolidLimit", ref solids,
            SliceResourceLimits.MinimumSolidLimit, SliceResourceLimits.MaximumSolidLimit, 16,
            tip: "Most separate solids in a sliced part and in each piece.");
        changed |= DragIntRow("Source triangles", "SliceTriangleLimit", ref triangles,
            SliceResourceLimits.MinimumTriangleLimit, SliceResourceLimits.MaximumTriangleLimit, 1000,
            tip: "Most triangles in a part being sliced.");
        changed |= DragIntRow("Initial vertices", "SliceVertexArenaMiB", ref vertex,
            SliceResourceLimits.MinimumVertexArenaMiB, SliceResourceLimits.MaximumVertexArenaMiB, 1, " MiB");
        changed |= DragIntRow("Initial indices", "SliceIndexArenaMiB", ref index,
            SliceResourceLimits.MinimumIndexArenaMiB, SliceResourceLimits.MaximumIndexArenaMiB, 1, " MiB");
        changed |= CheckboxRow("Grow when full", "SliceAutoGrow", ref autoGrow,
            "Growing can briefly pause rendering.");
        changed |= DragIntRow("Maximum vertices", "SliceVertexMaximumMiB", ref vertexMaximum,
            vertex, SliceResourceLimits.MaximumVertexArenaMiB, 1, " MiB");
        changed |= DragIntRow("Maximum indices", "SliceIndexMaximumMiB", ref indexMaximum,
            index, SliceResourceLimits.MaximumIndexArenaMiB, 1, " MiB");
        changed |= DragIntRow("Slice storage", "SliceAssetDiskMiB", ref disk,
            SliceResourceLimits.MinimumAssetDiskMiB, SliceResourceLimits.MaximumAssetDiskMiB, 16, " MiB");
        changed |= DragIntRow("Slice entries", "SliceAssetEntryLimit", ref entries,
            SliceResourceLimits.MinimumAssetEntryLimit, SliceResourceLimits.MaximumAssetEntryLimit, 16);
        changed |= DragIntRow("Physics vehicles", "SlicePhysicsVehicleLimit", ref vehicles,
            SliceResourceLimits.MinimumPhysicsVehicleLimit, SliceResourceLimits.MaximumPhysicsVehicleLimit, 1,
            tip: "No new cuts once the physics bubble holds this many vehicles.");
        if (changed)
        {
            _settings.SliceVertexArenaMiB = vertex; _settings.SliceIndexArenaMiB = index;
            _settings.SliceAutoGrow = autoGrow;
            _settings.SliceVertexMaximumMiB = vertexMaximum; _settings.SliceIndexMaximumMiB = indexMaximum;
            _settings.SliceAssetDiskMiB = disk; _settings.SliceAssetEntryLimit = entries;
            _settings.SlicePhysicsVehicleLimit = vehicles;
            _settings.SliceSolidLimit = solids; _settings.SliceTriangleLimit = triangles;
            _settings.Validate();
            // Validation can raise a maximum to match an edited startup size;
            // only growth limits apply live, never the startup reservation.
            ApplySliceResourceSettings();
        }
        var geometry = new SliceGeometryBudget(_settings.SliceSolidLimit, _settings.SliceTriangleLimit);
        Readout("Output triangles", $"{geometry.OutputTriangles:N0}, {geometry.FragmentTriangles:N0} per piece");
        Hint("Initial memory applies after restarting KSA.");

        Section("Cleanup");
        bool maintain = CanMaintainSliceResources;
        if (!maintain || _sliceResourceDebrisCount <= 0) _confirmSliceDebrisRemoval = false;
        float half = ButtonColumn(2);
        ImGui.BeginDisabled(!maintain);
        try
        {
            if (ConsoleButton("Clear unused caches", half) && maintain) QueueSliceCacheClear();
            ButtonGap();
            ImGui.BeginDisabled(_sliceResourceDebrisCount <= 0);
            try
            {
                if (ConsoleButton("Remove slice debris", half, UiButton.Danger) && maintain && _sliceResourceDebrisCount > 0)
                    _confirmSliceDebrisRemoval = true;
            }
            finally { ImGui.EndDisabled(); }
        }
        finally { ImGui.EndDisabled(); }
        if (!maintain) Hint("Available in flight while slicing and Furce are idle.");

        if (_confirmSliceDebrisRemoval)
        {
            Gap();
            Hint($"Remove {_sliceResourceDebrisCount} debris vessel(s)? Saved fragment files stay on disk.");
            Gap();
            if (ConsoleButton("Confirm removal", half, UiButton.Danger))
            {
                if (CanMaintainSliceResources) QueueSliceDebrisClear();
                _confirmSliceDebrisRemoval = false;
            }
            ButtonGap();
            if (ConsoleButton("Keep debris", half)) _confirmSliceDebrisRemoval = false;
        }
        if (!string.IsNullOrWhiteSpace(_sliceResourceStatus))
        {
            Gap();
            Hint(_sliceResourceStatus);
        }
    }

    private static string SliceMemoryLabel(long bytes) => $"{bytes / (1024d * 1024):0.#} MiB";
}
