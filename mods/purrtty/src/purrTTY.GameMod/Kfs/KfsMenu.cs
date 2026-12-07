using Brutal.ImGuiApi;
using purrTTY.Kfs;
using KSA;
using purrTTY.Kfs.Commands;
using purrTTY.Kfs.Runtime;
using purrTTY.Logging;
using purrTTY.Pty;

namespace purrTTY.GameMod.Kfs;

/// <summary>
/// The purrTTY menu's <c>kFS</c> submenu (plan §7.5), drawn by <see cref="TerminalMenus"/> inside
/// <c>BeginMenu("kFS")</c> through its <see cref="TerminalMenus.DrawKfsMenu"/> hook, which
/// <see cref="TerminalMod"/> sets once the extension has been installed. A disabled status line,
/// then entries that run <c>purr</c> verbs exactly as typing them in the game console would (their
/// output goes to the console), <b>Reset light overrides</b> among them (<c>purr lights reset</c>).
/// Below the separator, the Neovim entries (task D3): <b>Edit in Neovim...</b> (the workspace's
/// source files) and <b>Open workspace in Neovim</b>, which run <c>purr nvim [file]</c> and work
/// with the extension disabled; greyed out, with the reason, when there is no usable workspace or
/// Neovim cannot be started (no <c>nvim</c>, a wrong <c>nvim_path</c>, a <c>.cmd</c> shim, in-world
/// unavailable); and under them the last launch's error, so a failed click is never silent.
/// Between them, the language server (task C4): its status line, <b>Copy server address</b> and
/// <b>Language server in console</b> (<c>purr lsp</c>).
/// </summary>
/// <remarks>
/// <para>Runs every frame while the menu is open: the status text is
/// <see cref="KfsExtension.StatusSummary"/>, a string cached when the status changes (and made ASCII
/// then, for the font), so drawing allocates nothing. The launch check (<c>kfs.toml</c>, the PATH
/// probe) runs when the kFS menu opens and the file listing (a disk read) when the Edit submenu
/// opens — "opens" meaning it was not drawn in the previous frame (<c>ImGui.GetFrameCount</c>) —
/// and both are cached with their menu labels and commands. The verbs run on the main thread in
/// the UI phase, as console commands do.</para>
/// <para>Never throws into the game's frame: <see cref="TerminalMenus"/> catches around
/// <see cref="Draw"/> and ends the kFS menu in a <c>finally</c>; the Edit submenu does the same
/// for its own <c>BeginMenu</c>.</para>
/// </remarks>
internal static class KfsMenu
{
    private const string StatusPrefix = "Extension: ";
    private const float WrapEms = 32f;

    /// <summary>The Neovim launcher; null until <see cref="TerminalMod"/> has built it (the Neovim entries are hidden then).</summary>
    internal static KfsNeovimLauncher? Neovim;

    // Rebuilt only when the cached summary changes (the menu reads it every frame).
    private static string? s_summary;
    private static string s_statusLine = StatusPrefix;

    // Frame numbers of the last draw of the kFS menu and of the Edit submenu (open detection).
    private static int s_lastMenuFrame = int.MinValue;
    private static int s_lastEditFrame = int.MinValue;

    // Refreshed on open: null when Neovim can be opened, else the greyed-out reason line.
    private static string? s_launchProblemLine;
    private static string[] s_files = [];
    private static string[] s_fileCommands = [];
    private static string? s_filesLine;

    // The launcher's last failure and the line drawn for it (rebuilt when it changes).
    private static string? s_failure;
    private static string? s_failureLine;

    private static bool s_editFailureLogged;

