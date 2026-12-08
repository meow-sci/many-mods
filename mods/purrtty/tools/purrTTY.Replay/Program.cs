using System.Globalization;
using System.Text;
using PurrTTY.Replay;
using PurrTTY.Terminal.Input;
using purrTTY.Core.Terminal;

// purrTTY.Replay: record a program against purrTTY's real terminal surface, replay recordings, and
// snapshot what the grid draws. See README.md beside this file.

return args.Length == 0 ? Usage() : args[0] switch
{
    "record" => await Record(args[1..]),
    "replay" => Replay(args[1..]),
    _ => Usage(),
};

static int Usage()
{
    Console.Error.WriteLine("""
        usage:
          purrTTY.Replay record [options] --out <file.ptyrec> -- <command> [args...]
              --cols N --rows N       terminal size (default 120x40)
              --font-px N             font pixel size; the cell size follows from it (default 16)
              --seconds N             stop after N seconds (default 15)
              --script <file>         timed input: wait MS | key NAME [shift|ctrl|alt|super]... |
                                      text STRING | click X Y [left|right] | move X Y |
                                      scroll X Y up|down | snap NAME   (X Y in grid pixels)
              --snaps <dir>           snapshot directory (default: beside --out)
          purrTTY.Replay replay <file.ptyrec> [--out <dir>] [--every MS] [--font-px N]
        """);
    return 2;
}

static async Task<int> Record(string[] args)
{
    var o = Options.Parse(args, out string[] command);
    string outPath = o.Get("out") ?? throw new ArgumentException("--out is required");
    if (command.Length == 0)
    {
        throw new ArgumentException("no command after --");
    }

    int cols = o.Int("cols", 120), rows = o.Int("rows", 40);
    string snaps = o.Get("snaps") ?? Path.ChangeExtension(outPath, null) + "-snaps";
    var script = new InputScript(o.Get("script"));

    using var screen = new ScreenModel(cols, rows, FontPath(), o.Float("font-px", 16f));
    using var rec = new PtyRecording.Writer(outPath, new RecordingHeader
    {
        Cols = cols,
        Rows = rows,
        CellWidth = screen.CellWidth,
        CellHeight = screen.CellHeight,
        Command = string.Join(' ', command),
        Created = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
    });
    rec.AddResize(cols, rows, screen.CellWidth, screen.CellHeight);

    IProcessManager pm = OperatingSystem.IsWindows() ? new ProcessManager() : new UnixProcessManager();
    var launch = ProcessLaunchOptions.CreateCustom(command[0], command[1..]);
    launch.InitialWidth = cols;
    launch.InitialHeight = rows;
    launch.InitialCellPixelWidth = screen.CellWidth;
    launch.InitialCellPixelHeight = screen.CellHeight;
    launch.WorkingDirectory = Environment.CurrentDirectory;

    var exited = false;
    pm.DataReceived += (_, e) =>
    {
        rec.Add(RecordKind.Output, e.Data.Span);
        screen.Surface.Write(e.Data.Span);
    };
    pm.ProcessExited += (_, _) => exited = true;
    screen.Surface.PtyReply += reply =>
    {
        rec.Add(RecordKind.Input, reply);
        pm.Write(reply);
    };

    await pm.StartAsync(launch);
    Console.WriteLine($"recording '{string.Join(' ', command)}' at {cols}x{rows}, cell {screen.CellWidth}x{screen.CellHeight} px");

    var clock = System.Diagnostics.Stopwatch.StartNew();
    double seconds = o.Float("seconds", 15f);
    byte[] buf = new byte[256];
    while (!exited && clock.Elapsed.TotalSeconds < seconds)
    {
        screen.Tick();
        foreach (var action in script.Due(clock.Elapsed.TotalMilliseconds))
        {
            if (action.Kind == "snap")
            {
                rec.Add(RecordKind.Mark, Encoding.UTF8.GetBytes(action.Arg));
                screen.Snapshot(snaps, action.Arg);
                continue;
            }

            int n = action.Encode(screen.Surface, buf);
            if (n > 0)
            {
                rec.Add(RecordKind.Input, buf.AsSpan(0, n));
                pm.Write(buf.AsSpan(0, n));
            }
        }

        await Task.Delay(16);
    }

    screen.Tick();
    rec.Add(RecordKind.Mark, "end"u8);
    screen.Snapshot(snaps, "end");
    await pm.StopAsync();
    pm.Dispose();
    return 0;
}

static int Replay(string[] args)
{
    var o = Options.Parse(args, out _);
    string path = o.Positional.FirstOrDefault() ?? throw new ArgumentException("replay needs a .ptyrec file");
    var (header, events) = PtyRecording.Read(path);
    string outDir = o.Get("out") ?? Path.ChangeExtension(path, null) + "-replay";
    double every = o.Float("every", 0f);
    using var screen = new ScreenModel(header.Cols, header.Rows, FontPath(), o.Float("font-px", 16f));
    Console.WriteLine($"replaying {events.Count} events of '{header.Command}' at {header.Cols}x{header.Rows}");

    const long FrameMicros = 16_667;
    long frameEnd = FrameMicros;
    double nextEvery = every;
    int marks = 0;
    foreach (var ev in events)
    {
        while (ev.Micros >= frameEnd)
        {
            screen.Tick();
            frameEnd += FrameMicros;
            if (every > 0 && frameEnd / 1000.0 >= nextEvery)
            {
                screen.Snapshot(outDir, $"t{(int)nextEvery:D6}");
                nextEvery += every;
            }
        }

        switch (ev.Kind)
        {
            case RecordKind.Output:
                screen.Surface.Write(ev.Data);
                break;
            case RecordKind.Resize:
                var (c, r, _, _) = PtyRecording.ParseResize(ev.Data);
                screen.Resize(c, r);
                break;
            case RecordKind.Mark:
                screen.Tick();
                screen.Snapshot(outDir, $"{marks++:D2}-{Encoding.UTF8.GetString(ev.Data)}");
                break;
        }
    }

    screen.Tick();
    screen.Snapshot(outDir, "final");
    return 0;
}

