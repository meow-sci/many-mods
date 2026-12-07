using System.Globalization;
using purrTTY.Kfs.Runtime;
using purrTTY.Pty;

namespace purrTTY.Kfs.Commands;

/// <summary>
/// <c>purr pty …</c> (the in-game PTYs: create, list, remove, describe) and <c>purr kfs tty …</c>
/// (the controlled vehicle's controlling PTY). The view sub-commands (<c>attach</c>,
/// <c>detach</c>, <c>open</c>, <c>close</c>) belong to the terminal mod, which adds them through
/// <see cref="ViewCommands"/>; without it they answer that no display is loaded.
/// </summary>
public static class PtyVerbs
{
    /// <summary>The usage line of <c>purr pty</c>.</summary>
    public const string PtyUsage =
        "purr pty new <n> [--size CxR] [--name NAME] [--policy fixed|program] | ls | rm <n> | info <n> | attach <n> <panel> [--view T] | detach <panel> | open <n> [--view T] | close <n>";

    /// <summary>The usage line of <c>purr kfs</c>.</summary>
    public const string KfsUsage = "purr kfs tty [<n> | none]";

    /// <summary>
    /// The display's sub-commands of <c>purr pty</c>: called with the context, the sub-command
    /// and its arguments; true when it handled them. Set by the terminal mod.
    /// </summary>
    public static Func<PurrContext, string, IReadOnlyList<string>, bool>? ViewCommands { get; set; }

    /// <summary>Describes the views of <c>PTY[n]</c> for <c>purr pty info</c> (set by the terminal mod).</summary>
    public static Func<int, string?>? DescribeViews { get; set; }

    internal static void Pty(PurrContext c)
    {
        IReadOnlyList<string> words = c.Words;
        if (words.Count == 0)
        {
            c.Print($"usage: {PtyUsage}");
            return;
        }

        string sub = words[0].ToLowerInvariant();
        IReadOnlyList<string> rest = words.Skip(1).ToList();
        switch (sub)
        {
            case "new" or "create": New(c, rest); return;
            case "ls" or "list": List(c, rest); return;
            case "rm" or "remove": Remove(c, rest); return;
            case "info": Info(c, rest); return;
        }

        if (ViewCommands is { } views && views(c, sub, rest)) return;
        if (sub is "attach" or "detach" or "open" or "close")
        {
            c.Print($"purr pty {sub}: the purrTTY terminal is not loaded, so PTYs have no views");
            return;
        }
        c.Print($"purr pty: unknown sub-command '{words[0]}' (usage: {PtyUsage})");
    }

    internal static void Kfs(PurrContext c)
    {
        IReadOnlyList<string> words = c.Words;
        if (words.Count == 0 || !words[0].Equals("tty", StringComparison.OrdinalIgnoreCase) || words.Count > 2)
        {
            c.Print($"usage: {KfsUsage}");
            return;
        }

        if (c.Host?.ControlledVehicle() is not { } vehicle)
        {
            c.Print("purr kfs tty: no vehicle is controlled");
            return;
        }

        string key = vehicle.VehicleName;
        if (words.Count == 1)
        {
            int bound = KfsTty.ForVehicle(key);
            c.Print(bound == 0
                ? $"{key}: no controlling PTY (programs' x_pty_write(1, …) returns -X_ENOTTY); bind one with: purr kfs tty <n>"
                : $"{key}: controlling PTY is PTY[{bound}]{(PtyRegistry.Shared.Find(bound) is null ? " (it does not exist yet: purr pty new " + bound + ")" : "")}");
            return;
        }

        if (words[1].Equals("none", StringComparison.OrdinalIgnoreCase) || words[1] == "0")
        {
            KfsTty.BindVehicle(key, 0);
            c.Print($"{key}: no controlling PTY now");
            return;
        }

        if (!TryId(c, "kfs tty", words[1], out int id)) return;
        KfsTty.BindVehicle(key, id);
        c.Print(PtyRegistry.Shared.Find(id) is null
            ? $"{key}: controlling PTY is PTY[{id}], which does not exist yet: create it with purr pty new {id} (a program can also create it with x_pty_open({id}, X_PTY_CREATE))"
            : $"{key}: controlling PTY is PTY[{id}]; descriptors 0, 1 and 2 of its programs are that PTY");
    }

