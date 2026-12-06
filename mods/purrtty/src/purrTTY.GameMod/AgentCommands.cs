using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using purrTTY.Display.Ghostty;
using purrTTY.Core.Terminal;
using PurrTTY.Terminal.Sessions;

namespace purrTTY.GameMod;

// [AgentCommand] is the harness's source-shared attribute (harness/sdk/AgentHooks.props): the mod references no
// harness. A harness that is present finds these by the attribute's name and calls them on the main thread (the
// thread that owns every terminal surface), passing the call's parameters as JSON text. Without a harness they are
// never called. Scenarios using them: tests/game/scenarios/ (docs/game-tests.md).

/// <summary>What an in-game test can ask of purrTTY: open terminals, type into them and read their screens.</summary>
internal static class AgentCommands
{
    [AgentCommand(
        "purrtty.state",
        Summary = "Whether purrTTY is running and visible, and every terminal window with its tabs: title, shell, whether the shell process runs, and which tab is active.")]
    internal static string State()
    {
        var controller = TerminalMenus.MenuController;
        var windows = new JsonArray();
        if (controller != null)
        {
            foreach (var window in controller.Windows)
            {
                windows.Add(Describe(window));
            }
        }

        var shells = ShellMenuCache.Current;
        return new JsonObject
        {
            ["ready"] = controller != null,
            ["visible"] = controller?.IsVisible ?? false,
            ["focused"] = controller?.FocusTarget?.Id,
            ["shellsDetected"] = shells != null,
            ["windowCount"] = windows.Count,
            ["windows"] = windows,
        }.ToJsonString();
    }

    [AgentCommand(
        "purrtty.open",
        Summary = "Opens a new terminal window running a shell, as the menu's New Window does, and shows the terminal. The session starts in the background: read purrtty.state or purrtty.screen a moment later.",
        Params = ["shell:string - 'default' (the operating system's shell, as Default Shell in the menu) or 'game' (the Game Console shell); default 'default'"])]
    internal static string Open(string parameters)
    {
        var controller = Controller();
        var shell = ReadString(parameters, "shell") ?? "default";
        var options = shell switch
        {
            "default" => ProcessLaunchOptions.CreateDefault(),
            "game" => controller.Configuration.CreateGameShellLaunchOptions(),
            _ => throw new ArgumentException($"shell must be 'default' or 'game', not '{shell}'"),
        };

        var window = controller.OpenWindow(options);
        controller.IsVisible = true;
        return new JsonObject { ["window"] = window.Id, ["shell"] = shell }.ToJsonString();
    }

    [AgentCommand(
        "purrtty.send",
        Summary = "Sends text to a terminal's active tab as typed input (to the shell, not to the screen). '\\n' in the JSON string ends a line; it is sent as Enter (CR).",
        Params =
        [
            "text:string! - what to type",
            "window:number - the window's id (purrtty.state); default the focused window, else the newest",
        ])]
    internal static string Send(string parameters)
    {
        var text = ReadString(parameters, "text") ?? throw new ArgumentException("text is required");
        var session = ActiveSession(parameters, out var window);
        session.SendInput(Encoding.UTF8.GetBytes(text.Replace("\r\n", "\r").Replace('\n', '\r')));
        return new JsonObject { ["window"] = window.Id, ["bytes"] = Encoding.UTF8.GetByteCount(text) }.ToJsonString();
    }

    [AgentCommand(
        "purrtty.screen",
        Summary = "The text of a terminal's active tab (screen and scrollback, read through libghostty-vt's formatter), and whether it contains a given string. Clears any selection in that tab.",
        Params =
        [
            "window:number - the window's id (purrtty.state); default the focused window, else the newest",
            "contains:string - reported as 'found'",
            "lines:number - how many trailing non-empty lines to return; default 20",
        ])]
    internal static string Screen(string parameters)
    {
        var session = ActiveSession(parameters, out var window);
        var surface = session.Surface;
        surface.SelectAll();
        var text = surface.GetSelectionText() ?? string.Empty;
        surface.ClearSelection();

        var lines = text.Split('\n').Select(l => l.TrimEnd('\r', ' ')).Where(l => l.Length > 0).ToArray();
        var keep = (int)(ReadNumber(parameters, "lines") ?? 20);
        var tail = new JsonArray(lines.Skip(Math.Max(0, lines.Length - keep)).Select(l => (JsonNode?)JsonValue.Create(l)).ToArray());

        var result = new JsonObject
        {
            ["window"] = window.Id,
            ["title"] = session.Title,
            ["running"] = session.ProcessManager.IsRunning,
            ["chars"] = text.Length,
            ["lines"] = tail,
        };
        if (ReadString(parameters, "contains") is { } needle)
        {
            result["contains"] = needle;
            result["found"] = text.Contains(needle, StringComparison.Ordinal);
        }

        return result.ToJsonString();
    }

    private static JsonObject Describe(TerminalWindow window)
    {
        var active = window.Sessions.ActiveSession;
        var tabs = new JsonArray();
        foreach (var session in window.Sessions.Sessions)
        {
            var options = session.LaunchOptions;
            tabs.Add(new JsonObject
            {
                ["title"] = session.Title,
                ["shell"] = options?.ShellType.ToString(),
                ["customShellId"] = options?.CustomShellId,
                ["state"] = session.State.ToString(),
                ["running"] = session.ProcessManager.IsRunning,
                ["processId"] = session.ProcessManager.ProcessId,
                ["active"] = ReferenceEquals(session, active),
            });
        }

        return new JsonObject
        {
            ["id"] = window.Id,
            ["name"] = window.Name,
            ["open"] = window.IsOpen,
            ["tabs"] = tabs,
        };
    }

    private static TerminalSession ActiveSession(string parameters, out TerminalWindow window)
    {
        var controller = Controller();
        var id = ReadNumber(parameters, "window");
        window = id is { } wanted
            ? controller.Windows.FirstOrDefault(w => w.Id == (int)wanted)
              ?? throw new ArgumentException($"no terminal window has id {wanted}")
            : controller.FocusTarget ?? controller.Windows.LastOrDefault()
              ?? throw new InvalidOperationException("no terminal window is open (purrtty.open opens one)");
        return window.Sessions.ActiveSession
               ?? throw new InvalidOperationException($"window {window.Id} has no session yet; its shell is still starting");
    }

    private static GhosttyTerminalController Controller() =>
        TerminalMenus.MenuController
        ?? throw new InvalidOperationException("purrTTY is not running: its initialization failed or it has been unloaded");

    private static string? ReadString(string parameters, string name) =>
        Read(parameters, name) is { ValueKind: JsonValueKind.String } v ? v.GetString() : null;

    private static double? ReadNumber(string parameters, string name) =>
        Read(parameters, name) is { ValueKind: JsonValueKind.Number } v ? v.GetDouble() : null;

    private static JsonElement? Read(string parameters, string name)
    {
        if (string.IsNullOrWhiteSpace(parameters))
        {
            return null;
        }

        using var doc = JsonDocument.Parse(parameters);
        return doc.RootElement.ValueKind == JsonValueKind.Object && doc.RootElement.TryGetProperty(name, out var v)
            ? v.Clone()
            : null;
    }
}