static string FontPath()
{
    string? env = Environment.GetEnvironmentVariable("PURRTTY_REPLAY_FONT");
    return !string.IsNullOrEmpty(env) ? env : Path.Combine(AppContext.BaseDirectory, "Fonts", "DepartureMonoNerdFont-Regular.otf");
}

/// <summary>--name value pairs, positionals, and everything after <c>--</c>.</summary>
internal sealed class Options
{
    private readonly Dictionary<string, string> _values = new();

    public List<string> Positional { get; } = new();

    public static Options Parse(string[] args, out string[] rest)
    {
        var o = new Options();
        rest = [];
        for (int i = 0; i < args.Length; i++)
        {
            if (args[i] == "--")
            {
                rest = args[(i + 1)..];
                break;
            }

            if (args[i].StartsWith("--", StringComparison.Ordinal) && i + 1 < args.Length)
            {
                o._values[args[i][2..]] = args[++i];
            }
            else
            {
                o.Positional.Add(args[i]);
            }
        }

        return o;
    }

    public string? Get(string name) => _values.TryGetValue(name, out var v) ? v : null;

    public int Int(string name, int fallback) => Get(name) is { } v ? int.Parse(v, CultureInfo.InvariantCulture) : fallback;

    public float Float(string name, float fallback) => Get(name) is { } v ? float.Parse(v, CultureInfo.InvariantCulture) : fallback;
}

/// <summary>A timed input script for <c>record</c>: one action per line, <c>#</c> comments.</summary>
internal sealed class InputScript
{
    private readonly Queue<(double At, ScriptAction Action)> _queue = new();

    public InputScript(string? path)
    {
        if (path == null)
        {
            return;
        }

        double at = 0;
        foreach (string raw in File.ReadAllLines(path))
        {
            string line = raw.Split('#')[0].Trim();
            if (line.Length == 0)
            {
                continue;
            }

            string[] parts = line.Split(' ', 2, StringSplitOptions.TrimEntries);
            if (parts[0] == "wait")
            {
                at += double.Parse(parts[1], CultureInfo.InvariantCulture);
                continue;
            }

            _queue.Enqueue((at, new ScriptAction(parts[0], parts.Length > 1 ? parts[1] : "")));
        }
    }

    public IEnumerable<ScriptAction> Due(double nowMs)
    {
        while (_queue.Count > 0 && _queue.Peek().At <= nowMs)
        {
            yield return _queue.Dequeue().Action;
        }
    }
}

internal readonly record struct ScriptAction(string Kind, string Arg)
{
    /// <summary>Encodes the action as the bytes the terminal would send the program.</summary>
    public int Encode(PurrTTY.Terminal.Ghostty.GhosttyTerminalSurface surface, Span<byte> buf)
    {
        string[] a = Arg.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        switch (Kind)
        {
            case "text":
                return Encoding.UTF8.GetBytes(Arg, buf);
            case "key":
            {
                var key = Enum.Parse<TerminalKey>(a[0], ignoreCase: true);
                var mods = KeyModifiers.None;
                foreach (string m in a.Skip(1))
                {
                    mods |= Enum.Parse<KeyModifiers>(m, ignoreCase: true);
                }

                int n = surface.EncodeKey(new TerminalKeyEvent(key, KeyAction.Press, mods), buf);
                return n + surface.EncodeKey(new TerminalKeyEvent(key, KeyAction.Release, mods), buf[n..]);
            }
            case "click":
            {
                var button = a.Length > 2 && a[2] == "right" ? MouseButton.Right : MouseButton.Left;
                float x = float.Parse(a[0], CultureInfo.InvariantCulture), y = float.Parse(a[1], CultureInfo.InvariantCulture);
                int n = surface.EncodeMouse(new TerminalMouseEvent { Action = MouseAction.Press, Button = button, X = x, Y = y }, buf);
                return n + surface.EncodeMouse(new TerminalMouseEvent { Action = MouseAction.Release, Button = button, X = x, Y = y }, buf[n..]);
            }
            case "move":
                return surface.EncodeMouse(new TerminalMouseEvent
                {
                    Action = MouseAction.Motion,
                    Button = MouseButton.None,
                    X = float.Parse(a[0], CultureInfo.InvariantCulture),
                    Y = float.Parse(a[1], CultureInfo.InvariantCulture),
                }, buf);
            case "scroll":
                return surface.EncodeMouse(new TerminalMouseEvent
                {
                    Action = MouseAction.Press,
                    Button = a.Length > 2 && a[2] == "up" ? MouseButton.ScrollUp : MouseButton.ScrollDown,
                    X = float.Parse(a[0], CultureInfo.InvariantCulture),
                    Y = float.Parse(a[1], CultureInfo.InvariantCulture),
                }, buf);
            default:
                throw new InvalidDataException($"unknown script action '{Kind}'");
        }
    }
}
