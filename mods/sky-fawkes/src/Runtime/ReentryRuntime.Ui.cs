using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json.Nodes;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using SkyFawkes.Rendering;
using SkyFawkes.Settings;
using KSA;
using MeowSci.ModsMenu;
using MeowSci.Ui;

namespace SkyFawkes.Runtime;

internal sealed partial class ReentryRuntime
{
    /// <summary>The submenu's label in StarMap's Mods menu: Mods > Sky Fawkes.</summary>
    internal const string MenuLabel = "Sky Fawkes";

    private bool _windowVisible;
    private bool _diagnosticsOpen;
    private bool _advancedLookOpen;

    /// <summary>What the controlled vehicle saw this frame, for the diagnostics section. Plain values and references
    /// to existing strings only: filling it never allocates.</summary>
    private struct ControlledDiagnostics
    {
        public bool Valid;
        public bool Preview;
        public FlightStatus Status;
        public bool FromPhysics;
        public IParentBody? Body;
        public string? MixtureId;

        /// <summary>The body the gas was taken from in place of the vehicle's own (the gas-body diagnostic), or null.</summary>
        public string? GasBody;
        public string? GasSource;
        public string? GasFault;
        public double Altitude;
        public double Speed;
        public double Mach;
        public double Density;
        public bool Evaluated;
        public double HeatFlux;
        public double ShockTemperature;
        public double Brightness;
        public double WallTemperature;
        public double Standoff;
        public double ScrollRate;
        public double LightIntensity;
        public double LightFlickerDepth;
        public System.Numerics.Vector2 LightFactors;
        public double StreakContrast;
        public System.Numerics.Vector3 ShockColor;
        public System.Numerics.Vector3 WakeColor;
        public double TrailRadiance;
        public double BodyRadius;
        public double TrailLength;
        public double NoseRadius;
        public bool Submitted;
        public double SparkRate;
        public int Sparks;
        public double StreamerLength;
        public int Streamers;
        public CraftGas? Gas;
    }

    /// <summary>Frame-hook cost while "Debug timings" is on, ms.</summary>
    private struct FrameTimings
    {
        public double Last;
        public double Average;
        public double Peak;
        public double PeakLastSecond;
        public double WindowStart;

        public void Record(double milliseconds, double nowSeconds)
        {
            Last = milliseconds;
            Average = Average <= 0.0 ? milliseconds : Average + 0.05 * (milliseconds - Average);
            if (milliseconds > Peak) Peak = milliseconds;
            if (nowSeconds - WindowStart < 1.0) return;
            PeakLastSecond = Peak;
            Peak = 0.0;
            WindowStart = nowSeconds;
        }
    }

    /// <summary>
    /// What the hooks that run every frame cost while "Debug timings" is on, beyond the frame hook's time: the time
    /// of the render hooks (gather, compute, lights and every view's draw, added up over a frame) and the memory all of
    /// them allocate on the main thread. A frame is closed by the next frame hook.
    /// </summary>
    private struct HookCosts
    {
        /// <summary>Render hooks of the last whole frame, ms.</summary>
        public FrameTimings Render;

        /// <summary>Bytes the hooks allocated in the last whole frame.</summary>
        public long AllocatedLastFrame;

        /// <summary>The same, added up since the timings were switched on, and the frames it was added up over.</summary>
        public long AllocatedTotal;

        public long Frames;
        private long _renderTicks;
        private long _allocated;
        private bool _open;

        /// <summary>The memory this thread has allocated so far and the time now: what <see cref="Add"/> measures from.</summary>
        public static (long Ticks, long Bytes) Mark() => (Stopwatch.GetTimestamp(), GC.GetAllocatedBytesForCurrentThread());

        /// <summary>Closes the frame before, at the start of a frame hook.</summary>
        public void NextFrame(double nowSeconds)
        {
            if (_open)
            {
                Render.Record(_renderTicks * 1000.0 / Stopwatch.Frequency, nowSeconds);
                AllocatedLastFrame = _allocated;
                AllocatedTotal += _allocated;
                Frames++;
            }

            _open = true;
            _renderTicks = 0;
            _allocated = 0;
        }

        /// <summary>Adds one hook's cost since <paramref name="mark"/> to the frame.</summary>
        public void Add((long Ticks, long Bytes) mark, bool render)
        {
            _allocated += GC.GetAllocatedBytesForCurrentThread() - mark.Bytes;
            if (render) _renderTicks += Stopwatch.GetTimestamp() - mark.Ticks;
        }
    }

