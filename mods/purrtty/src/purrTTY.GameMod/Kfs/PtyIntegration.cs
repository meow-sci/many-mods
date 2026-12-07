using KSA;
using purrTTY.Display.Ghostty;
using purrTTY.GameMod.InWorld;
using purrTTY.Kfs.Commands;
using purrTTY.Logging;
using purrTTY.Pty;
using PurrTTY.Terminal.Ghostty;
using PurrTTY.Terminal.Pty.InGame;

namespace purrTTY.GameMod.Kfs;

/// <summary>
/// The in-game PTYs' game side: the master sides (<see cref="GamePtyHub.Shared"/>, one emulator per
/// PTY in <see cref="PtyRegistry.Shared"/>), ticked once per game frame before the views draw; the
/// 2D PTY windows (<see cref="PtyWindow"/>), drawn in the GUI pass; the pause-aware activity clock
/// (a paused game is not a stalled program); and the view sub-commands of <c>purr pty</c>
/// (<c>attach</c>, <c>detach</c>, <c>open</c>, <c>close</c>). Main thread.
/// </summary>
internal sealed class PtyIntegration : IDisposable
{
    private static long s_activeMs;
    private static long s_lastTick = -1;

    private readonly GhosttyTerminalController _controller;
    private readonly InWorldTerminalManager? _inWorld;
    private readonly GamePtyHub _hub;
    private bool _disposed;

    internal PtyIntegration(GhosttyTerminalController controller, InWorldTerminalManager? inWorld)
    {
        _controller = controller;
        _inWorld = inWorld;
        var settings = InWorldTerminalRenderer.BuildSettings(controller.Configuration, controller.Catalog);
        var theme = settings.Colors.ToEngineTheme();
        _hub = new GamePtyHub(PtyRegistry.Shared, pty => new GhosttyTerminalSurface(pty.Cols, pty.Rows))
        {
            SessionCreated = session =>
            {
                session.Surface.SetTheme(theme);
                session.Surface.SetCursorStyle(settings.CursorStyle, settings.CursorBlink);
            },
        };
        GamePtyHub.Shared = _hub;
        s_lastTick = -1;
        PtyRegistry.SharedClock = () => Volatile.Read(ref s_activeMs);
        PtyVerbs.ViewCommands = ViewCommand;
        PtyVerbs.DescribeViews = DescribeViews;
    }

    /// <summary>Once per game frame, before the in-world panels tick: advances the clock (not while paused) and ticks every PTY.</summary>
    internal void Tick()
    {
        if (_disposed) return;
        long now = Environment.TickCount64;
        if (s_lastTick >= 0 && !Universe.IsPaused())
        {
            Volatile.Write(ref s_activeMs, s_activeMs + Math.Clamp(now - s_lastTick, 0, 1000));
        }
        s_lastTick = now;
        _hub.Tick();
    }

    /// <summary>In the GUI pass: the 2D PTY windows.</summary>
    internal void Gui()
    {
        if (!_disposed) PtyWindow.RenderAll();
    }

    private bool ViewCommand(PurrContext c, string sub, IReadOnlyList<string> args)
    {
        switch (sub)
        {
            case "open":
            {
                if (!TryIdAndView(c, "pty open", args, 1, out int id, out int view, out _)) return true;
                PtyWindow.Open(id, view, _controller.Configuration, _controller.Catalog);
                c.Print(PtyRegistry.Shared.Find(id) is null
                    ? $"PTY[{id}] window opened; PTY[{id}] does not exist yet (purr pty new {id})"
                    : $"PTY[{id}] window opened (view tag {view})");
                return true;
            }
            case "close":
            {
                if (args.Count != 1 || !PtyVerbs.TryId(c, "pty close", args[0], out int id)) return true;
                c.Print(PtyWindow.Close(id) ? $"PTY[{id}] window closed" : $"purr pty close: no window shows PTY[{id}]");
                return true;
            }
            case "attach":
            {
                if (!TryIdAndView(c, "pty attach", args, 2, out int id, out int view, out string panel)) return true;
                if (Panel(c, "pty attach", panel) is not { } instance) return true;
                var record = instance.Record.Clone();
                record.PtyId = id;
                record.ViewTag = view;
                c.Print(_inWorld!.Recreate(instance, record) is null
                    ? $"purr pty attach: could not rebuild '{panel}' (see the log)"
                    : $"'{panel}' now shows PTY[{id}] (view tag {view}); purr pty detach {panel} gives it its own shell again");
                return true;
            }
            case "detach":
            {
                string panel = string.Join(' ', args);
                if (panel.Length == 0)
                {
                    c.Print("usage: purr pty detach <panel>");
                    return true;
                }
                if (Panel(c, "pty detach", panel) is not { } instance) return true;
                if (instance.Record.PtyId == 0)
                {
                    c.Print($"purr pty detach: '{panel}' shows its own shell, not a PTY");
                    return true;
                }
                var record = instance.Record.Clone();
                record.PtyId = 0;
                c.Print(_inWorld!.Recreate(instance, record) is null
                    ? $"purr pty detach: could not rebuild '{panel}' (see the log)"
                    : $"'{panel}' has its own shell again");
                return true;
            }
            default:
                return false;
        }
    }