    private static void New(PurrContext c, IReadOnlyList<string> args)
    {
        if (args.Count == 0 || !TryId(c, "pty new", args[0], out int id)) return;
        int cols = PtyRegistry.DefaultCols, rows = PtyRegistry.DefaultRows;
        string? name = null;
        var policy = PtySizePolicy.Fixed;
        for (int i = 1; i < args.Count; i++)
        {
            string option = args[i].ToLowerInvariant();
            string? value = i + 1 < args.Count ? args[i + 1] : null;
            switch (option)
            {
                case "--size" when value is not null && TryParseSize(value, out cols, out rows):
                    i++;
                    break;
                case "--name" when value is not null:
                    name = value;
                    i++;
                    break;
                case "--policy" when value is not null && value.ToLowerInvariant() is "fixed" or "program":
                    policy = value.Equals("program", StringComparison.OrdinalIgnoreCase) ? PtySizePolicy.Program : PtySizePolicy.Fixed;
                    i++;
                    break;
                default:
                    c.Print($"purr pty new: cannot use '{args[i]}'{(value is null ? "" : " " + value)} (usage: purr pty new <n> [--size CxR] [--name NAME] [--policy fixed|program])");
                    return;
            }
        }

        if (cols < GamePty.MinCols || cols > GamePty.MaxCols || rows < GamePty.MinRows || rows > GamePty.MaxRows)
        {
            c.Print($"purr pty new: a PTY is {GamePty.MinCols}-{GamePty.MaxCols} columns by {GamePty.MinRows}-{GamePty.MaxRows} rows");
            return;
        }

        if (PtyRegistry.Shared.Find(id) is not null)
        {
            c.Print($"purr pty new: PTY[{id}] exists (purr pty rm {id} first)");
            return;
        }

        GamePty pty = PtyRegistry.Shared.Create(id, cols, rows, name, policy);
        c.Print($"PTY[{id}] created: {pty.Cols}x{pty.Rows}, size {Policy(pty.Policy)}. Show it: purr pty open {id} (window) or purr pty attach {id} <panel>; bind it: purr kfs tty {id}");
    }

    private static void List(PurrContext c, IReadOnlyList<string> args)
    {
        if (args.Count != 0)
        {
            c.Print("purr pty ls: no arguments");
            return;
        }

        IReadOnlyList<GamePty> all = PtyRegistry.Shared.All;
        if (all.Count == 0) c.Print("no PTYs (create one: purr pty new 1 --size 40x12)");
        foreach (GamePty pty in all) c.Print(Line(pty));
        foreach ((string vehicle, int id) in KfsTty.VehicleBindings) c.Print($"  {vehicle} -> PTY[{id}]");
    }

    private static void Remove(PurrContext c, IReadOnlyList<string> args)
    {
        if (args.Count != 1 || !TryId(c, "pty rm", args[0], out int id)) return;
        c.Print(PtyRegistry.Shared.Remove(id)
            ? $"PTY[{id}] removed: its programs' PTY calls fail from now on and its views show it is gone"
            : $"purr pty rm: there is no PTY[{id}]");
    }

    private static void Info(PurrContext c, IReadOnlyList<string> args)
    {
        if (args.Count != 1 || !TryId(c, "pty info", args[0], out int id)) return;
        if (PtyRegistry.Shared.Find(id) is not { } pty)
        {
            c.Print($"purr pty info: there is no PTY[{id}]");
            return;
        }

        c.Print(Line(pty));
        var n = pty.Counters;
        PtyModeScanner m = pty.Modes;
        c.Print($"  flags {Flags(pty.Flags)}; program modes: focus events {(m.Focus ? "on" : "off")}, resize reports {(m.Resize ? "on" : "off")}, view tags {(m.Views ? "on" : "off")}");
        c.Print($"  bytes out {n.Out} (dropped {n.DroppedOut}), in {n.In} (dropped {n.DroppedIn}); hangups {n.Hangups}; waiting: {pty.InputAvailable} B input, {GamePty.StdoutCapacity - pty.OutputFree} B output");
        if (pty.HasCarrier) c.Print($"  last program call {pty.SlaveIdleMs} ms ago");
        if (DescribeViews?.Invoke(id) is { } views) c.Print($"  views: {views}");
    }

    private static string Line(GamePty pty)
    {
        string name = pty.Name == $"PTY[{pty.Id}]" ? "" : $" \"{pty.Name}\"";
        string program = pty.HasCarrier ? $"program attached ({pty.OpenCount} open)" : "no program";
        return $"PTY[{pty.Id}]{name} {pty.Cols}x{pty.Rows} {Policy(pty.Policy)}: {program}, {pty.Views} view(s){(pty.FocusedViews > 0 ? ", focused" : "")}";
    }

    private static string Policy(PtySizePolicy policy) => policy == PtySizePolicy.Program ? "set by the program" : "fixed";

    private static string Flags(PtyFlags flags)
    {
        if (flags == 0) return "raw";
        var parts = new List<string>();
        if ((flags & PtyFlags.Onlcr) != 0) parts.Add("onlcr");
        if ((flags & PtyFlags.Isig) != 0) parts.Add("isig");
        if ((flags & PtyFlags.Icanon) != 0) parts.Add("icanon");
        if ((flags & PtyFlags.Echo) != 0) parts.Add("echo");
        return string.Join(' ', parts);
    }

    /// <summary>Parses a PTY number (1..255), printing why not.</summary>
    public static bool TryId(PurrContext c, string verb, string text, out int id)
    {
        ArgumentNullException.ThrowIfNull(c);
        if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out id) && id >= 1 && id <= PtyRegistry.MaxId) return true;
        c.Print($"purr {verb}: '{text}' is not a PTY number (1-{PtyRegistry.MaxId})");
        return false;
    }

    /// <summary>Parses <c>CxR</c> (<c>40x12</c>).</summary>
    public static bool TryParseSize(string text, out int cols, out int rows)
    {
        cols = rows = 0;
        int x = text.IndexOfAny(['x', 'X']);
        return x > 0
            && int.TryParse(text.AsSpan(0, x), NumberStyles.None, CultureInfo.InvariantCulture, out cols)
            && int.TryParse(text.AsSpan(x + 1), NumberStyles.None, CultureInfo.InvariantCulture, out rows);
    }
}