    private void BeginDiagnostics(Vehicle vehicle, FlightStatus status, in FlightSample sample, bool preview)
    {
        _diagnostics = default;
        _diagnostics.Valid = true;
        _diagnostics.Preview = preview;
        _diagnostics.Status = status;
        _diagnostics.FromPhysics = sample.FromPhysics;
        _diagnostics.Body = sample.Body;
        _diagnostics.Altitude = sample.Altitude;
        _diagnostics.Speed = sample.AirSpeed;
        if (status != FlightStatus.NoAtmosphere)
        {
            _diagnostics.Density = sample.Stream.Density;
            _diagnostics.Mach = sample.Stream.SpeedOfSound > 0.0 ? sample.AirSpeed / sample.Stream.SpeedOfSound : 0.0;
        }
    }

    private void EndDiagnostics(VehicleEffect effect)
    {
        _diagnostics.WallTemperature = effect.WallTemperature;
        _diagnostics.Gas = effect.Gas;
    }

    // ------------------------------------------------------------------ menu (shared/ModsMenu)

    /// <summary>
    /// The entries of Mods > Sky Fawkes: Enabled, Settings. StarMap's menu service can only add a plain item to its
    /// Mods menu (no submenu, no check mark), so shared/ModsMenu draws the submenu from a postfix on
    /// <c>Program.DrawProgramMenusHook()</c> inside StarMap's Mods menu (and keeps an auto-hiding menu bar in use while
    /// it is open). <c>skyfawkes.state</c> reports its <c>ModsMenu.Installed</c> / <c>LastFrameBarShown</c> /
    /// <c>LastFrameOpen</c>: nothing else can tell a hidden menu bar from a missing hook.
    /// </summary>
    internal void DrawMenuEntries()
    {
        if (_disposed) return;
        if (ImGui.MenuItem("Enabled", default(ImString), _settings.Enabled, _ready)) SetEnabled(!_settings.Enabled);
        if (ImGui.MenuItem("Settings", default(ImString), _windowVisible)) _windowVisible = !_windowVisible;
    }

    private void SetEnabled(bool enabled)
    {
        _settings.Enabled = enabled;
        if (!enabled) _settings.PreviewEnabled = false;
    }

    // ------------------------------------------------------------------ settings window ([StarMapAfterGui])

    /// <summary>The settings window's ImGui id: its ImGui name is "##" + this.</summary>
    internal const string WindowId = "SkyFawkes.Settings";
    private const string Signature = "MSC-SFX";

    /// <summary>The window's tabs, in order (skyfawkes.settings tab takes these names, case-insensitive).</summary>
    internal static readonly string[] TabNames = ["EFFECT", "LOOK", "GAS", "PREVIEW", "STATUS"];
    private static readonly string[] TabKeys = ["tab0", "tab1", "tab2", "tab3", "tab4"];
    private static readonly string[] QualityNames = ["Low", "Medium", "High"];
    private static readonly string[] FlowNames = ["Along velocity", "Tail first", "Nose first", "Belly first"];

    private static readonly string[] SliceNames = ["Off", "Temperature", "Afterglow"];

    private int _tab;

    /// <summary>Fits the window's height to the open tab when it opens and when the tab changes.</summary>
    private readonly ConsoleWindowFit _fit = new();
    private int _fittedTab = -1;

    /// <summary>The centre of each control the window drew last frame, in pixels from the game window's top-left
    /// (what ui.pointer takes): skyfawkes.state settingsUi. Only the open tab's controls are there.</summary>
    private readonly Dictionary<string, float2> _settingsUi = new(StringComparer.Ordinal);

    internal void DrawUi()
    {
        // StarMap calls this once a frame after the game has drawn its interface, the menu bar included.
        ModsMenu.EndFrame();
        if (!_windowVisible) _fittedTab = -1; // refit when it opens again
        if (_disposed || !_windowVisible || !Program.DrawUI) return;
        try
        {
            DrawSettingsWindow();
        }
        catch (Exception error)
        {
            RuntimeLog.ReportOnce("Settings window", error);
        }
    }

