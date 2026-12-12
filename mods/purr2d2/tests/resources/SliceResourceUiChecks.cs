using Brutal.ImGuiApi;

namespace Purr2D2.Runtime;

internal sealed partial class SaberRuntime
{
    public static void Main()
    {
        const uint mib = 1024 * 1024;
        var runtime = new SaberRuntime
        {
            _sliceResourceUsage = new(32 * mib, 128 * mib, 8 * mib, 64 * mib,
                12, 5, 1, 2, 0, 2 * mib, mib, 3 * mib, mib,
                true, 512 * mib, 256 * mib, 900UL * mib, 300UL * mib, 2, true, "Waiting for uploads."),
            _sliceResourceVehicleCount = 42, _sliceResourceDebrisCount = 7, _sliceResourceStatus = "Resource snapshot ready."
        };
        void Draw(params string[] clicks)
        {
            ImGui.Reset(); foreach (string click in clicks) ImGui.Clicks.Add(click);
            runtime.DrawSliceResourceSettings();
            Check(ImGui.Balanced, "resource controls balance disabled scopes");
        }
        Draw();
        Check(ImGui.Text.Contains("Vertices: 32 MiB / 128 MiB") && ImGui.Text.Contains("Indices: 8 MiB / 64 MiB")
            && ImGui.Text.Contains("Physics vehicles: 42 / 128")
            && ImGui.Text.Contains("Slice debris: 7")
            && ImGui.Text.Contains("Resource snapshot ready.") && runtime._cacheClears == 0 && runtime._debrisClears == 0,
            "resource UI displays the immutable memory, physics and status snapshots without maintenance");
        Check(ImGui.Text.Contains("Growth limits: 512 MiB / 256 MiB") && ImGui.Text.Contains("Growth: on, grown 2x (waiting)")
            && ImGui.Text.Contains("Game buffers: 900 MiB / 300 MiB")
            && ImGui.Text.Contains("Waiting for uploads."),
            "growth status and actual shared game allocations are shown separately from slice capacity");

        ImGui.Reset(); ImGui.SliderChanges["##SliceVertexArenaMiB"] = 256;
        ImGui.SliderChanges["##SliceIndexArenaMiB"] = 128;
        runtime.DrawSliceResourceSettings();
        Check(runtime._settings.SliceVertexArenaMiB == 256 && runtime._settings.SliceIndexArenaMiB == 128
            && runtime._appliedSettings == 1
            && ImGui.Text.Any(text => text.Contains("Initial memory applies after restarting KSA")),
            "initial memory sliders explain restart and synchronize ceilings without resizing the initial reservation");
        ImGui.Reset(); ImGui.SliderChanges["##SlicePhysicsVehicleLimit"] = 256;
        runtime.DrawSliceResourceSettings();
        Check(runtime._settings.SlicePhysicsVehicleLimit == 256 && runtime._appliedSettings == 2,
            "physics edits are validated and queued for immediate application");
        ImGui.Reset(); ImGui.CheckboxChanges["##SliceAutoGrow"] = false;
        ImGui.SliderChanges["##SliceVertexMaximumMiB"] = 768; ImGui.SliderChanges["##SliceIndexMaximumMiB"] = 320;
        runtime.DrawSliceResourceSettings();
        Check(!runtime._settings.SliceAutoGrow && runtime._settings.SliceVertexMaximumMiB == 768
            && runtime._settings.SliceIndexMaximumMiB == 320 && runtime._appliedSettings == 3
            && runtime._settings.SliceVertexArenaMiB == 256 && runtime._settings.SliceIndexArenaMiB == 128,
            "growth toggle and ceilings apply immediately without changing startup reservations");
        ImGui.Reset(); ImGui.SliderChanges["##SliceVertexMaximumMiB"] = 1;
        ImGui.SliderChanges["##SliceIndexMaximumMiB"] = 1;
        runtime.DrawSliceResourceSettings();
        Check(runtime._settings.SliceVertexMaximumMiB == 256 && runtime._settings.SliceIndexMaximumMiB == 128,
            "growth controls cannot set ceilings below the selected startup reservation");

        int applied = runtime._appliedSettings;
        ImGui.Reset(); ImGui.SliderChanges["##SliceTriangleLimit"] = 240_000;
        runtime.DrawSliceResourceSettings();
        Check(runtime._settings.SliceTriangleLimit == 240_000
            && runtime._appliedSettings == applied + 1,
            "the detail control applies at once");
        ImGui.Reset(); ImGui.SliderChanges["##SliceTriangleLimit"] = int.MinValue;
        runtime.DrawSliceResourceSettings();
        Check(runtime._settings.SliceTriangleLimit == Purr2D2.Core.SliceResourceLimits.MinimumTriangleLimit,
            "the detail control clamps out-of-range edits to supported ceilings and floors");

        Draw("Clear unused caches");
        Check(runtime._cacheClears == 1 && runtime._debrisClears == 0,
            "cache clearing queues only cache maintenance");
        Draw("Remove slice debris");
        Check(runtime._confirmSliceDebrisRemoval && runtime._debrisClears == 0
            && ImGui.Text.Any(text => text.Contains("Remove 7")),
            "debris removal first displays a count and a confirmation without removing anything");
        Draw("Keep debris");
        Check(!runtime._confirmSliceDebrisRemoval && runtime._debrisClears == 0,
            "declining confirmation keeps debris and dismisses the prompt");
        Draw("Remove slice debris"); Draw("Confirm removal");
        Check(!runtime._confirmSliceDebrisRemoval && runtime._debrisClears == 1,
            "explicit confirmation queues one debris removal and clears its confirmation state");
        Draw("Confirm removal");
        Check(runtime._debrisClears == 1, "a later click cannot repeat a completed removal confirmation");

        Draw("Remove slice debris"); runtime.CanMaintainSliceResources = false;
        Draw("Clear unused caches", "Remove slice debris", "Confirm removal");
        Check(!runtime._confirmSliceDebrisRemoval && runtime._cacheClears == 1 && runtime._debrisClears == 1,
            "a busy or unavailable world disables maintenance and discards an older confirmation");
        runtime.CanMaintainSliceResources = true; runtime._sliceResourceDebrisCount = 0;
        Draw("Remove slice debris", "Confirm removal");
        Check(!runtime._confirmSliceDebrisRemoval && runtime._debrisClears == 1,
            "zero eligible debris cannot open or accept a removal confirmation");
        runtime.CheckSavedPieces();
        Console.WriteLine("Slice resource UI checks passed (snapshot usage, initial memory, bounded live growth, cleanup confirmation and availability).");
    }

