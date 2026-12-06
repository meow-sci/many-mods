using System.Text.Json.Nodes;
using KsaAgent.Scenarios;

namespace KsaAgent.Configuration;

/// <summary>A mod the harness installs: where its build output is staged and how to build it.</summary>
/// <param name="Stage">Absolute path of the staged mod folder, mirrored into the instance as <c>mods/&lt;Id&gt;</c>.</param>
/// <param name="Build">Program and arguments run in the project root; empty when there is nothing to build.</param>
internal sealed record ModSpec(string Id, string Stage, IReadOnlyList<string> Build, bool Enabled);

/// <summary>
/// A mod's own harness layer: <c>&lt;modsDir&gt;/&lt;Name&gt;/ksa-agent.json</c>, merged over the repository's base
/// configuration when the mod is selected (<c>--mod</c>, <c>KSA_AGENT_MOD</c>, or by working inside its folder).
/// </summary>
/// <param name="Name">The layer's folder name, which is what <c>--mod</c> takes.</param>
/// <param name="Folder">Absolute folder of the layer; its relative paths are relative to it.</param>
internal sealed record ModLayer(string Name, string Folder, string ConfigFile);

/// <summary>A folder copied into the instance on every deploy.</summary>
/// <param name="From">Absolute source folder.</param>
/// <param name="To">Folder relative to the instance, with forward slashes.</param>
internal sealed record ContentSpec(string From, string To);

/// <summary>One settings.toml key. A null <see cref="Value"/> means "do not manage this key" (it undoes a default).</summary>
internal sealed record SettingSpec(string Section, string Key, JsonNode? Value)
{
    public string Name => Section + "." + Key;
}

/// <summary>A named launch profile: settings, environment and startup calls layered over the base configuration.</summary>
/// <param name="Env">Variables for the game process; a null value removes the variable.</param>
/// <param name="Startup">Bridge calls run once the game is ready, after <see cref="AgentConfig.LaunchStartup"/>.</param>
internal sealed record ProfileSpec(
    string Name,
    string Description,
    IReadOnlyList<SettingSpec> Settings,
    IReadOnlyDictionary<string, string?> Env,
    IReadOnlyList<CallStep> Startup);

/// <summary>
/// The project's ksa-agent.json after merging ksa-agent.local.json and the environment, with every path made
/// absolute. Nothing here depends on the machine's state (the game folder is searched for later).
/// </summary>
internal sealed record AgentConfig
{
    public const string FileName = "ksa-agent.json";
    public const string LocalFileName = "ksa-agent.local.json";

    /// <summary>
    /// The repository root: the base file's <c>repoRoot</c> (default: the base file's folder). Relative paths in the
    /// base and local files are relative to it, and build commands run in it.
    /// </summary>
    public required string ProjectRoot { get; init; }

    /// <summary>The base configuration file (the repository's harness/ksa-agent.json, or a project's ksa-agent.json).</summary>
    public required string ConfigFile { get; init; }

    /// <summary>The folder holding one sub-folder per mod, each of which may have a ksa-agent.json layer.</summary>
    public string ModsDir { get; init; } = string.Empty;

    /// <summary>The mod layers merged over the base, in selection order.</summary>
    public IReadOnlyList<ModLayer> ModLayers { get; init; } = [];

    /// <summary>Where the mod selection came from: "--mod", "KSA_AGENT_MOD", "working directory" or empty for none.</summary>
    public string ModSelectionSource { get; init; } = string.Empty;

    /// <summary>ksa-agent.local.json when it exists.</summary>
    public string? LocalConfigFile { get; init; }

    /// <summary>Absolute folder for downloads, the loader, instances, run records and output.</summary>
    public required string Home { get; init; }

    /// <summary>Absolute game folder (or app bundle) given by the environment or the file; empty means search.</summary>
    public required string GamePath { get; init; }

    /// <summary>Where <see cref="GamePath"/> came from, for messages: "KSA_GAME_DIR", "game.path" or empty.</summary>
    public required string GamePathSource { get; init; }

    /// <summary>The game version written as settings.toml's lastVersion; empty means read it from KSA.dll.</summary>
    public required string GameVersion { get; init; }

    /// <summary>"latest" or a release tag such as "0.5.4".</summary>
    public required string StarMapVersion { get; init; }

    /// <summary>Lower-case hex SHA-256 of the release zip, or empty to take it from the GitHub API.</summary>
    public required string StarMapSha256 { get; init; }

    public required string Instance { get; init; }

    /// <summary>Where <see cref="Instance"/> came from: "config", "KSA_AGENT_INSTANCE" or "--instance".</summary>
    public required string InstanceSource { get; init; }

    public required ModSpec Bridge { get; init; }

    public required IReadOnlyList<ModSpec> Mods { get; init; }

    public required IReadOnlyList<ContentSpec> Content { get; init; }

    /// <summary>Absolute folders of vehicle designs installed into the instance's Vehicles folder on every deploy.</summary>
    public required IReadOnlyList<string> Vehicles { get; init; }

    /// <summary>Top-level settings overrides, in file order.</summary>
    public required IReadOnlyList<SettingSpec> Settings { get; init; }

    /// <summary>Every profile, in file order.</summary>
    public required IReadOnlyList<ProfileSpec> Profiles { get; init; }

    /// <summary>The profile used when a command names none; empty for none.</summary>
    public required string Profile { get; init; }

    /// <summary>Where <see cref="Profile"/> came from: "config", "KSA_AGENT_PROFILE" or empty.</summary>
    public required string ProfileSource { get; init; }

    public required IReadOnlyList<string> LaunchArgs { get; init; }

    /// <summary>Variables for the game process; a null value removes the variable.</summary>
    public required IReadOnlyDictionary<string, string?> LaunchEnv { get; init; }

    public required double ReadyTimeoutSeconds { get; init; }

    /// <summary>Bridge calls run once, in order, when a launch reaches the ready state.</summary>
    public required IReadOnlyList<CallStep> LaunchStartup { get; init; }

    /// <summary>OBS Studio for the video commands (<c>video.obs</c>): its program, app bundle or folder; empty means search.</summary>
    public string VideoObs { get; init; } = string.Empty;

    /// <summary>The start of the game window's title (<c>video.window</c>), which the video commands look for.</summary>
    public string VideoWindow { get; init; } = DefaultVideoWindow;

    /// <summary>The folder holding ffmpeg and ffprobe (<c>video.ffmpeg</c>); empty means PATH and the usual folders.</summary>
    public string VideoFfmpeg { get; init; } = string.Empty;

    /// <summary>The game's window title starts with this (the game names its window "Kitten Space Agency (KSA) &lt;version&gt;").</summary>
    public const string DefaultVideoWindow = "Kitten Space Agency";

    /// <summary>The bridge first, then the mods under test, in load order.</summary>
    public IEnumerable<ModSpec> AllMods => [Bridge, .. Mods];

    public ProfileSpec? FindProfile(string name) => Profiles.FirstOrDefault(p => p.Name == name);

    /// <summary>Every mod layer under <see cref="ModsDir"/>, selected or not, by folder name.</summary>
    public IReadOnlyList<ModLayer> AvailableModLayers() => ConfigLoader.FindModLayers(ModsDir);
}