    /// <summary>
    /// The settings window in the game's console style (MSC-SFX): EFFECT (switches, quality, the four look values and
    /// Reset All), LOOK (the advanced look), GAS (what is solved, and how finely), PREVIEW and STATUS tabs over a
    /// scrolling body; faults and save errors in the footer.
    /// </summary>
    private void DrawSettingsWindow()
    {
        ConsoleUi.PlaceFirstUse(0.03f, 0.08f, new float2(0f, 0f));
        if (_fittedTab != _tab) { _fit.Request(); _fittedTab = _tab; }
        var (size, sizeCond) = _fit.Next(ConsoleUi.InitialSize(30f, 40f));
        bool open = _windowVisible;
        if (!ConsoleStyle.BeginWindow(WindowId, "SKY FAWKES", Signature, ref open, size,
                ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoScrollWithMouse, sizeCond))
        {
            if (!open) _windowVisible = false;
            return; // it has already ended the window
        }

        try
        {
            _fit.MeasureWindow();
            _settingsUi.Clear();
            var close = ConsoleUi.CloseButton();
            Track("close", close.Min, close.Max);
            ConsoleStyle.BeginBody("sky-fawkes-body");
            ConsoleStyle.PushWidgetStyle();
            try
            {
                var tabsMin = ImGui.GetCursorScreenPos();
                float each = ConsoleStyle.ContentAvailWidth() / TabNames.Length;
                int picked = ConsoleWidgets.Segmented("sky-fawkes-tabs", TabNames, _tab);
                if (picked >= 0) _tab = picked;
                for (int i = 0; i < TabNames.Length; ++i)
                    Track(TabKeys[i], tabsMin + new float2(each * i, 0f), tabsMin + new float2(each * (i + 1), ConsoleStyle.FrameHeightPx));
                ConsoleUi.Gap();
                ConsoleUi.Gap();
                switch (_tab)
                {
                    case 1: DrawAdvancedLook(); break;
                    case 2: DrawGasSettings(); break;
                    case 3: DrawPreviewSettings(); break;
                    case 4: DrawDiagnostics(); break;
                    default: DrawEffectSettings(); break;
                }

                _fit.MeasureBody();
            }
            finally
            {
                ConsoleStyle.PopWidgetStyle();
                ConsoleStyle.EndBody();
            }

            ConsoleStyle.BeginFooter();
            if (_fault is not null) ConsoleStyle.FooterWarning("Effect stopped: see Status");
            else if (_renderer.Failed) ConsoleStyle.FooterWarning("Rendering stopped: see Status");
            else if (_autosaver.LastError is not null) ConsoleStyle.FooterWarning("Could not save settings");
            else if (_settings.PreviewEnabled) ConsoleStyle.FooterStatus("Preview on", pending: true);
            else ConsoleStyle.FooterStatus("Settings save automatically", pending: false);
            ConsoleStyle.EndFooter();
        }
        finally
        {
            ConsoleStyle.EndWindow();
        }

        _advancedLookOpen = _tab == 1;
        _diagnosticsOpen = _tab == 4;
        if (!open) _windowVisible = false;
    }

    private void DrawEffectSettings()
    {
        ConsoleUi.Section("Effect", first: true);
        bool enabled = _settings.Enabled;
        if (ConsoleUi.CheckboxRow("Plasma", "sky-fawkes-enabled", ref enabled,
                "Re-entry plasma on vehicles flying through an atmosphere.")) SetEnabled(enabled);
        TrackLast("Enabled");
        bool castLight = _settings.CastLight;
        if (ConsoleUi.CheckboxRow("Cast Light", "sky-fawkes-cast-light", ref castLight,
                "Lets the plasma light up the vehicle and its surroundings."))
        {
            _settings.CastLight = castLight;
            _settings.Validate();
        }
        TrackLast("CastLight");
        int quality = (int)_settings.Quality;
        if (ConsoleUi.ComboRow("Quality", "sky-fawkes-quality", QualityNames, ref quality,
                "How finely the gas is solved and drawn."))
        {
            _settings.Quality = (PlasmaQuality)quality;
            _settings.Validate();
        }
        TrackLast("Quality");

        ConsoleUi.Section("Look");
        float intensity = _settings.Intensity, trail = _settings.TrailLength;
        float hullGlow = _settings.HullGlow, debris = _settings.Debris;
        bool changed = LookRow("Intensity", "Intensity", ref intensity, SkyFawkesSettings.MaxIntensity,
            "Brightness of the plasma.");
        changed |= LookRow("Trail Length", "TrailLength", ref trail, SkyFawkesSettings.MaxTrailLength,
            "How far the glow runs behind the vehicle.");
        changed |= LookRow("Hull Glow", "HullGlow", ref hullGlow, SkyFawkesSettings.MaxHullGlow,
            "Glow of the heated hull. 0 turns it off.");
        changed |= LookRow("Sparks", "Debris", ref debris, SkyFawkesSettings.MaxDebris,
            "Bits breaking off hot surfaces. 0 turns them off; above 1 cooler places shed too.");
        if (changed)
        {
            _settings.Intensity = intensity;
            _settings.TrailLength = trail;
            _settings.HullGlow = hullGlow;
            _settings.Debris = debris;
            _settings.Validate();
        }

        ConsoleUi.Gap();
        ConsoleUi.Gap();
        if (ConsoleUi.Button("Reset All Settings", ConsoleUi.FullWidth, id: "sky-fawkes-reset")) ResetSettings();
        TrackLast("Reset");
        ConsoleWidgets.ItemTooltip("Every Sky Fawkes setting back to its default. Saved automatically.");
    }

