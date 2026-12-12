using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using Purr2D2.Core;
using Purr2D2.Rendering;
using System.Diagnostics;

namespace Purr2D2.Runtime;

internal sealed partial class SaberRuntime
{
    private const string SettingsSignature = "MSC-P2D";

    private enum SettingsTab { Blade, Furce, Kitten, Hud, Slicing, Memory, Debug }

    private static readonly string[] SettingsTabLabels = ["BLADE", "FURCE", "KITTEN", "HUD", "SLICING", "MEMORY", "DEBUG"];

    private string? _preferencesSaveError;
    private bool _settingsWindowBoundsAvailable, _confirmResetAll;
    private float2 _settingsWindowMin, _settingsWindowMax;
    private int _settingsTab;

    private bool SettingsContainsPointer(float2 pointer) => _enabled && _windowVisible && Program.DrawUI
        && _settingsWindowBoundsAvailable && pointer.X >= _settingsWindowMin.X && pointer.X <= _settingsWindowMax.X
        && pointer.Y >= _settingsWindowMin.Y && pointer.Y <= _settingsWindowMax.Y;

    /// <summary>The submenu's label in StarMap's Mods menu: Mods > purr2d2.</summary>
    internal const string MenuLabel = "purr2d2";

    /// <summary>
    /// The entries of Mods > purr2d2. shared/ModsMenu draws the Mods and purr2d2 headers (through the game's
    /// ImGuiHelper.BeginMenu, which pins the popup to the owning viewport and clamps its height) and keeps an
    /// auto-hiding menu bar in use while the menu is open.
    /// </summary>
    internal void DrawMenuEntries()
    {
        if (_disposed) return;
        if (ImGui.MenuItem("Enabled", default(ImString), _enabled, _ready)) SetEnabled(!_enabled);
        if (ImGui.MenuItem("Kitten List", default(ImString), _settings.KittenListUiEnabled))
            SetKittenListUiVisible(!_settings.KittenListUiEnabled);
        if (ImGui.MenuItem("The Furce HUD", default(ImString), _settings.ForceUiEnabled))
            SetForceUiVisible(!_settings.ForceUiEnabled);
        if (ImGui.MenuItem("Big Fucking Laster 9000 HUD", default(ImString), _settings.BFL9KUiEnabled))
            SetBFL9KUiVisible(!_settings.BFL9KUiEnabled);
        ImGui.Separator();
        if (ImGui.MenuItem("Arrange HUD", default(ImString), _arrangeHud, _enabled)) SetArrangeHud(!_arrangeHud);
        if (ImGui.MenuItem("Reset HUD layout")) ResetHudPlacement();
        if (ImGui.MenuItem("Settings", default(ImString), _windowVisible, _enabled)) ToggleSettingsWindow();
    }

    private void ToggleSettingsWindow()
    {
        _windowVisible = !_windowVisible;
        _settingsWindowBoundsAvailable = false;
        _confirmResetAll = false;
        if (!_windowVisible) return;
        ResetOverlaySwing();
        ResetForceGestures();
        DismissKittenColorPicker();
    }

    internal void SetInitializationFault(string message)
    {
        _fault = "Initialization failed: " + message;
        _ready = false;
        EnvironmentLightingPatch.Release();
        _windowVisible = _enabled;
        // The caller removes our Harmony hooks after this, so release partial ownership now.
        Cleanup(ResetWorld, "World");
        Cleanup(DisposeForce, "Force capture");
        Cleanup(_forcePose.Dispose, "Force pose");
        Cleanup(_somersaultMotion.Dispose, "Somersault motion");
        Cleanup(_somersaultPose.Dispose, "Somersault pose");
        Cleanup(_audio.Shutdown, "Audio");
        Cleanup(_renderer.Dispose, "Renderer");
        Cleanup(_pose.Dispose, "Pose");
    }

