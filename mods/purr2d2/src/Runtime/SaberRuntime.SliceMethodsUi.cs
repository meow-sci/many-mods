using Brutal.ImGuiApi;
using KSA;

namespace Purr2D2.Runtime;

internal sealed partial class SaberRuntime
{
    private void DrawSliceMethodSettings()
    {
        Section("Methods", first: true);
        bool passive = _settings.PassiveContactCutsEnabled;
        if (CheckboxRow("Cut while moving", "PassiveContactCutsEnabled", ref passive,
                "A lit blade also cuts when it touches things, not only on SWING or Slice."))
            _settings.PassiveContactCutsEnabled = passive;
        _settings.VesselContactDetector = SliceMethod("Vessel contact", "VesselContactDetector", _settings.VesselContactDetector,
            ("legacy-ribbon", "Mesh ribbon"), ("cached-ribbon", "Cached ribbon (experimental)"));
        _settings.ClutterContactDetector = SliceMethod("Tree and rock contact", "ClutterContactDetector", _settings.ClutterContactDetector,
            ("legacy-rays", "Sampled rays"), ("all-hit-rays", "All-hit rays"), ("capsule-sweep", "Capsule sweep (experimental)"));
        _settings.ContactPlaneStrategy = SliceMethod("Cut plane", "ContactPlaneStrategy", _settings.ContactPlaneStrategy,
            ("legacy-contact", "Legacy contact"), ("blade-strict", "Strict blade plane"),
            ("blade-limited", "Limited blade plane"), ("sweep-fit", "Sweep fit"));

        Section("Processing");
        _settings.SliceExecutionMode = SliceMethod("Mode", "SliceExecutionMode", _settings.SliceExecutionMode,
            ("legacy-serial", "One cut at a time"), ("queued", "Queued"));
        if (_settings.SliceExecutionMode == "queued")
        {
            int workers = _settings.SliceWorkerCount, pending = _settings.SlicePendingTargetLimit;
            int memory = _settings.SliceWorkingMemoryMiB;
            if (DragIntRow("Workers", "SliceWorkerCount", ref workers, 1, 4, .05f,
                    tip: $"This computer allows {Math.Max(1, Environment.ProcessorCount - 2)}."))
                _settings.SliceWorkerCount = workers;
            if (DragIntRow("Pending targets", "SlicePendingTargetLimit", ref pending, 16, 512))
                _settings.SlicePendingTargetLimit = pending;
            if (DragIntRow("Working memory", "SliceWorkingMemoryMiB", ref memory, 64, 1024, 1, " MiB"))
                _settings.SliceWorkingMemoryMiB = memory;
        }
        bool queuedActive = _clutterQueue != null || _vesselQueue != null;
        bool modeWaiting = (_settings.SliceExecutionMode == "queued") != queuedActive;
        bool sizeWaiting = _clutterQueue != null && (_clutterQueueWorkers != _settings.SliceWorkerCount
            || _clutterQueueLimit != _settings.SlicePendingTargetLimit);
        if (modeWaiting || sizeWaiting) Hint("Changes apply once current cuts finish.");
        if (SliceWorkActive || _activeClutterDetector == "capsule-sweep")
        {
            Gap();
            if (ConsoleButton("Cancel pending cuts", ButtonColumn(1))) _cancelQueuedClutterRequested = true;
        }

        if (SliceClutterCoverageHooks.ReadinessKnown)
        {
            Section("Clutter Coverage");
            bool extendCoverage = _settings.SliceClutterReachExtension;
            if (CheckboxRow("Extend (experimental)", "SliceClutterReachExtension", ref extendCoverage,
                    "Loads ground clutter out to the blade's reach, up to 64 m. Costs generation and physics time."))
                _settings.SliceClutterReachExtension = extendCoverage;
            if (_settings.SliceClutterReachExtension)
            {
                var coverage = SliceClutterCoverageHooks.Status;
                Readout("State", coverage.State.ToString());
                Readout("Reach", $"{coverage.Admitted:F1} / {coverage.Requested:F1} m");
                Readout("Cells ready", $"{coverage.ReadyCells} / {coverage.Expected}");
                if (_coverageDiagnostic.Length != 0) Hint(_coverageDiagnostic);
            }
        }
    }

    // Keep a known but unavailable requested preference intact until the user
    // explicitly selects the active fallback.
    private static string SliceMethod(string label, string id, string requested, params (string Id, string Label)[] choices)
    {
        var selected = Array.FindIndex(choices, choice => choice.Id == requested);
        ConsoleWidgets.BeginRow(label);
        if (ConsoleWidgets.BeginComboControl(id, choices[selected < 0 ? 0 : selected].Label, pending: false))
        {
            try
            {
                foreach (var choice in choices)
                    if (ImGui.Selectable(choice.Label, requested == choice.Id)) requested = choice.Id;
            }
            finally { ConsoleWidgets.EndComboControl(); }
        }
        ConsoleWidgets.EndRow();
        if (Array.FindIndex(choices, choice => choice.Id == requested) < 0)
            Hint($"{requested} is unavailable; using {choices[0].Label}.");
        return requested;
    }
}
