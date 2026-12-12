using System.Numerics;
using System.Text.Json;
using System.Text.Json.Nodes;
using Brutal.ImGuiApi;
using Brutal.ImGuiApi.Internal;
using Brutal.Numerics;
using KSA;
using MeowSci.ModsMenu;

namespace WobblyWindows.Runtime;

// What the in-game test harness can read and drive (AgentCommands.cs). Everything here runs on the main thread at the
// harness's simulation point, before the frame's ImGui.NewFrame: it reads what the last frame recorded and queues
// changes that the next frame applies through the same code as the menu and the settings window. Nothing here runs
// on the per-frame path except the plain counters it reads.
internal unsafe sealed partial class WobbleRuntime
{
    private long _framesProcessed, _framesPublished, _framesWobbling, _framesIdentity, _framesFallback;
    private int _outputLists;
    private float _peakOffset;
    internal long GuardCalls, GuardConsumed;

    // Mods > Wobbly Windows in the main menu bar: the headers come from shared/ModsMenu, the items as last drawn
    // (ImGui coordinates). menuDraws counts from the last counter reset.
    private long _menuDrawsBase;
    private Vector4 _menuEnabledItem, _menuSettingsItem;

    // A window placement queued by the harness, applied in DrawUi (inside the next ImGui frame).
    private string? _placeName;
    private Vector2 _placeAt;

    /// <summary>Whether this draw of the submenu is the main window's menu bar (ModsMenu marks it).</summary>
    private static bool IsMainMenuBar() => ModsMenu.OpenFrame == ImGui.GetFrameCount();

    private static Vector4 ItemRect()
    {
        float2 min = ImGui.GetItemRectMin(), max = ImGui.GetItemRectMax();
        return new Vector4(min.X, min.Y, max.X, max.Y);
    }

    private void ApplyAgentPlacement()
    {
        if (_placeName == null) return;
        WindowState? state = FindWindow(_placeName);
        if (state == null || state.Pointer == 0 || state.LastSeen != _lastFrame) return;
        ImGui.Internal.SetWindowPos(new ImGuiWindowPtr((Brutal.ImGuiApi.Internal.ImGuiWindow*)state.Pointer), new float2(_placeAt.X, _placeAt.Y), ImGuiCond.Always);
        _placeName = null;
    }

    private WindowState? FindWindow(string name)
    {
        WindowState? best = null;
        foreach (WindowState state in _windows.Values)
            if (state.Name.Contains(name, StringComparison.OrdinalIgnoreCase) && (best == null || state.LastSeen > best.LastSeen))
                best = state;
        return best;
    }

    // ImGui positions are desktop coordinates when multi-viewports are on; ui.pointer counts from the game window.
    private static Vector2 Origin()
    {
        float2 origin = ImGui.GetMainViewport().Pos;
        return new Vector2(origin.X, origin.Y);
    }

    private static JsonObject Point(Vector2 imgui, Vector2 origin) =>
        new() { ["x"] = Round(imgui.X - origin.X), ["y"] = Round(imgui.Y - origin.Y) };

    private static JsonObject Center(Vector4 rect, Vector2 origin) =>
        Point(new Vector2((rect.X + rect.Z) * 0.5f, (rect.Y + rect.W) * 0.5f), origin);

    private static double Round(float value) => Math.Round(value, 2);

    /// <summary>The console-style settings window as last drawn: frames drawn since it opened, the open tab, and the
    /// centre of each control the scenarios click (in ui.pointer coordinates). Null while the window is hidden.</summary>
    private JsonObject? SettingsUi(Vector2 origin)
    {
        if (!_settingsVisible) return null;
        var items = new JsonObject();
        foreach (var (key, rect) in _settingsItems) items[key] = Center(rect, origin);
        return new JsonObject
        {
            ["frames"] = _settingsFrames,
            ["tab"] = TabNames[_settingsTab],
            ["preset"] = ActivePreset() is int preset and >= 0 ? PresetNames[preset] : null,
            ["items"] = items,
        };
    }