    /// <summary>The advanced look (DESIGN 5.3). Each is 1 for the calibrated look.</summary>
    private void DrawAdvancedLook()
    {
        float saturation = _settings.Saturation, shock = _settings.ShockBrightness;
        float streakiness = _settings.Streakiness, flowSpeed = _settings.FlowSpeed;
        float trail = _settings.TrailBrightness, light = _settings.LightStrength;
        float streamerBrightness = _settings.StreamerBrightness, streamerLength = _settings.StreamerLength;
        float streamerCount = _settings.StreamerCount, streamerWidth = _settings.StreamerWidth, streamerTaper = _settings.StreamerTaper;
        float streamerVariation = _settings.StreamerVariation, plumeGlow = _settings.PlumeGlow;
        float sparkBrightness = _settings.SparkBrightness, sparkLength = _settings.SparkLength, sparkSize = _settings.SparkSize;
        float frontOpacity = _settings.FrontOpacity, trailOpacity = _settings.TrailOpacity;
        float farGlow = _settings.FarGlow, farStart = _settings.FarStart;

        ConsoleUi.Section("Glow", first: true);
        bool changed = LookRow("Front", "ShockBrightness", ref shock, SkyFawkesSettings.MaxShockBrightness,
            "Brightness of the hot layer on the hull.");
        changed |= LookRow("Trail", "TrailBrightness", ref trail, SkyFawkesSettings.MaxTrailBrightness,
            "Brightness of the gas behind the vehicle.");
        changed |= LookRow("Saturation", "Saturation", ref saturation, SkyFawkesSettings.MaxSaturation,
            "0 is white, 1 the gas's own colour.");
        changed |= LookRow("Light", "LightStrength", ref light, SkyFawkesSettings.MaxLightStrength,
            "How strongly the plasma lights its surroundings.");

        ConsoleUi.Section("Opacity");
        changed |= LookRow("Front", "FrontOpacity", ref frontOpacity, SkyFawkesSettings.MaxOpacity,
            "How much the hot layer hides what is behind it.");
        changed |= LookRow("Trail", "TrailOpacity", ref trailOpacity, SkyFawkesSettings.MaxOpacity,
            "How much the trail and streamers hide what is behind them.");

        ConsoleUi.Section("Distance");
        changed |= LookRow("Boost", "FarGlow", ref farGlow, SkyFawkesSettings.MaxFarGlow,
            "Brighter when far away. 0 turns it off.");
        changed |= RangeRow("Start", "FarStart", ref farStart, SkyFawkesSettings.MinFarStart, SkyFawkesSettings.MaxFarStart,
            "Where it begins, in sizes of the vehicle.");

        ConsoleUi.Section("Motion");
        changed |= LookRow("Speed", "FlowSpeed", ref flowSpeed, SkyFawkesSettings.MaxFlowSpeed, "Pace of everything that moves. 0 stops it.");
        changed |= LookRow("Streaks", "Streakiness", ref streakiness, SkyFawkesSettings.MaxStreakiness,
            "0 is an even glow, 2 fully streaked.");

        ConsoleUi.Section("Streamers");
        changed |= LookRow("Brightness", "StreamerBrightness", ref streamerBrightness, SkyFawkesSettings.MaxStreamerBrightness,
            "0 turns them off.");
        changed |= LookRow("Length", "StreamerLength", ref streamerLength, SkyFawkesSettings.MaxStreamerLength,
            "How far back the longest run.");
        changed |= RangeRow("Amount", "StreamerCount", ref streamerCount, SkyFawkesSettings.MinStreamerCount, SkyFawkesSettings.MaxStreamerCount,
            "How many there are. Fewer are thicker.");
        changed |= RangeRow("Width", "StreamerWidth", ref streamerWidth, SkyFawkesSettings.MinStreamerWidth, SkyFawkesSettings.MaxStreamerWidth,
            "How thick they leave the hull.");
        changed |= LookRow("Taper", "StreamerTaper", ref streamerTaper, SkyFawkesSettings.MaxStreamerTaper,
            "How much they narrow on their way back. 0 keeps their width.");
        changed |= LookRow("Variation", "StreamerVariation", ref streamerVariation, SkyFawkesSettings.MaxStreamerVariation,
            "0 is even all round, 3 wild.");
        changed |= LookRow("Plume Glow", "PlumeGlow", ref plumeGlow, SkyFawkesSettings.MaxPlumeGlow,
            "Soft glow between the streamers. 0 turns it off.");

        ConsoleUi.Section("Sparks");
        changed |= LookRow("Brightness", "SparkBrightness", ref sparkBrightness, SkyFawkesSettings.MaxSparkBrightness,
            "0 turns them off.");
        changed |= LookRow("Length", "SparkLength", ref sparkLength, SkyFawkesSettings.MaxSparkLength, "Length of their tails.");
        changed |= LookRow("Size", "SparkSize", ref sparkSize, SkyFawkesSettings.MaxSparkSize, "Width of their heads.");

        if (changed)
        {
            _settings.Saturation = saturation;
            _settings.ShockBrightness = shock;
            _settings.TrailBrightness = trail;
            _settings.LightStrength = light;
            _settings.FlowSpeed = flowSpeed;
            _settings.Streakiness = streakiness;
            _settings.StreamerBrightness = streamerBrightness;
            _settings.StreamerLength = streamerLength;
            _settings.StreamerCount = streamerCount;
            _settings.StreamerWidth = streamerWidth;
            _settings.StreamerTaper = streamerTaper;
            _settings.StreamerVariation = streamerVariation;
            _settings.PlumeGlow = plumeGlow;
            _settings.SparkBrightness = sparkBrightness;
            _settings.SparkLength = sparkLength;
            _settings.SparkSize = sparkSize;
            _settings.FrontOpacity = frontOpacity;
            _settings.TrailOpacity = trailOpacity;
            _settings.FarGlow = farGlow;
            _settings.FarStart = farStart;
            _settings.Validate();
        }

        ConsoleUi.Gap();
        ConsoleUi.Gap();
        bool calibrated = _settings.AdvancedLookIsDefault;
        if (calibrated) ImGui.BeginDisabled();
        if (ConsoleUi.Button("Reset Look", ConsoleUi.FullWidth, id: "sky-fawkes-reset-look") && !calibrated)
            _settings.ResetAdvancedLook();
        TrackLast("ResetAdvancedLook");
        if (calibrated) ImGui.EndDisabled();
        ConsoleWidgets.ItemTooltip("This tab back to the calibrated look. The EFFECT tab stays as it is.");
    }