    // "<n> [rest…] [--view T]": the PTY number, the view tag (default: one more than the PTY's
    // views, so each view gets its own) and the remaining words joined (a panel name).
    private static bool TryIdAndView(PurrContext c, string verb, IReadOnlyList<string> args, int minWords,
        out int id, out int view, out string rest)
    {
        id = view = 0;
        rest = "";
        var words = args.ToList();
        int option = words.FindIndex(w => w.Equals("--view", StringComparison.OrdinalIgnoreCase));
        bool explicitView = false;
        if (option >= 0)
        {
            if (option + 1 >= words.Count || !int.TryParse(words[option + 1], out view) || view < 0)
            {
                c.Print($"purr {verb}: --view takes a number (0 or more)");
                return false;
            }
            explicitView = true;
            words.RemoveRange(option, 2);
        }

        if (words.Count < minWords || (minWords == 1 && words.Count != 1))
        {
            c.Print($"usage: purr {verb} <n>{(minWords > 1 ? " <panel>" : "")} [--view T]");
            return false;
        }

        if (!PtyVerbs.TryId(c, verb, words[0], out id)) return false;
        rest = string.Join(' ', words.Skip(1));
        if (!explicitView) view = (PtyRegistry.Shared.Find(id)?.Views ?? 0) + 1;
        return true;
    }

    private InWorldTerminalInstance? Panel(PurrContext c, string verb, string name)
    {
        if (_inWorld is null)
        {
            c.Print($"purr {verb}: in-world terminals are not available");
            return null;
        }

        foreach (InWorldTerminalInstance instance in _inWorld.Instances)
        {
            if (string.Equals(instance.Name, name, StringComparison.OrdinalIgnoreCase)) return instance;
        }

        string names = string.Join(", ", _inWorld.Instances.Select(i => $"'{i.Name}'"));
        c.Print($"purr {verb}: no in-world terminal is named '{name}' ({(names.Length == 0 ? "there are none; create one from the purrTTY menu" : "there are " + names)})");
        return null;
    }

    private string? DescribeViews(int id)
    {
        var views = new List<string>();
        if (_inWorld is not null)
        {
            foreach (InWorldTerminalInstance instance in _inWorld.Instances)
            {
                if (instance.Record.PtyId == id) views.Add($"panel '{instance.Name}' (tag {instance.Record.ViewTag}{(instance.HasFocus ? ", focused" : "")})");
            }
        }
        foreach (PtyWindow window in PtyWindow.Windows)
        {
            if (window.PtyId == id) views.Add($"window (tag {window.ViewTag}{(window.HasFocus ? ", focused" : "")})");
        }
        return views.Count == 0 ? "none" : string.Join("; ", views);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        PtyVerbs.ViewCommands = null;
        PtyVerbs.DescribeViews = null;
        // Game shutdown: the device is gone, the grids' buffers are left for the process exit.
        PtyWindow.CloseAll(freeGpu: false);
        if (ReferenceEquals(GamePtyHub.Shared, _hub)) GamePtyHub.Shared = null;
        try
        {
            _hub.Dispose();
        }
        catch (Exception e)
        {
            ModLog.Log.Debug($"purrTTY PTYs: dispose failed ({e.Message})");
        }
    }
}