    /// <summary>
    /// The settings window, in the game's console style like its own Settings window: a section rail on the left,
    /// the section's rows on the right, and a footer with the first error and Reset all.
    /// </summary>
    internal void DrawUi()
    {
        _settingsWindowBoundsAvailable = false;
        ObserveSettingsAutosave();
        if (!_enabled || !_windowVisible || _disposed || !Program.DrawUI)
        { _confirmSliceDebrisRemoval = false; _confirmResetAll = false; return; }
        using var zone = Purr2D2Profiler.Cpu(CpuRow.Window);
        try
        {
            var viewport = ImGui.GetMainViewport();
            float em = ImGui.GetFontSize();
            var workSize = viewport.WorkSize;
            ImGui.SetNextWindowSizeConstraints(new float2(MathF.Min(30 * em, workSize.X), MathF.Min(22 * em, workSize.Y)), workSize);
            ImGui.SetNextWindowPos(viewport.WorkPos + workSize * .5f, ImGuiCond.FirstUseEver, new float2(.5f, .5f));
            var initial = new float2(MathF.Min(38 * em, workSize.X), MathF.Min(36 * em, workSize.Y * .85f));
            bool open = _windowVisible;
            if (!ConsoleStyle.BeginWindow("purr2d2-settings", "PURR2D2", SettingsSignature, ref open, initial,
                    ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse))
            {
                if (!open) _windowVisible = false;
                return; // it has already ended the window
            }
            try
            {
                var layout = ConsoleStyle.CurrentLayout;
                _settingsWindowMin = layout.WindowPos;
                _settingsWindowMax = layout.WindowPos + layout.WindowSize;
                _settingsWindowBoundsAvailable = true;
                DrawSettingsBody(layout);
                DrawSettingsFooter();
            }
            finally { ConsoleStyle.EndWindow(); }
            if (!open) { _windowVisible = false; _confirmResetAll = false; }
        }
        catch (Exception ex) { Report("Settings window failed", ex); }
        finally { ObserveSettingsAutosave(); }
    }

    private void DrawSettingsBody(ConsoleLayout layout)
    {
        ConsoleStyle.PushWidgetStyle();
        try
        {
            float padding = ConsoleStyle.ContentPaddingPx;
            var pos = layout.BodyPos + new float2(padding);
            var size = new float2(MathF.Max(0, layout.BodySize.X - padding * 2), MathF.Max(0, layout.BodySize.Y - padding * 2));
            float rail = ConsoleWidgets.NavRailWidth(SettingsTabLabels) + ConsoleStyle.WindowBorderThicknessPx;
            ConsoleStyle.BeginBody("purr2d2-rail", pos, new float2(rail, size.Y), ImGuiWindowFlags.NoScrollbar);
            int active = _settingsTab;
            if (ConsoleWidgets.NavRail("purr2d2-nav", SettingsTabLabels, ref active, ReadOnlySpan<bool>.Empty, size.Y, out _))
                _settingsTab = active;
            ConsoleStyle.EndBody();
            ConsoleStyle.BeginBody("purr2d2-section", new float2(pos.X + rail + padding, pos.Y),
                new float2(ConsoleStyle.BodyContentWidth(rail) - padding, size.Y));
            var tab = (SettingsTab)_settingsTab;
            if (tab != SettingsTab.Memory) _confirmSliceDebrisRemoval = false;
            switch (tab)
            {
                case SettingsTab.Blade: DrawSaberAppearanceSettings(); break;
                case SettingsTab.Furce: DrawForceSettings(); break;
                case SettingsTab.Kitten: DrawSaberCharacterSettings(); DrawCapeSettings(); break;
                case SettingsTab.Hud: DrawControlPositionSettings(); break;
                case SettingsTab.Slicing: DrawSliceMethodSettings(); DrawClutterSliceSettings(); break;
                case SettingsTab.Memory: DrawSliceResourceSettings(); break;
                default: DrawDiagnosticsSettings(); break;
            }
            Gap();
            ConsoleStyle.EndBody();
        }
        finally { ConsoleStyle.PopWidgetStyle(); }
    }