    /// <summary>The solver: how fine, how fast, and ways to look at it.</summary>
    private void DrawGasSettings()
    {
        float detail = _settings.Detail, speed = _settings.SolverSpeed;
        ConsoleUi.Section("Solver", first: true);
        bool changed = RangeRow("Detail", "Detail", ref detail, SkyFawkesSettings.MinDetail, SkyFawkesSettings.MaxDetail,
            "Cells for a vehicle's size on the screen, up to the quality's most.");
        changed |= RangeRow("Speed", "SolverSpeed", ref speed, SkyFawkesSettings.MinSolverSpeed, SkyFawkesSettings.MaxSolverSpeed,
            "How fast the gas follows a turn.");
        bool always = _settings.AlwaysSolve;
        changed |= ConsoleUi.CheckboxRow("Never Rest", "sky-fawkes-always", ref always, "Solves settled gas as well. Not saved.");
        TrackLast("AlwaysSolve");
        bool fine = _settings.FineGlow;
        changed |= ConsoleUi.CheckboxRow("Fine Glow", "sky-fawkes-fine-glow", ref fine, "Draws the soft glow finer up close, for more GPU time. Not saved.");
        TrackLast("FineGlow");
        int slice = _settings.SliceView;
        changed |= ConsoleUi.ComboRow("Slice", "sky-fawkes-slice", SliceNames, ref slice, "A cut through the gas in place of the plasma. Not saved.");
        TrackLast("SliceView");
        if (changed)
        {
            _settings.Detail = detail;
            _settings.SolverSpeed = speed;
            _settings.AlwaysSolve = always;
            _settings.FineGlow = fine;
            _settings.SliceView = slice;
            _settings.Validate();
        }

        ConsoleUi.Section("Now");
        ConsoleUi.Readout("Vehicles", $"{_renderer.Gases.Count}");
        ConsoleUi.Readout("Memory", $"{_renderer.Megabytes:F0} MB");
        ConsoleUi.Readout("Solver Steps", $"{_renderer.Last.Steps} a frame");
        if (_diagnostics.Gas is { Box: { } box } gas)
        {
            ConsoleUi.Readout("Box", $"{box.Cells} x {box.Cells} x {2 * box.Cells}", "Of the controlled vehicle.");
            ConsoleUi.Readout("Gas", gas.Clock.Settled ? "settled" : $"{gas.Clock.Remaining:F0} steps to go");
        }

        ConsoleUi.Gap();
        ConsoleUi.Gap();
        if (ConsoleUi.Button("Restart Gas", ConsoleUi.FullWidth, id: "sky-fawkes-restart-gas")) _renderer.RestartGas();
        TrackLast("RestartGas");
        ConsoleWidgets.ItemTooltip("Starts over from undisturbed air.");
    }