    internal string AgentState(string? parameters)
    {
        JsonObject args = Parse(parameters);
        Vector2 origin = Origin();
        int frame = ImGui.GetFrameCount();
        int eligible = 0, tracked = 0;
        foreach (WindowState state in _windows.Values)
            if (state.LastSeen == _lastFrame) { ++tracked; if (state.Eligible && !state.Blocked) ++eligible; }
        // The last frame that drew the main menu bar: was the Mods menu open, and the Wobbly Windows submenu in it?
        int menuFrame = ModsMenu.HeaderFrame;
        bool menuDrawn = menuFrame >= 0 && menuFrame >= frame - 2;
        bool modsOpenNow = menuDrawn && ModsMenu.ModHeaderFrame == menuFrame;
        var menuOpenNow = menuDrawn && ModsMenu.OpenFrame == menuFrame;
        // Read before this frame's NewFrame: the publication and the mask flag both belong to the last rendered frame,
        // whose UiCoverageMaskSystem.RecordMaskGeneration read ImGui.GetDrawData() after RenderPost published.
        bool maskActive = Program.Instance?.UiCoverageMask?.ActiveThisFrame ?? false;
        var result = new JsonObject
        {
            ["attached"] = _context != null,
            ["disposed"] = _disposed,
            ["faulted"] = _fault != null,
            ["fault"] = _fault,
            ["saveError"] = _saveError,
            ["mode"] = _mode,
            ["status"] = _frameStatus,
            ["referenceGameBuild"] = Compatibility.ReferenceGameBuild,
            ["imguiFrame"] = frame,
            ["lastProcessedFrame"] = _lastFrame,
            ["enabled"] = _settings.Enabled,
            ["strength"] = _settings.Strength,
            ["frequency"] = _settings.Frequency,
            ["damping"] = _settings.Damping,
            ["excludedWindows"] = _settings.ExcludedWindows.Count,
            ["identityOutput"] = _identityOutput,
            ["settingsWindow"] = _settingsVisible,
            ["settingsUi"] = SettingsUi(origin),
            ["activeWindows"] = _activeCount,
            ["trackedWindows"] = tracked,
            ["eligibleWindows"] = eligible,
            ["outputLists"] = _outputLists,
            ["outputVertices"] = _outputVertices,
            ["processingMs"] = Math.Round(_processingMs, 3),
            ["peakOffset"] = Round(_peakOffset),
            ["published"] = _publication.IsPublished,
            ["counters"] = new JsonObject
            {
                ["framesProcessed"] = _framesProcessed,
                ["framesPublished"] = _framesPublished,
                ["framesWobbling"] = _framesWobbling,
                ["framesIdentity"] = _framesIdentity,
                ["framesFallback"] = _framesFallback,
                ["guardCalls"] = GuardCalls,
                ["guardConsumed"] = GuardConsumed,
                ["menuDraws"] = ModsMenu.FramesDrawn - _menuDrawsBase,
            },
            ["menu"] = new JsonObject
            {
                ["drawn"] = menuDrawn,
                ["modsHeader"] = Center(ModsMenu.ModsHeader, origin),
                ["modsOpen"] = modsOpenNow,
                ["header"] = modsOpenNow ? Center(ModsMenu.ModHeader, origin) : null,
                ["open"] = menuOpenNow,
                ["enabledItem"] = menuOpenNow ? Center(_menuEnabledItem, origin) : null,
                ["settingsItem"] = menuOpenNow ? Center(_menuSettingsItem, origin) : null,
            },
            ["coverageMask"] = new JsonObject
            {
                ["setting"] = GameSettings.UiPixelCulling(),
                ["activeThisFrame"] = maskActive,
                // A screenshot capture turns the mask off for its frames, so pictures cannot show mask parity; this can.
                ["builtFromPublished"] = maskActive && _publication.IsPublished,
            },
        };
        if (args.TryGetPropertyValue("resetCounters", out JsonNode? reset) && reset?.GetValue<bool>() == true)
        {
            _framesProcessed = _framesPublished = _framesWobbling = _framesIdentity = _framesFallback = 0;
            GuardCalls = GuardConsumed = 0; _menuDrawsBase = ModsMenu.FramesDrawn; _peakOffset = 0;
            foreach (WindowState state in _windows.Values) state.Peak = 0;
        }
        return result.ToJsonString();
    }

    internal string AgentWindows()
    {
        Vector2 origin = Origin();
        var list = new JsonArray();
        foreach (WindowState state in _windows.Values)
            if (state.LastSeen == _lastFrame) list.Add(Describe(state, origin, Vector2.Zero));
        return new JsonObject { ["windows"] = list, ["count"] = list.Count }.ToJsonString();
    }