    /// <summary>The first problem there is, else nothing; Reset all (with a confirm step) on the right.</summary>
    private void DrawSettingsFooter()
    {
        ConsoleStyle.BeginFooter();
        string? error = _fault ?? _renderer.LastError ?? _audio.LastError ?? _preferencesSaveError;
        if (error != null) ConsoleStyle.FooterWarning(error);
        float spacing = ImGui.GetStyle().ItemSpacing.X;
        if (!_confirmResetAll)
        {
            ConsoleStyle.FooterRightAlign(ConsoleWidgets.ButtonWidth("RESET ALL"));
            if (ConsoleWidgets.DangerButton("RESET ALL")) _confirmResetAll = true;
            ConsoleWidgets.ItemTooltip("Every Purr2D2 setting back to its default.");
        }
        else
        {
            ConsoleStyle.FooterRightAlign(ConsoleWidgets.ButtonWidth("CONFIRM RESET") + spacing + ConsoleWidgets.ButtonWidth("CANCEL"));
            if (ConsoleWidgets.DangerButton("CONFIRM RESET")) { ResetAllSettings(); _confirmResetAll = false; }
            ImGui.SameLine(0, spacing);
            if (ConsoleWidgets.Button("CANCEL")) _confirmResetAll = false;
        }
        ConsoleStyle.EndFooter();
    }

    private void ObserveSettingsAutosave()
    {
        double now = Stopwatch.GetTimestamp() / (double)Stopwatch.Frequency;
        _settingsAutosaver.Observe(_settings, now);
        _preferencesSaveError = _settingsAutosaver.LastError is { } error
            ? "Could not update saved preferences: " + error
            : null;
    }

    private void ResetAllSettings()
    {
        SetArrangeHud(false);
        InvalidateHudHosts();
        _settings = new SaberSettings();
        _settings.Validate();
        _settingsAutosaver.DeletePreferencesAndRebase(_settings);
        _preferencesSaveError = _settingsAutosaver.LastError is { } error
            ? "Could not reset saved preferences: " + error
            : null;
        ApplySliceResourceSettings();
    }

    private void DrawSaberAppearanceSettings()
    {
        bool changed = false;
        bool extendedLighting = _settings.ExtendedEnvironmentLighting;
        float length = _settings.BladeLength, volume = _settings.Volume, sliceReach = _settings.SliceReachMultiplier;

        Section("Blade", first: true);
        changed |= DragFloatRow("Default length", "BladeLength", ref length, .25f, SaberLimits.MaximumBladeLength, .01f, 2, " m");
        changed |= DragFloatRow("Slice reach", "SliceReachMultiplier", ref sliceReach,
            SaberLimits.MinimumSliceReachMultiplier, SaberLimits.MaximumSliceReachMultiplier, .01f, 2, "x",
            "How far past the blade tip a part still counts as hit.");
        float effectiveLength = _activeSaber?.BladeLengthOverride ?? length;
        double visibleLength = _pose.ClashHeld ? _pose.ClashHeldBladeLength : _blade.Deployment * effectiveLength;
        double bladeScale = _pose.TryGetBodyFrame(out var frame) ? frame.Z.XYZ.Length() : 1;
        if (!double.IsFinite(bladeScale) || bladeScale <= 0) bladeScale = 1;
        Readout("Reach now", $"{SaberLimits.SliceSelectionReach(visibleLength * bladeScale, sliceReach):F2} m"
            + $" / {SaberLimits.SliceSelectionReach(effectiveLength * bladeScale, sliceReach):F2} m lit");

        Section("Sound and Light");
        changed |= DragFloatRow("Volume", "SoundVolume", ref volume, 0, 1, .01f, 2);
        ImGui.BeginDisabled(EnvironmentLightingPatch.UnavailableReason != null);
        try
        {
            changed |= CheckboxRow("More ground lights", "ExtendedEnvironmentLighting", ref extendedLighting,
                "Raises the game's limit of 8 lights on the ground to 16. Each saber uses two.");
        }
        finally { ImGui.EndDisabled(); }
        if (EnvironmentLightingPatch.UnavailableReason is { } reason) Hint(reason);

        if (!changed) return;
        _settings.BladeLength = length;
        _settings.SliceReachMultiplier = sliceReach;
        _settings.Volume = volume;
        _settings.ExtendedEnvironmentLighting = extendedLighting;
        _settings.Validate();
    }

    private void DrawClutterSliceSettings()
    {
        float fireSeconds = _settings.TreeCutFireSeconds;
        Section("Trees");
        if (!DragFloatRow("Cut fire", "TreeCutFireSeconds", ref fireSeconds, 0, 60, .1f, 1, " s",
                "How long cut tree ends burn. 0 turns it off.")) return;
        _settings.TreeCutFireSeconds = fireSeconds;
        _settings.Validate();
    }

