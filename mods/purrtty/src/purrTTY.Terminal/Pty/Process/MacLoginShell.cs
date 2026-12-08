using System.Text;

namespace purrTTY.Core.Terminal.Process;

/// <summary>
///     Starts interactive shells on macOS the way Terminal.app, iTerm2 and Ghostty do, so the
///     shell is a login shell: <c>/etc/zprofile</c> (path_helper), <c>~/.zprofile</c>,
///     <c>~/.zlogin</c> and <c>~/.bash_profile</c> run, as macOS users expect from every terminal.
///     <para>
///     The command is Ghostty's (<c>src/termio/Exec.zig</c>):
///     <c>/usr/bin/login [-q] -flp $USER /bin/bash --noprofile --norc -c "exec -l &lt;shell&gt;"</c>.
///     <c>login(1)</c> also records the session (utmpx) and makes <c>getlogin()</c> right.
///     <c>-f</c> skips authentication, <c>-p</c> keeps the environment (TERM and friends) and
///     <c>-l</c> keeps the working directory, but <c>-l</c> also makes the shell a non-login one,
///     so bash's <c>exec -l</c> starts the real shell with a <c>-</c>-prefixed argv[0].
///     <c>login(1)</c> on macOS 14.3 and earlier looked for <c>.hushlogin</c> in the working
///     directory, so the home directory is checked here and <c>-q</c> passed when it exists.
///     </para>
///     <para>
///     When <c>login(1)</c> or the user name is unavailable, the fallback starts the shell
///     directly with a <c>-</c>-prefixed argv[0], which still makes it a login shell.
///     </para>
/// </summary>
internal static class MacLoginShell
{
    internal const string LoginPath = "/usr/bin/login";
    internal const string BashPath = "/bin/bash";

    /// <summary>Shells that read login startup files when argv[0] starts with '-'.</summary>
    private static readonly HashSet<string> LoginCapableShells = new(StringComparer.Ordinal)
    {
        "sh", "bash", "zsh", "fish", "dash", "ksh", "csh", "tcsh", "ash",
    };

    /// <summary>One process launch.</summary>
    /// <param name="Program">The executable to spawn.</param>
    /// <param name="Arguments">The argument vector after argv[0].</param>
    /// <param name="Argv0">argv[0] for the child.</param>
    internal readonly record struct Launch(string Program, string[] Arguments, string Argv0);

    /// <summary>
    ///     True when this launch is an interactive session of a known shell: no arguments, or
    ///     only flags that do not hand the shell a command or script (no <c>-c</c>, no operand).
    ///     Anything else (e.g. <c>/bin/sh -c script</c>) is a command, not a terminal session,
    ///     and is started unchanged.
    /// </summary>
    internal static bool IsInteractiveShell(string shellPath, IReadOnlyList<string> arguments)
    {
        if (!LoginCapableShells.Contains(Path.GetFileName(shellPath)))
        {
            return false;
        }

        foreach (string argument in arguments)
        {
            if (argument.Length < 2 || argument[0] != '-' || argument == "-c" || argument == "--command"
                || (argument[1] != '-' && argument.IndexOf('c', 1) >= 0))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    ///     Builds the login launch for an interactive shell on macOS, or returns null when the
    ///     launch should start unchanged (not macOS, or not an interactive shell session).
    /// </summary>
    internal static Launch? TryCreate(string shellPath, IReadOnlyList<string> arguments)
    {
        if (!OperatingSystem.IsMacOS() || !IsInteractiveShell(shellPath, arguments))
        {
            return null;
        }

        string? userName = GetUserName();
        if (userName != null && File.Exists(LoginPath) && File.Exists(BashPath))
        {
            return CreateLoginLaunch(shellPath, arguments, userName, HasHushLogin());
        }

        // Fallback: a '-' argv[0] still makes the shell a login shell.
        return new Launch(shellPath, [.. arguments], "-" + Path.GetFileName(shellPath));
    }

    /// <summary>The <c>login(1)</c> argument vector (platform-independent so it can be unit tested).</summary>
    internal static Launch CreateLoginLaunch(
        string shellPath, IReadOnlyList<string> arguments, string userName, bool hushLogin)
    {
        var command = new StringBuilder("exec -l ");
        command.Append(QuoteForShell(shellPath));
        foreach (string argument in arguments)
        {
            command.Append(' ').Append(QuoteForShell(argument));
        }

        var loginArguments = new List<string>(9);
        if (hushLogin)
        {
            loginArguments.Add("-q");
        }

        loginArguments.AddRange(["-flp", userName, BashPath, "--noprofile", "--norc", "-c", command.ToString()]);
        return new Launch(LoginPath, [.. loginArguments], LoginPath);
    }

    /// <summary>POSIX shell single-quoting: <c>'</c> becomes <c>'\''</c>.</summary>
    internal static string QuoteForShell(string value) => "'" + value.Replace("'", "'\\''") + "'";

    private static string? GetUserName()
    {
        try
        {
            // .NET reads this from the passwd entry of the real uid on Unix.
            string name = Environment.UserName;
            return string.IsNullOrEmpty(name) ? null : name;
        }
        catch
        {
            return null;
        }
    }

    private static bool HasHushLogin()
    {
        try
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            return !string.IsNullOrEmpty(home) && File.Exists(Path.Combine(home, ".hushlogin"));
        }
        catch
        {
            return false;
        }
    }
}