    internal string AgentWindow(string? parameters)
    {
        JsonObject args = Parse(parameters);
        string name = args["name"]?.GetValue<string>() ?? throw new ArgumentException("'name' is required: part of the window's ImGui name, e.g. WobblyWindows.Settings or VehicleMissionPlannerWindow.");
        float dx = Number(args, "dx", 160), dy = Number(args, "dy", 80);
        if (Math.Abs(dx) > 2000 || Math.Abs(dy) > 2000) throw new ArgumentException("'dx' and 'dy' must be within 2000 pixels.");
        Vector2 origin = Origin();
        WindowState? state = FindWindow(name);
        if (state == null || state.LastSeen != _lastFrame)
            return new JsonObject { ["found"] = false, ["name"] = name }.ToJsonString();
        if (args["resetPeak"]?.GetValue<bool>() == true) state.Peak = 0;
        if (args["mark"]?.GetValue<bool>() == true) _marks[state.Id] = state.Pos;
        if (args.TryGetPropertyValue("placeX", out JsonNode? px) && px != null)
        {
            _placeName = state.Name;
            _placeAt = origin + new Vector2(px.GetValue<float>(), Number(args, "placeY", state.Pos.Y - origin.Y));
        }
        if (args.TryGetPropertyValue("exclude", out JsonNode? exclude) && exclude != null)
        {
            if (exclude.GetValue<bool>()) _settings.ExcludedWindows.Add(state.Id); else _settings.ExcludedWindows.Remove(state.Id);
            Changed();
        }
        return Describe(state, origin, new Vector2(dx, dy)).ToJsonString();
    }

    private readonly Dictionary<uint, Vector2> _marks = [];

    private JsonObject Describe(WindowState state, Vector2 origin, Vector2 drag)
    {
        // A point on the title bar, inside both ImGui's own title bar and KSA's themed title strip.
        var grab = new Vector2(state.Pos.X + state.Size.X * 0.5f, state.Pos.Y + Math.Min(10, state.Size.Y * 0.5f));
        var result = new JsonObject
        {
            ["found"] = true,
            ["id"] = state.Id,
            ["name"] = state.Name,
            ["eligible"] = state.Eligible,
            ["blocked"] = state.Blocked,
            ["excluded"] = _settings.ExcludedWindows.Contains(state.Id),
            ["dragging"] = state.Dragging,
            ["active"] = state.Surface.IsActive,
            ["offset"] = Round(state.Surface.MaximumOffset),
            ["peak"] = Round(state.Peak),
            ["pos"] = Point(state.Pos, origin),
            ["size"] = new JsonObject { ["x"] = Round(state.Size.X), ["y"] = Round(state.Size.Y) },
            ["grab"] = Point(grab, origin),
            ["center"] = Point(state.Pos + state.Size * 0.5f, origin),
        };
        if (_marks.TryGetValue(state.Id, out Vector2 mark))
            result["moved"] = new JsonObject { ["x"] = Round(state.Pos.X - mark.X), ["y"] = Round(state.Pos.Y - mark.Y),
                ["distance"] = Round(Vector2.Distance(state.Pos, mark)) };
        if (drag != Vector2.Zero)
            for (int i = 1; i <= 4; ++i) result["step" + i] = Point(grab + drag * (i / 4f), origin);
        return result;
    }

    internal string AgentSettings(string? parameters)
    {
        JsonObject args = Parse(parameters);
        if (args["reset"]?.GetValue<bool>() == true) { _settings = new(); _identityOutput = false; Changed(); }
        if (args["enabled"] is JsonNode enabled) { _settings.Enabled = enabled.GetValue<bool>(); Changed(); }
        if (args["strength"] is JsonNode strength) { _settings.Strength = strength.GetValue<float>(); Changed(); }
        if (args["frequency"] is JsonNode frequency) { _settings.Frequency = frequency.GetValue<float>(); Changed(); }
        if (args["damping"] is JsonNode damping) { _settings.Damping = damping.GetValue<float>(); Changed(); }
        if (args["identityOutput"] is JsonNode identity) _identityOutput = identity.GetValue<bool>();
        if (args["window"] is JsonNode window) _settingsVisible = window.GetValue<bool>();
        if (args["tab"] is JsonNode tab)
        {
            int index = Array.IndexOf(TabNames, tab.GetValue<string>().ToUpperInvariant());
            _settingsTab = index >= 0 ? index : throw new ArgumentException("'tab' must be wobble, windows or diagnostics.");
        }
        if (args["save"]?.GetValue<bool>() == true) SaveSettings();
        return AgentState(null);
    }

    private static JsonObject Parse(string? parameters)
    {
        if (string.IsNullOrWhiteSpace(parameters)) return [];
        try { return JsonNode.Parse(parameters) as JsonObject ?? throw new ArgumentException("Parameters must be a JSON object."); }
        catch (JsonException error) { throw new ArgumentException("Parameters are not valid JSON: " + error.Message); }
    }

    private static float Number(JsonObject args, string name, float fallback)
    {
        if (!args.TryGetPropertyValue(name, out JsonNode? node) || node == null) return fallback;
        float value = node.GetValue<float>();
        if (!float.IsFinite(value)) throw new ArgumentException($"'{name}' must be a finite number.");
        return value;
    }
}