    private void DrawCapeSettings()
    {
        int simulationLimit = _settings.CapeSimulationLimit;
        Section("Capes");
        if (!DragIntRow("Simulated capes", "CapeSimulationLimit", ref simulationLimit,
                SaberSettings.MinimumCapeSimulationLimit, SaberSettings.MaximumCapeSimulationLimit, .1f,
                tip: "The nearest capes within 25 m get cloth motion. 0 keeps capes still.")) return;
        _settings.CapeSimulationLimit = simulationLimit;
        _settings.Validate();
    }

    /// <summary>The Light or Dark effects every saber of that type shares (drawn in the kitten saber window).</summary>
    private void DrawSaberEffectsSettings(SaberType type)
    {
        string typeName = type == SaberType.Dark ? "Dark" : "Light";
        var effects = _settings.EffectsFor(type);
        float shimmerAmount = effects.ShimmerAmount, shimmerSpeed = effects.ShimmerSpeed;
        int arcCount = effects.ArcCount;
        float arcFrequency = effects.ArcFrequency, arcAmplitude = effects.ArcAmplitude;
        float arcBrightness = effects.ArcBrightness, arcWidth = effects.ArcWidth;
        int sparkCount = effects.SparkCount;
        float sparkFrequency = effects.SparkFrequency, sparkSize = effects.SparkSize;
        float sparkBrightness = effects.SparkBrightness, sparkLifetime = effects.SparkLifetime, sparkSpeed = effects.SparkSpeed;
        bool changed = false;

        Section(typeName + " Effects");
        Hint($"Shared by every {typeName} saber.");
        Gap();
        changed |= DragFloatRow("Shimmer", "ShimmerAmount", ref shimmerAmount, 0, 4, .01f, 2, "x");
        changed |= DragFloatRow("Shimmer speed", "ShimmerSpeed", ref shimmerSpeed, 0, 4, .01f, 2, "x");
        changed |= DragIntRow("Arcs", "ArcCount", ref arcCount, 0, SaberSettings.MaximumArcCount, .1f);
        changed |= DragFloatRow("Arc rate", "ArcFrequency", ref arcFrequency, .1f, SaberSettings.MaximumArcFrequency, .01f, 2, "x",
            "1x is one burst every two seconds.");
        changed |= DragFloatRow("Arc spread", "ArcAmplitude", ref arcAmplitude, 0, 3, .01f, 2, "x");
        changed |= DragFloatRow("Arc brightness", "ArcBrightness", ref arcBrightness, 0, SaberSettings.MaximumArcBrightness, .01f, 2, "x");
        changed |= DragFloatRow("Arc width", "ArcWidth", ref arcWidth, .25f, SaberSettings.MaximumArcWidth, .01f, 2, "x");
        if (type == SaberType.Dark)
        {
            changed |= DragIntRow("Sparks", "SparkCount", ref sparkCount, 0, SaberSettings.MaximumSparkCount, .1f,
                tip: "Welding sparks per burst.");
            changed |= DragFloatRow("Spark rate", "SparkFrequency", ref sparkFrequency, 0, SaberSettings.MaximumSparkFrequency, .1f, 1, " /s");
            changed |= DragFloatRow("Spark size", "SparkSize", ref sparkSize, .25f, 3, .01f, 2, "x");
            changed |= DragFloatRow("Spark brightness", "SparkBrightness", ref sparkBrightness, 0, 4, .01f, 2, "x");
            changed |= DragFloatRow("Spark lifetime", "SparkLifetime", ref sparkLifetime, .1f, .8f, .01f, 2, " s");
            changed |= DragFloatRow("Spark speed", "SparkSpeed", ref sparkSpeed, .25f, 3, .01f, 2, "x");
        }
        if (changed)
        {
            effects.ShimmerAmount = shimmerAmount; effects.ShimmerSpeed = shimmerSpeed;
            effects.ArcCount = arcCount; effects.ArcFrequency = arcFrequency;
            effects.ArcAmplitude = arcAmplitude; effects.ArcBrightness = arcBrightness;
            effects.ArcWidth = arcWidth;
            effects.SparkCount = sparkCount; effects.SparkFrequency = sparkFrequency; effects.SparkSize = sparkSize;
            effects.SparkBrightness = sparkBrightness; effects.SparkLifetime = sparkLifetime; effects.SparkSpeed = sparkSpeed;
            effects.Validate(type);
        }
        Gap();
        if (ConsoleButton($"Reset {typeName} effects", ButtonColumn(1))) effects.Reset(type);
    }