    private void CheckSavedPieces()
    {
        void Draw(params string[] clicks)
        {
            ImGui.Reset(); foreach (string click in clicks) ImGui.Clicks.Add(click);
            DrawSavedPieceSettings();
            Check(ImGui.Balanced, "saved piece controls balance disabled scopes");
        }
        Draw("Delete all saved pieces");
        Check(!_settings.SaveSlicedPieces && !_confirmPieceDeletion && ImGui.Text.Contains("On disk: nothing"),
            "saving pieces is off by default, and without any there is nothing to delete");
        ImGui.Reset(); ImGui.CheckboxChanges["##SaveSlicedPieces"] = true; DrawSavedPieceSettings();
        Check(_settings.SaveSlicedPieces, "one checkbox turns saving on");
        _pieces = new(2, 281, 179 * 1024 * 1024);
        Draw("Delete them");
        Check(_pieceDeletions == 0 && new[] { "On disk: 179 MiB", "Saves with pieces: 2", "Files from older versions: 281" }.All(ImGui.Text.Contains), "the window shows what pieces take and deletes nothing unasked");
        Draw("Delete all saved pieces");
        Check(_confirmPieceDeletion && _pieceDeletions == 0 && ImGui.Text.Any(text => text.Contains("179 MiB") && text.Contains("saves still load")),
            "deletion first says how much and what happens to saves");
        Draw("Keep them");
        Check(!_confirmPieceDeletion && _pieceDeletions == 0, "declining keeps the pieces");
        Draw("Delete all saved pieces"); Draw("Delete them"); Draw("Delete them");
        Check(!_confirmPieceDeletion && _pieceDeletions == 1 && _settings.SaveSlicedPieces, "confirming deletes once and leaves the setting alone");
    }

    private static void Check(bool condition, string message)
    { if (!condition) throw new InvalidOperationException("Slice resource UI check failed: " + message); }
}
