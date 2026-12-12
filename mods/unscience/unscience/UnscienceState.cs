using System;
using System.Collections.Generic;
using System.IO;
using Brutal.Numerics;
using MeowSci.KsaAbstractions;
using Tomlyn;
using Tomlyn.Model;

namespace MeowSci.Unscience;

internal static class UnscienceState
{
    private const string StateTomlFile = "state.toml";
    private const int DefaultSaveInterval = 5;
    private const bool DefaultAutoSaveEnabled = true;

    private static readonly string _stateDir =
        Path.Combine(KsaPaths.UserDataDir, ".unscience");

    public static int SaveIntervalSeconds { get; set; } = DefaultSaveInterval;
    public static bool AutoSaveEnabled { get; set; } = DefaultAutoSaveEnabled;
    public static bool ShowModTooltips { get; set; } = true;

    /// <summary>The Toolbox window's place in the main viewport's work area and its size, in pixels. The console
    /// window shell never uses ImGui's own settings file, so the suite keeps these itself.</summary>
    public static (float2 Position, float2 Size)? WindowPlace { get; set; }

    /// <summary>Whether the Toolbox shows its list of features (else a dropdown above the page).</summary>
    public static bool ShowFeatureList { get; set; } = true;

    /// <summary>The features hidden from or shown in the list, and the page that was open.</summary>
    public static (Dictionary<string, bool> visibility, string? selected) LoadSubmodState()
    {
        string? selected = null;
        var visibility = new Dictionary<string, bool>();

        var path = Path.Combine(_stateDir, StateTomlFile);
        if (!File.Exists(path)) return (visibility, selected);

        try
        {
            var tomlString = File.ReadAllText(path);
            if (!Toml.TryToModel<TomlTable>(tomlString, out var root, out var diagnostics))
            {
                foreach (var d in diagnostics)
                    Console.WriteLine($"unscience: TOML parse error: {d}");
                return (visibility, selected);
            }

            if (root.TryGetValue("visibility", out var visObj) && visObj is TomlTable visTable)
                foreach (var kvp in visTable)
                    if (kvp.Value is bool b)
                        visibility[kvp.Key] = b;

            if (root.TryGetValue("settings", out var settingsObj) && settingsObj is TomlTable settings)
            {
                if (settings.TryGetValue("save_interval", out var intervalObj) && intervalObj is long interval)
                    SaveIntervalSeconds = Math.Clamp((int)interval, 1, 30);
                if (settings.TryGetValue("auto_save_enabled", out var autoSaveObj) && autoSaveObj is bool autoSave)
                    AutoSaveEnabled = autoSave;
                if (settings.TryGetValue("show_mod_tooltips", out var tooltipsObj) && tooltipsObj is bool tooltips)
                    ShowModTooltips = tooltips;
            }

            if (root.TryGetValue("window", out var windowObj) && windowObj is TomlTable window)
            {
                if (window.TryGetValue("page", out var pageObj) && pageObj is string page) selected = page;
                if (window.TryGetValue("feature_list", out var listObj) && listObj is bool list) ShowFeatureList = list;
                if (Number(window, "x") is { } x && Number(window, "y") is { } y
                    && Number(window, "width") is > 100f and { } width && Number(window, "height") is > 100f and { } height)
                    WindowPlace = (new float2(x, y), new float2(width, height));
            }

            Console.WriteLine("unscience: Loaded submod state");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"unscience: Failed to load submod state: {ex.Message}");
        }

        return (visibility, selected);
    }

    private static float? Number(TomlTable table, string key) => table.TryGetValue(key, out var value) ? value switch
    {
        double d when double.IsFinite(d) => (float)d,
        long l => l,
        _ => null,
    } : null;

    public static void SaveSubmodState(IReadOnlyDictionary<string, bool> visibility, string selected)
    {
        try
        {
            Directory.CreateDirectory(_stateDir);

            var root = new TomlTable();

            var visTable = new TomlTable();
            foreach (var kvp in visibility)
                visTable[kvp.Key] = kvp.Value;
            root["visibility"] = visTable;

            var settings = new TomlTable();
            settings["save_interval"] = (long)SaveIntervalSeconds;
            settings["auto_save_enabled"] = AutoSaveEnabled;
            settings["show_mod_tooltips"] = ShowModTooltips;
            root["settings"] = settings;

            var window = new TomlTable { ["page"] = selected, ["feature_list"] = ShowFeatureList };
            if (WindowPlace is { } place)
            {
                window["x"] = (double)place.Position.X;
                window["y"] = (double)place.Position.Y;
                window["width"] = (double)place.Size.X;
                window["height"] = (double)place.Size.Y;
            }
            root["window"] = window;

            File.WriteAllText(Path.Combine(_stateDir, StateTomlFile), Toml.FromModel(root));
        }
        catch (Exception ex)
        {
            Console.WriteLine($"unscience: Failed to save submod state: {ex.Message}");
        }
    }
}