    private void DrawForceSettings()
    {
        float tolerance = _settings.ClutterPickTolerance;
        float bubbleLineLength = _settings.ForceBubbleLineLengthPercent;
        float maximumSpread = _settings.ForceMaximumSpread;
        float breakupGroan = _settings.ForceBreakupGroanPixels, breakupSplit = _settings.ForceBreakupSplitPixels;
        int captureLimit = _settings.ForceCaptureLimit, breakupPieceLimit = _settings.ForceBreakupPieceLimit;
        bool changed = false;

        Section("Capture", first: true);
        changed |= DragIntRow("Capture limit", "ForceCaptureLimit", ref captureLimit,
            ForceCaptureLimits.Minimum, ForceCaptureLimits.Maximum, tip: "Most objects one capture can hold.");
        changed |= DragFloatRow("Aim tolerance", "ClutterPickTolerance", ref tolerance, 0, .5f, .01f, 2, " m",
            "After a near miss, ground objects this close are still picked.");
        changed |= DragFloatRow("Bubble dashes", "ForceBubbleLineLengthPercent", ref bubbleLineLength, 0, 100, 1, 0, "%");

        Section("Spread and Breakup");
        changed |= DragFloatRow("Maximum spread", "ForceMaximumSpread", ref maximumSpread,
            ForceSpreadLimits.MinimumMaximum, ForceSpreadLimits.Maximum, .1f, 1, "x", "Caps how far Shift+wheel spreads a group.");
        changed |= DragFloatRow("Groan at", "ForceBreakupGroanPixels", ref breakupGroan, 1, 64, .1f, 1, " px",
            "Outward Shift+scroll before the creak.");
        changed |= DragFloatRow("Break at", "ForceBreakupSplitPixels", ref breakupSplit, 2, 128, .1f, 1, " px",
            "Outward Shift+scroll before vessels break apart.");
        changed |= DragIntRow("Debris limit", "ForceBreakupPieceLimit", ref breakupPieceLimit,
            ForceBreakupLimits.Minimum, ForceBreakupLimits.Maximum, tip: "Most new pieces one breakup makes.");

        if (!changed) return;
        _settings.ForceCaptureLimit = captureLimit;
        _settings.ForceBubbleLineLengthPercent = bubbleLineLength;
        _settings.ClutterPickTolerance = tolerance;
        _settings.ForceMaximumSpread = maximumSpread;
        _settings.ForceBreakupGroanPixels = breakupGroan;
        _settings.ForceBreakupSplitPixels = breakupSplit;
        _settings.ForceBreakupPieceLimit = breakupPieceLimit;
        _settings.Validate();
    }