    private void DrawPreviewSettings()
    {
        ConsoleUi.Section("Preview", first: true);
        bool preview = _settings.PreviewEnabled;
        float speed = _settings.PreviewSpeedKms;
        float density = _settings.PreviewDensity;
        int flow = (int)_settings.PreviewFlow;
        if (!_settings.Enabled) ImGui.BeginDisabled();
        bool changed = ConsoleUi.CheckboxRow("Preview", "sky-fawkes-preview", ref preview,
            "The controlled vehicle as if it were entering at this speed and density. Not saved.");
        TrackLast("Preview");
        if (!_settings.Enabled) ImGui.EndDisabled();

        changed |= ConsoleUi.DragFloatRow("Speed", "sky-fawkes-preview-speed", ref speed,
            SkyFawkesSettings.MinPreviewSpeedKms, SkyFawkesSettings.MaxPreviewSpeedKms,
            (SkyFawkesSettings.MaxPreviewSpeedKms - SkyFawkesSettings.MinPreviewSpeedKms) / 500f, "%.1f",
            speed.ToString("0.0", CultureInfo.InvariantCulture) + " km/s",
            "LEO return about 7.8, lunar return about 11, Galileo at Jupiter about 47.", ImGuiSliderFlags.Logarithmic);
        TrackLast("PreviewSpeed");
        changed |= ConsoleUi.DragFloatRow("Air Density", "sky-fawkes-preview-density", ref density,
            SkyFawkesSettings.MinPreviewDensity, SkyFawkesSettings.MaxPreviewDensity,
            (SkyFawkesSettings.MaxPreviewDensity - SkyFawkesSettings.MinPreviewDensity) / 500f, "%.2e",
            density.ToString("0.00e+0", CultureInfo.InvariantCulture) + " kg/m^3",
            "Earth: about 1e-6 at 100 km, 1e-4 at 65 km, 1.2 at sea level.", ImGuiSliderFlags.Logarithmic);
        TrackLast("PreviewDensity");
        changed |= ConsoleUi.ComboRow("Direction", "sky-fawkes-preview-flow", FlowNames, ref flow,
            "Where the air comes from: +X is the nose, +Z the belly. Along velocity is nose first below 5 m/s.");
        TrackLast("PreviewFlow");

        if (changed)
        {
            _settings.PreviewEnabled = preview && _settings.Enabled;
            _settings.PreviewSpeedKms = speed;
            _settings.PreviewDensity = density;
            _settings.PreviewFlow = (PreviewFlow)flow;
            _settings.Validate();
        }

        if (!_settings.Enabled)
        {
            ConsoleUi.Gap();
            ConsoleUi.Hint("Turn the plasma on (EFFECT) to preview it.");
        }
    }

    private void DrawDiagnostics()
    {
        if (_fault is not null) ConsoleUi.Error(_fault);
        if (_renderer.Failed) ConsoleUi.Error("Rendering stopped: " + (_renderer.LastError ?? "unknown error"));
        if (_autosaver.LastError is { } saveError) ConsoleUi.Error("Could not save settings: " + saveError);

        ConsoleUi.Section("Gas", first: _fault is null && !_renderer.Failed && _autosaver.LastError is null);
        DrawGasBody();

        ConsoleUi.Section("Controlled Vehicle");
        ref readonly ControlledDiagnostics d = ref _diagnostics;
        if (!d.Valid)
        {
            ConsoleUi.Hint("No controlled vehicle in view.");
        }
        else
        {
            ConsoleUi.Readout("Body", d.Body?.Id ?? "none");
            ConsoleUi.Readout("Atmosphere", d.MixtureId ?? (d.Status == FlightStatus.NoAtmosphere ? "none here" : "not modelled"));
            ConsoleUi.Readout("State", d.Preview ? "preview" : d.Status == FlightStatus.InAtmosphere ? "free flight in air"
                : d.Status == FlightStatus.GroundContact ? "touching the ground" : "outside the atmosphere");
            ConsoleUi.Readout("Altitude", $"{d.Altitude / 1000.0:F2} km");
            ConsoleUi.Readout("Speed", $"{d.Speed:F0} m/s (Mach {d.Mach:F2})");
            ConsoleUi.Readout("Density", $"{d.Density:G3} kg/m^3", d.FromPhysics ? "From the flight solver." : "From the atmosphere model.");
            if (d.Evaluated)
            {
                ConsoleUi.Readout("Heating", $"{d.HeatFlux * 1e-4:F1} W/cm^2", "Stagnation-point convective heating.");
                ConsoleUi.Readout("Shock Temperature", $"{d.ShockTemperature:F0} K");
                ConsoleUi.Readout("Brightness B", $"{d.Brightness:F3}");
                ConsoleUi.Readout("Standoff", $"{d.Standoff:G3} m", "Physical distance of the shock from the hull.");
                ConsoleUi.Readout("Nose Radius", $"{d.NoseRadius:F2} m");
                ConsoleUi.Readout("Drawn", d.Submitted ? "yes" : "no (too faint)");
                ConsoleUi.Readout("Trail", $"{d.TrailLength:F0} m, streamers {d.StreamerLength:F0} m");
                ConsoleUi.Readout("Sparks", $"rate {d.SparkRate:F2}, at most {d.Sparks}");
            }

            ConsoleUi.Readout("Wall Temperature", $"{d.WallTemperature:F0} K");
            ConsoleUi.Readout("Shock Gas", d.GasSource ?? "-", d.GasFault);
        }

        ConsoleUi.Section("Renderer");
        ConsoleUi.Readout("Vehicles Tracked", $"{_effects.Count} ({_submittedThisFrame} glowing)");
        ConsoleUi.Readout("Marched", $"{_renderer.Last.Marched} over all views");
        string? lastError = _renderer.LastError ?? RuntimeLog.LastError;
        ConsoleUi.Readout("Last Error", lastError is null ? "none" : "see below");
        if (lastError is not null) ConsoleUi.Error(lastError);

        ConsoleUi.Section("Timings");
        bool timings = _settings.DebugTimings;
        if (ConsoleUi.CheckboxRow("Debug Timings", "sky-fawkes-timings", ref timings,
                "Measures the mod's hooks and what they allocate."))
        {
            _settings.DebugTimings = timings;
            _timings = default;
            _hookCosts = default;
        }
        TrackLast("DebugTimings");
        if (_settings.DebugTimings)
        {
            ConsoleUi.Readout("Frame Hook", $"{_timings.Last:F3} / {_timings.Average:F3} / {_timings.PeakLastSecond:F3} ms",
                "Last, average, and peak over the last second.");
            ConsoleUi.Readout("Render Hooks", $"{_hookCosts.Render.Last:F3} / {_hookCosts.Render.Average:F3} / {_hookCosts.Render.PeakLastSecond:F3} ms",
                "Last, average, and peak over the last second.");
            ConsoleUi.Readout("Allocated", $"{_hookCosts.AllocatedLastFrame} B last frame",
                $"{_hookCosts.AllocatedTotal} bytes over {_hookCosts.Frames} frames.");
        }

        ConsoleUi.Gap();
        ConsoleUi.Gap();
        if (ConsoleUi.Button("Copy Diagnostics", ConsoleUi.FullWidth, id: "sky-fawkes-copy"))
            ImGui.SetClipboardText(DiagnosticsText());
        TrackLast("CopyDiagnostics");
    }