    internal static void Draw()
    {
        int frame = ImGui.GetFrameCount();
        bool menuOpened = frame != s_lastMenuFrame + 1;
        s_lastMenuFrame = frame;

        string summary = KfsExtension.StatusSummary;
        if (!ReferenceEquals(summary, s_summary))
        {
            s_summary = summary;
            s_statusLine = StatusPrefix + ConsoleText.ToAscii(summary);
        }
        ImGui.TextDisabled(s_statusLine);

        bool active = KfsExtension.IsActive;
        if (ImGui.MenuItem("List parts in console", default, false, active))
        {
            PurrConsole.Execute("parts");
        }

        // A program's colour, cone and intensity outlive it (stop, trap, another program).
        if (ImGui.MenuItem("Reset light overrides", default, false, active))
        {
            PurrConsole.Execute("lights reset");
        }

        if (ImGui.MenuItem("Write example programs", default, false, active))
        {
            PurrConsole.Execute("examples");
        }

        if (ImGui.MenuItem("Extension status in console"))
        {
            PurrConsole.Execute("status");
        }

        DrawPtys(menuOpened);
        DrawLanguageServer(frame, menuOpened);
        DrawNeovim(frame, menuOpened);
    }

    // The PTY entries' labels and commands, rebuilt when the registry or the bindings change.
    private static int s_ptyVersion = -1, s_ttyVersion = -1;
    private static string s_ttyLine = "Controlling PTY: none";
    private static int[] s_ptyIds = [];
    private static string[] s_ptyLabels = [];
    private static string[] s_ttyCommands = [];
    private static string[] s_openCommands = [];
    private static string? s_newCommand;
    private static string? s_vehicle;
    private static int s_bound;

    // The in-game PTYs (purr pty): the controlled vehicle's controlling PTY (the menu's tty field),
    // a window on any PTY, and a new PTY. The verbs print their result to the console.
    private static void DrawPtys(bool menuOpened)
    {
        ImGui.Separator();
        string? vehicle = menuOpened ? Program.ControlledVehicle?.Id : s_vehicle;
        if (menuOpened || PtyRegistry.Shared.Version != s_ptyVersion || KfsTty.Version != s_ttyVersion || !ReferenceEquals(vehicle, s_vehicle))
        {
            RefreshPtys(vehicle);
        }
        ImGui.TextDisabled(s_ttyLine);

        bool active = KfsExtension.IsActive && s_vehicle is not null;
        if (KSA.ImGuiHelper.BeginMenu("Controlling PTY", active))
        {
            try
            {
                if (ImGui.MenuItem("None", default, s_bound == 0, true))
                {
                    PurrConsole.Execute("kfs tty none");
                }
                for (int i = 0; i < s_ptyIds.Length; i++)
                {
                    if (ImGui.MenuItem(s_ptyLabels[i], default, s_bound == s_ptyIds[i], true))
                    {
                        PurrConsole.Execute(s_ttyCommands[i]);
                    }
                }
            }
            finally
            {
                ImGui.EndMenu();
            }
        }

        if (KSA.ImGuiHelper.BeginMenu("Open PTY window", s_ptyIds.Length > 0))
        {
            try
            {
                for (int i = 0; i < s_ptyIds.Length; i++)
                {
                    if (ImGui.MenuItem(s_ptyLabels[i]))
                    {
                        PurrConsole.Execute(s_openCommands[i]);
                    }
                }
            }
            finally
            {
                ImGui.EndMenu();
            }
        }

        if (s_newCommand is { } create && ImGui.MenuItem("New PTY (80x24)"))
        {
            PurrConsole.Execute(create);
        }
    }

    private static void RefreshPtys(string? vehicle)
    {
        s_ptyVersion = PtyRegistry.Shared.Version;
        s_ttyVersion = KfsTty.Version;
        s_vehicle = vehicle;
        s_bound = KfsTty.ForVehicle(vehicle);
        IReadOnlyList<GamePty> all = PtyRegistry.Shared.All;
        s_ptyIds = all.Select(p => p.Id).ToArray();
        s_ptyLabels = all.Select(p => p.Name == $"PTY[{p.Id}]" ? $"PTY[{p.Id}] {p.Cols}x{p.Rows}" : $"PTY[{p.Id}] {ConsoleText.ToAscii(p.Name)} {p.Cols}x{p.Rows}").ToArray();
        s_ttyCommands = s_ptyIds.Select(id => $"kfs tty {id}").ToArray();
        s_openCommands = s_ptyIds.Select(id => $"pty open {id}").ToArray();
        int free = Enumerable.Range(1, PtyRegistry.MaxId).FirstOrDefault(id => PtyRegistry.Shared.Find(id) is null);
        s_newCommand = free == 0 ? null : $"pty new {free}";
        s_ttyLine = vehicle is null ? "Controlling PTY: no vehicle controlled"
            : s_bound == 0 ? "Controlling PTY: none (stdout goes nowhere)"
            : $"Controlling PTY: PTY[{s_bound}]{(PtyRegistry.Shared.Find(s_bound) is null ? " (not created yet)" : "")}";
    }