    private void DrawControlPositionSettings()
    {
        Section("Layout", first: true);
        bool arrange = _arrangeHud;
        if (CheckboxRow("Arrange HUD", "ArrangeHud", ref arrange)) SetArrangeHud(arrange);
        Hint("Drag panel titles to move them; Done locks the layout.");
        if (!HudDetachmentAvailable) Hint("Detached panels need KSA multi-window support.");
        Gap();
        if (ConsoleButton("Reset HUD layout", ButtonColumn(1))) ResetHudPlacement();

        float forceX = _settings.ForceControlsOffsetX, forceY = _settings.ForceControlsOffsetY;
        float saberX = _settings.SaberControlsOffsetX, saberY = _settings.SaberControlsOffsetY;
        float kittenX = _settings.KittenListOffsetX, kittenY = _settings.KittenListOffsetY;
        bool changed = false;
        Section("Offsets");
        Hint("Fractions of the screen; positive moves right and down.");
        Gap();
        changed |= DragFloatRow("Furce X", "ForceControlsOffsetX", ref forceX, -1, 1, .01f, 2);
        changed |= DragFloatRow("Furce Y", "ForceControlsOffsetY", ref forceY, -1, 1, .01f, 2);
        changed |= DragFloatRow("Saber X", "SaberControlsOffsetX", ref saberX, -1, 1, .01f, 2);
        changed |= DragFloatRow("Saber Y", "SaberControlsOffsetY", ref saberY, -1, 1, .01f, 2);
        changed |= DragFloatRow("Kitten list X", "KittenListOffsetX", ref kittenX, -1, 1, .01f, 2);
        changed |= DragFloatRow("Kitten list Y", "KittenListOffsetY", ref kittenY, -1, 1, .01f, 2);
        if (changed)
        {
            _settings.ForceControlsOffsetX = forceX; _settings.ForceControlsOffsetY = forceY;
            _settings.SaberControlsOffsetX = saberX; _settings.SaberControlsOffsetY = saberY;
            _settings.KittenListOffsetX = kittenX; _settings.KittenListOffsetY = kittenY;
            _settings.Validate();
            foreach (var host in _hudHosts) host.Restore = true;
        }
        Gap();
        if (ConsoleButton("Reset offsets", ButtonColumn(1)))
        {
            _settings.ForceControlsOffsetX = _settings.ForceControlsOffsetY = 0;
            _settings.SaberControlsOffsetX = _settings.SaberControlsOffsetY = 0;
            _settings.KittenListOffsetX = _settings.KittenListOffsetY = 0;
            foreach (var host in _hudHosts) host.Restore = true;
        }
    }

    private void DrawSaberCharacterSettings()
    {
        float gripX = _settings.GripX, gripY = _settings.GripY, gripZ = _settings.GripZ;
        float aimX = _settings.AimX, aimY = _settings.AimY, aimZ = _settings.AimZ;
        float curl = _settings.FingerCurl, jumpComboInterval = _settings.JumpComboIntervalSeconds;
        bool spaceSomersaultEnabled = _settings.SpaceSomersaultEnabled;
        bool changed = false;

        Section("Grip", first: true);
        changed |= DragFloatRow("Grip X", "GripX", ref gripX, -40, 40, .1f, 1, " cm", "Offset from the chest.");
        changed |= DragFloatRow("Grip Y", "GripY", ref gripY, -40, 40, .1f, 1, " cm", "Offset from the chest.");
        changed |= DragFloatRow("Grip Z", "GripZ", ref gripZ, -40, 40, .1f, 1, " cm", "Offset from the chest.");
        changed |= DragFloatRow("Blade X", "AimX", ref aimX, -1, 1, .01f, 2, tip: "Blade direction in the kitten's frame.");
        changed |= DragFloatRow("Blade Y", "AimY", ref aimY, -1, 1, .01f, 2, tip: "Blade direction in the kitten's frame.");
        changed |= DragFloatRow("Blade Z", "AimZ", ref aimZ, -1, 1, .01f, 2, tip: "Blade direction in the kitten's frame.");
        changed |= DragFloatRow("Finger curl", "FingerCurl", ref curl, 0, .5f, .01f, 2, " rad");

        Section("Moves");
        changed |= DragFloatRow("Combo window", "JumpComboIntervalSeconds", ref jumpComboInterval, .1f, 1.5f, .01f, 2, " s",
            "Most time between jump presses for a somersault.");
        changed |= CheckboxRow("Space somersaults", "SpaceSomersaultEnabled", ref spaceSomersaultEnabled,
            "Space flips forward; arrow keys pick the direction. Off keeps the normal jump.");

        if (!changed) return;
        _settings.GripX = gripX; _settings.GripY = gripY; _settings.GripZ = gripZ;
        _settings.AimX = aimX; _settings.AimY = aimY; _settings.AimZ = aimZ;
        _settings.FingerCurl = curl; _settings.JumpComboIntervalSeconds = jumpComboInterval;
        _settings.SpaceSomersaultEnabled = spaceSomersaultEnabled;
        _settings.Validate();
    }