    /// <summary>The gas-body diagnostic: which body's atmosphere every effect takes its gas from. Session only.</summary>
    private void DrawGasBody()
    {
        string? chosen = _settings.GasBody;
        ConsoleWidgets.BeginRow("Gas From");
        bool open = ConsoleUi.BeginCombo("sky-fawkes-gas", chosen ?? OwnGasLabel);
        TrackLast("GasFrom");
        if (open)
        {
            if (ImGui.Selectable(OwnGasLabel, chosen is null)) SetGasBody(null);
            Track("gasOwn", ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            foreach (string id in GasBodies())
            {
                if (ImGui.Selectable(id, id == chosen)) SetGasBody(id);
                Track("gas" + id, ImGui.GetItemRectMin(), ImGui.GetItemRectMax());
            }

            ConsoleUi.EndCombo();
        }

        ConsoleUi.RowTip("Every effect takes its gas (composition, colour, heating) from this body's atmosphere; speed, density and temperature stay the vehicle's own. Not saved.");
        ConsoleWidgets.EndRow();
        if (_settings.GasBody is not null && _gasBodyFault is not null)
        {
            ConsoleUi.Gap();
            ConsoleUi.Warning("Gas from: " + _gasBodyFault);
        }
    }

    private const string OwnGasLabel = "Each vehicle's own";

    private void SetGasBody(string? id)
    {
        _settings.GasBody = id;
        _settings.Validate();
    }

    /// <summary>A look multiplier from 0 to <paramref name="max"/> (0.01 a pixel), dragged or typed.</summary>
    private bool LookRow(string label, string key, ref float value, float max, string tip) =>
        RangeRow(label, key, ref value, 0f, max, tip);

    /// <summary>A look value from <paramref name="min"/> to <paramref name="max"/> in a console well: 0.01 a pixel
    /// (0 to 10 over a thousand pixels), double-click or Ctrl+click to type.</summary>
    private bool RangeRow(string label, string key, ref float value, float min, float max, string tip)
    {
        bool changed = ConsoleUi.DragFloatRow(label, "sky-fawkes-" + key, ref value, min, max, LookDragSpeed, "%.2f",
            value.ToString("0.00", CultureInfo.InvariantCulture), tip);
        TrackLast(key);
        // Points 50 and 100 pixels right of the value's centre: a drag of 0.5 and 1.0 (scenario settings-fields).
        _settingsUi[key + "Drag50"] = _settingsUi[key] + new float2(50f, 0f);
        _settingsUi[key + "Drag100"] = _settingsUi[key] + new float2(100f, 0f);
        return changed;
    }

    /// <summary>Change of a look multiplier per pixel dragged: 0 to 10 over a thousand pixels.</summary>
    private const float LookDragSpeed = 0.01f;

    private void TrackLast(string key)
    {
        var (min, max) = ConsoleUi.LastControl;
        Track(key, min, max);
    }

    private void Track(string key, float2 min, float2 max) =>
        _settingsUi[key] = (min + max) * 0.5f - ImGui.GetMainViewport().Pos;

    /// <summary>skyfawkes.state settingsUi: the open tab and the centre of each control it drew last frame.</summary>
    internal JsonObject SettingsUiJson()
    {
        var items = new JsonObject();
        foreach ((string key, float2 point) in _settingsUi.OrderBy(kv => kv.Key, StringComparer.Ordinal))
            items[key] = new JsonObject { ["x"] = MathF.Round(point.X), ["y"] = MathF.Round(point.Y) };
        return new JsonObject { ["tab"] = TabNames[_tab], ["items"] = items };
    }

    /// <summary>skyfawkes.settings tab: opens the named tab.</summary>
    internal void SelectTab(string name)
    {
        int index = Array.FindIndex(TabNames, t => string.Equals(t, name, StringComparison.OrdinalIgnoreCase));
        if (index < 0) throw new ArgumentException($"tab must be one of {string.Join(", ", TabNames)}.");
        _tab = index;
    }

    private void ResetSettings()
    {
        _settings.ResetToDefaults();
        _settings.PreviewEnabled = false;
        _settings.Validate();
        _timings = default;
        _hookCosts = default;
    }

    /// <summary>Plain-text diagnostics for the clipboard (allocates; only on request).</summary>
    private string DiagnosticsText()
    {
        CultureInfo c = CultureInfo.InvariantCulture;
        ref readonly ControlledDiagnostics d = ref _diagnostics;
        var text = new StringBuilder(1024);
        text.Append(c, $"Sky Fawkes {typeof(ReentryRuntime).Assembly.GetName().Version}; KSA {typeof(Vehicle).Assembly.GetName().Version}\n");
        text.Append(c, $"Settings: {SettingsFile.Serialize(_settings).ReplaceLineEndings(" ")}\n");
        if (d.Valid)
        {
            text.Append(c, $"Body {d.Body?.Id ?? "none"}, atmosphere {d.MixtureId ?? "none"}{(d.GasBody is null ? "" : " (gas from " + d.GasBody + ")")}, state {d.Status}{(d.Preview ? " (preview)" : "")}, ")
                .Append(c, $"values from {(d.FromPhysics ? "flight solver" : "atmosphere model")}\n");
            text.Append(c, $"Altitude {d.Altitude:F0} m, speed {d.Speed:F1} m/s, Mach {d.Mach:F3}, density {d.Density:G4} kg/m^3\n");
            if (d.Evaluated)
            {
                text.Append(c, $"Heating {d.HeatFlux * 1e-4:F2} W/cm^2, shock {d.ShockTemperature:F0} K, B {d.Brightness:F4}, ")
                    .Append(c, $"standoff {d.Standoff:G4} m, nose radius {d.NoseRadius:F3} m, trail {d.TrailLength:F0} m, ")
                    .Append(c, $"drawn {(d.Submitted ? "yes" : "no")}, ")
                    .Append(c, $"spark rate {d.SparkRate:F3}, {d.Sparks} sparks\n");
            }

            text.Append(c, $"Wall {d.WallTemperature:F0} K; shock gas: {d.GasSource ?? "-"}{(d.GasFault is null ? "" : " (" + d.GasFault + ")")}\n");
            if (d.Gas is { Box: { } box } gas)
                text.Append(c, $"Box {box.Cells} cells across of {gas.Placement.CellSize:F3} m, {gas.StepsMade} steps made, {gas.Clock.Remaining:F0} to go, {gas.Pixels:F0} px\n");
        }
        else
        {
            text.Append("No controlled vehicle in view.\n");
        }

        text.Append(c, $"Vehicles tracked {_effects.Count}, glowing {_submittedThisFrame}, with gas {_renderer.Gases.Count} ({_renderer.Megabytes:F0} MB); ")
            .Append(c, $"last frame {_renderer.Last.Solved} solved, {_renderer.Last.Steps} steps, {_renderer.Last.Marched} marched; ")
            .Append(c, $"atmospheres cached {_atmospheres.Count}\n");
        if (_settings.DebugTimings)
        {
            text.Append(c, $"Frame hook {_timings.Last:F3} ms last, {_timings.Average:F3} ms average, {_timings.PeakLastSecond:F3} ms peak\n")
                .Append(c, $"Render hooks {_hookCosts.Render.Last:F3} ms last, {_hookCosts.Render.Average:F3} ms average, {_hookCosts.Render.PeakLastSecond:F3} ms peak; ")
                .Append(c, $"hooks allocated {_hookCosts.AllocatedLastFrame} bytes last frame, {_hookCosts.AllocatedTotal} over {_hookCosts.Frames} frames\n");
        }
        text.Append("Renderer: ").Append(_renderer.Failed ? "failed" : "ok").Append(", last error: ").Append(_renderer.LastError ?? "none").Append('\n');
        text.Append("Last error: ").Append(RuntimeLog.LastError ?? "none").Append('\n');
        if (_fault is not null) text.Append(_fault).Append('\n');
        return text.ToString();
    }
}