    // The language server's line, rebuilt when the menu opens and about once a second while it is
    // open (the client count changes), so drawing it allocates nothing in between.
    private static string s_lspLine = "Language server: not running";
    private static string? s_lspAddress;

    private static void DrawLanguageServer(int frame, bool menuOpened)
    {
        ImGui.Separator();
        if (menuOpened || (frame & 63) == 0)
        {
            KfsLspService? service = KfsLspService.Current;
            s_lspLine = service?.MenuLine ?? "Language server: not running";
            s_lspAddress = service?.Address;
        }
        ImGui.TextDisabled(s_lspLine);

        string? address = s_lspAddress;
        if (ImGui.MenuItem("Copy server address", default, false, address is not null) && address is not null)
        {
            ImGui.SetClipboardText(address);
        }

        if (ImGui.MenuItem("Language server in console"))
        {
            PurrConsole.Execute("lsp");
        }
    }

    private static void DrawNeovim(int frame, bool menuOpened)
    {
        KfsNeovimLauncher? neovim = Neovim;
        if (neovim is null)
        {
            return;
        }

        ImGui.Separator();
        if (menuOpened)
        {
            string? problem = neovim.LaunchProblem();
            s_launchProblemLine = problem is null ? null : "Neovim: " + ConsoleText.ToAscii(problem);
        }

        bool usable = s_launchProblemLine is null;
        if (KSA.ImGuiHelper.BeginMenu("Edit in Neovim...", usable))
        {
            try
            {
                DrawEditMenu(neovim, frame);
            }
            catch (Exception ex)
            {
                if (!s_editFailureLogged)
                {
                    s_editFailureLogged = true;
                    ModLog.Log.Warning($"purrTTY kFS: the Edit in Neovim menu failed ({ex.GetType().Name}: {ex.Message}); further failures are not logged");
                }
            }
            finally
            {
                ImGui.EndMenu();
            }
        }

        if (ImGui.MenuItem("Open workspace in Neovim", default, false, usable))
        {
            PurrConsole.Execute("nvim");
        }

        if (s_launchProblemLine is { } line)
        {
            Wrapped(line);
        }

        string? failure = neovim.LastFailure;
        if (!ReferenceEquals(failure, s_failure))
        {
            s_failure = failure;
            s_failureLine = failure is null ? null : "Last launch failed: " + ConsoleText.ToAscii(failure);
        }
        if (s_failureLine is { } failed && !ReferenceEquals(failed, s_launchProblemLine))
        {
            Wrapped(failed);
        }
    }

    private static void DrawEditMenu(KfsNeovimLauncher neovim, int frame)
    {
        if (frame != s_lastEditFrame + 1)
        {
            RefreshFiles(neovim);
        }
        s_lastEditFrame = frame;

        if (s_filesLine is not null)
        {
            ImGui.TextDisabled(s_filesLine);
        }

        for (int i = 0; i < s_files.Length; i++)
        {
            if (ImGui.MenuItem(s_files[i]))
            {
                PurrConsole.Execute(s_fileCommands[i]);
            }
        }
    }

    private static void Wrapped(string line)
    {
        ImGui.PushTextWrapPos(ImGui.GetFontSize() * WrapEms);
        ImGui.TextDisabled(line);
        ImGui.PopTextWrapPos();
    }

    private static void RefreshFiles(KfsNeovimLauncher neovim)
    {
        string[] files = neovim.ListSources(out string? problem);
        var commands = new string[files.Length];
        for (int i = 0; i < files.Length; i++)
        {
            commands[i] = "nvim " + files[i];
        }

        s_files = files;
        s_fileCommands = commands;
        s_filesLine = problem ?? (files.Length == 0 ? "no .c, .h, .kasm or .kinc files yet (purr nvim <name> creates one)" : null);
    }
}