    private void DrawDiagnosticsSettings()
    {
        Section("Diagnostics", first: true);
        bool debugTimings = _settings.DebugTimingsEnabled;
        if (CheckboxRow("Timing stats", "DebugTimingsEnabled", ref debugTimings,
                "Collects slice, frame and worker timings and logs them. Adds overhead."))
            _settings.DebugTimingsEnabled = debugTimings;
        string diagnostics = $"Purr2D2 {typeof(SaberRuntime).Assembly.GetName().Version}; KSA {typeof(Vehicle).Assembly.GetName().Version}\n"
            + $"Equipped: {_blade.Equipped}; fresh pose: {_freshPoseThisTick}; pose age: {_pose.FreshnessFrames}\n"
            + $"Slice active: {SliceWorkActive}; parts sliced: {_targeting.SlicedParts}\n{_sliceStatus}\n";
        diagnostics += DebugTimings.Enabled ? _slicer.Diagnostics + "\n"
            + $"Manual contact: {_manualProbe.LastUpdateMilliseconds:F3} ms last / {_manualProbe.MaximumUpdateMilliseconds:F3} ms maximum; "
            + $"discovery {_manualProbe.DiscoveryUnits}, frames {_manualProbe.FrameReads}, primitives {_manualProbe.PrimitiveReads}, triangles {_manualProbe.TestedTriangles}; "
            + $"budget stops {_manualProbe.Saturations}, expired queries {_manualProbe.ExpiredQueries}"
            : "Timing stats are off.";
        diagnostics += $"\nMethods: vessel {_activeVesselDetector}, ground {_activeClutterDetector}, plane {_settings.EffectiveContactPlaneStrategy}"
            + $"\nQueued targets: {_vesselQueue?.Count ?? 0} vessel / {_clutterQueue?.Count ?? 0} ground; "
            + $"geometry workers configured {_clutterQueue?.WorkerCount ?? 0}; loader slots {(_vesselQueue?.LoadSlots ?? 0) + (_clutterQueue?.LoadSlots ?? 0)}; "
            + $"tracked memory {((_vesselQueue?.ChargedBytes ?? 0) + (_clutterQueue?.ChargedBytes ?? 0)) / (1024d * 1024d):F1} MiB"
            + $"\nCached vessel: {_manualProbe.CacheHits} hits, {_manualProbe.CacheFallbacks} cold fallbacks, {_manualProbe.CacheIncomplete} unfinished, {_manualProbe.CacheUnsupported} unsupported."
            + $"\nVessel contact: {_cosmeticVesselContacts} cosmetic spark events, {_confirmedVesselContacts} confirmed cutting contacts, "
            + $"{_admittedVesselCuts} cuts started, {_declinedVesselContacts} declined or invalidated."
            + $"\nLast cutting-contact outcome: {_lastVesselContactOutcome}";
        foreach (SliceDetectorKind kind in Enum.GetValues<SliceDetectorKind>())
            diagnostics += "\n" + SliceDetectionDiagnostics.Describe(kind);
        if (_clutterQueue?.Scheduler is Purr2D2.Slicing.SliceWorkerPool pool)
            diagnostics += $"\nGeometry workers active {pool.ActiveCount}/{pool.WorkerCount}, scheduled {pool.PendingCount}.";
        diagnostics += "\n" + SliceJobDiagnostics.Describe();
        Gap();
        float half = ButtonColumn(2);
        if (ConsoleButton("Copy report", half)) ImGui.SetClipboardText(diagnostics);
        ButtonGap();
        if (ConsoleButton("Reset counters", half))
        { SliceDetectionDiagnostics.Reset(); SliceJobDiagnostics.Reset(); ResetVesselContactDiagnostics(); }

        Section("Slice Replay");
        if (ConsoleButton("Capture next vessel hit", ButtonColumn(1))) ArmSliceReplayCapture();
        ConsoleWidgets.ItemTooltip("Saves the next confirmed hit's mesh and blade path as a SliceReplay fixture.");
        Gap();
        Hint(_sliceReplayCapture.Status);
        if (_sliceReplayCapture.OutputPath is { } replayPath) Hint(replayPath);

        Section("Report");
        Hint(diagnostics);
    }

    private static void ShowSaberTooltip(string text)
    {
        ImGui.BeginTooltip();
        ImGui.PushTextWrapPos(ImGui.GetFontSize() * 26);
        try { ImGui.TextWrapped(text); }
        finally
        {
            ImGui.PopTextWrapPos();
            ImGui.EndTooltip();
        }
    }
}
