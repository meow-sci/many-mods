using System.Collections;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Text;
using Microsoft.Extensions.Logging;

namespace purrTTY.Core.Terminal.Process;

/// <summary>
///     Allocates a PTY pair and spawns the shell attached to it (Linux + macOS).
///     The child is created with posix_spawnp using POSIX_SPAWN_SETSID plus an
///     addopen of the slave onto stdin. On Linux (glibc, musl) setsid runs before the
///     file actions, so the new session leader acquires the tty as its controlling
///     terminal when it opens it. macOS runs the file actions first, so there the child
///     is started through a <c>/bin/bash</c> shim that reopens the tty as session leader
///     and execs the real program (<see cref="WrapForControllingTerminal"/>). Either way
///     the child gets full job control without any fork/ioctl dance in managed code.
///     Signal dispositions are reset to default in the child (the .NET runtime
///     ignores SIGPIPE process-wide and SIG_IGN survives exec, which would break
///     pipelines inside the spawned shell).
/// </summary>
internal static class UnixPtySpawner
{
    internal readonly record struct SpawnResult(int MasterFd, int Pid, string SlavePath);

    /// <summary>
    ///     Creates the PTY (sized to <paramref name="width"/>×<paramref name="height"/>)
    ///     and spawns <paramref name="shellPath"/> on it. <paramref name="argv0"/> overrides the
    ///     child's argv[0] (default: <paramref name="shellPath"/>). <paramref name="environmentShell"/>
    ///     names the shell the session runs, for the SHELL variable, when <paramref name="shellPath"/>
    ///     is a launcher such as <c>login(1)</c> (default: <paramref name="shellPath"/>).
    /// </summary>
    /// <exception cref="ProcessStartException">PTY allocation or spawn failed</exception>
    internal static SpawnResult Spawn(
        string shellPath,
        string[] arguments,
        string? workingDirectory,
        IDictionary<string, string>? environmentOverrides,
        int width,
        int height,
        ILogger? logger = null,
        string? argv0 = null,
        string? environmentShell = null,
        IReadOnlyCollection<string>? removedEnvironment = null)
    {
        int masterFd = UnixPtyNative.posix_openpt(UnixPtyNative.O_RDWR | UnixPtyNative.O_NOCTTY);
        if (masterFd < 0)
        {
            throw new ProcessStartException(
                $"posix_openpt failed: {Marshal.GetLastPInvokeErrorMessage()}", shellPath);
        }

        try
        {
            // The master must be close-on-exec. Otherwise every later child inherits a copy:
            // this shell, sibling shells, and the relaunched game when KSA restarts itself
            // (Process.Start + Environment.Exit, KSA 5949). A stray copy keeps the pty open
            // after the game dies without StarMapUnload, so the shell never gets its hangup
            // and is orphaned. posix_openpt only portably accepts O_RDWR | O_NOCTTY.
            if (UnixPtyNative.SetCloseOnExec(masterFd) != 0)
            {
                // Not fatal (the terminal works), but abnormal game exits may orphan the shell.
                logger?.LogWarning(
                    "Setting FD_CLOEXEC on the pty master failed: {Error}",
                    Marshal.GetLastPInvokeErrorMessage());
            }

            if (UnixPtyNative.grantpt(masterFd) != 0)
            {
                throw new ProcessStartException(
                    $"grantpt failed: {Marshal.GetLastPInvokeErrorMessage()}", shellPath);
            }

            if (UnixPtyNative.unlockpt(masterFd) != 0)
            {
                throw new ProcessStartException(
                    $"unlockpt failed: {Marshal.GetLastPInvokeErrorMessage()}", shellPath);
            }

            var nameBuffer = new byte[256];
            if (UnixPtyNative.ptsname_r(masterFd, nameBuffer, (nuint)nameBuffer.Length) != 0)
            {
                throw new ProcessStartException(
                    $"ptsname_r failed: {Marshal.GetLastPInvokeErrorMessage()}", shellPath);
            }

            int nameLength = Array.IndexOf(nameBuffer, (byte)0);
            string slavePath = Encoding.UTF8.GetString(nameBuffer, 0, nameLength < 0 ? nameBuffer.Length : nameLength);

            // Size the pty before the child runs so the shell sees the real grid
            // dimensions from its very first ioctl(TIOCGWINSZ). The winsize must be
            // set on a *slave* fd: set on the master before the slave ever opens, it
            // does not stick (openpty() applies it the same way). O_NOCTTY keeps the
            // game process from adopting the tty; the fd is closed right after spawn
            // (posix_spawn returns only after the child's file actions ran, so the
            // child already holds its own slave fds and master EOF still tracks it).
            int slaveFd = -1;
            try
            {
                slaveFd = OpenSlave(slavePath, shellPath);
                var winSize = new UnixPtyNative.WinSize { ws_row = (ushort)height, ws_col = (ushort)width };
                if (UnixPtyNative.WinSizeIoctl(slaveFd, UnixPtyNative.TIOCSWINSZ, ref winSize) != 0)
                {
                    // Not fatal — the shell just starts with default dimensions until
                    // the first Resize — but it must not fail silently.
                    logger?.LogWarning(
                        "Initial TIOCSWINSZ on {Slave} failed: {Error}",
                        slavePath, Marshal.GetLastPInvokeErrorMessage());
                }

                string program = shellPath;
                string childArgv0 = argv0 ?? shellPath;
                string[] childArguments = arguments;
                bool shimmed = false;
                if (OperatingSystem.IsMacOS() && File.Exists(MacCttyShimPath)
                    && ResolveExecutable(shellPath) is { } resolvedProgram)
                {
                    // A program that does not resolve is spawned directly, so posix_spawnp
                    // still reports it as a ProcessStartException.
                    (program, childArgv0, childArguments) =
                        WrapForControllingTerminal(resolvedProgram, childArgv0, arguments, slavePath);
                    shimmed = true;
                }

                int pid = SpawnChild(
                    program, childArgv0, childArguments, workingDirectory, environmentOverrides,
                    removedEnvironment, environmentShell ?? shellPath, slavePath);
                if (shimmed)
                {
                    AwaitControllingTerminal(masterFd, pid, slavePath, logger);
                }

                return new SpawnResult(masterFd, pid, slavePath);
            }
            finally
            {
                if (slaveFd >= 0)
                {
                    UnixPtyNative.close(slaveFd);
                }
            }
        }
        catch
        {
            UnixPtyNative.close(masterFd);
            throw;
        }
    }

    private static int SpawnChild(
        string shellPath,
        string argv0,
        string[] arguments,
        string? workingDirectory,
        IDictionary<string, string>? environmentOverrides,
        IReadOnlyCollection<string>? removedEnvironment,
        string environmentShell,
        string slavePath)
    {
        var fileActionsBuffer = new byte[UnixPtyNative.FileActionsBufferSize];
        var attrBuffer = new byte[UnixPtyNative.SpawnAttrBufferSize];
        var fileActionsHandle = GCHandle.Alloc(fileActionsBuffer, GCHandleType.Pinned);
        var attrHandle = GCHandle.Alloc(attrBuffer, GCHandleType.Pinned);
        IntPtr fileActions = fileActionsHandle.AddrOfPinnedObject();
        IntPtr attr = attrHandle.AddrOfPinnedObject();
        bool fileActionsInit = false;
        bool attrInit = false;

        var nativeStrings = new List<IntPtr>();
        var argvHandle = default(GCHandle);
        var envpHandle = default(GCHandle);

        try
        {
            ThrowIfSpawnError(UnixPtyNative.posix_spawn_file_actions_init(fileActions),
                "posix_spawn_file_actions_init", shellPath);
            fileActionsInit = true;

            if (!string.IsNullOrEmpty(workingDirectory) && Directory.Exists(workingDirectory))
            {
                try
                {
                    ThrowIfSpawnError(
                        UnixPtyNative.posix_spawn_file_actions_addchdir_np(fileActions, NullTerminated(workingDirectory)),
                        "posix_spawn_file_actions_addchdir_np", shellPath);
                }
                catch (EntryPointNotFoundException)
                {
                    // glibc < 2.29: the shell starts in the game's working directory instead.
                }
            }

            // Child: setsid (new session) + open slave as fd 0 → controlling tty, then
            // mirror onto stdout/stderr. The parent never opens the slave, so the only
            // slave fds belong to the child and EOF/EIO on the master tracks its exit.
            ThrowIfSpawnError(
                UnixPtyNative.posix_spawn_file_actions_addopen(fileActions, 0, NullTerminated(slavePath), UnixPtyNative.O_RDWR, 0),
                "posix_spawn_file_actions_addopen", shellPath);
            ThrowIfSpawnError(UnixPtyNative.posix_spawn_file_actions_adddup2(fileActions, 0, 1),
                "posix_spawn_file_actions_adddup2", shellPath);
            ThrowIfSpawnError(UnixPtyNative.posix_spawn_file_actions_adddup2(fileActions, 0, 2),
                "posix_spawn_file_actions_adddup2", shellPath);

            ThrowIfSpawnError(UnixPtyNative.posix_spawnattr_init(attr), "posix_spawnattr_init", shellPath);
            attrInit = true;

            var emptySigset = new byte[UnixPtyNative.SigsetBufferSize];
            var fullSigset = new byte[UnixPtyNative.SigsetBufferSize];
            Array.Fill(fullSigset, (byte)0xFF);
            ThrowIfSpawnError(UnixPtyNative.posix_spawnattr_setsigmask(attr, emptySigset),
                "posix_spawnattr_setsigmask", shellPath);
            ThrowIfSpawnError(UnixPtyNative.posix_spawnattr_setsigdefault(attr, fullSigset),
                "posix_spawnattr_setsigdefault", shellPath);
            ThrowIfSpawnError(
                UnixPtyNative.posix_spawnattr_setflags(attr, (short)(
                    UnixPtyNative.POSIX_SPAWN_SETSID |
                    UnixPtyNative.POSIX_SPAWN_SETSIGDEF |
                    UnixPtyNative.POSIX_SPAWN_SETSIGMASK)),
                "posix_spawnattr_setflags", shellPath);

            IntPtr argv = BuildNativeStringArray(
                [argv0, .. arguments], nativeStrings, out argvHandle);
            IntPtr envp = BuildNativeStringArray(
                BuildEnvironment(environmentOverrides, removedEnvironment, environmentShell), nativeStrings, out envpHandle);

            int rc = UnixPtyNative.posix_spawnp(out int pid, NullTerminated(shellPath), fileActions, attr, argv, envp);
            if (rc != 0)
            {
                throw new ProcessStartException(
                    $"posix_spawnp('{shellPath}') failed: {Marshal.GetPInvokeErrorMessage(rc)}", shellPath);
            }

            return pid;
        }
        finally
        {
            if (fileActionsInit)
            {
                _ = UnixPtyNative.posix_spawn_file_actions_destroy(fileActions);
            }

            if (attrInit)
            {
                _ = UnixPtyNative.posix_spawnattr_destroy(attr);
            }

            fileActionsHandle.Free();
            attrHandle.Free();

            if (argvHandle.IsAllocated)
            {
                argvHandle.Free();
            }

            if (envpHandle.IsAllocated)
            {
                envpHandle.Free();
            }

            foreach (IntPtr ptr in nativeStrings)
            {
                Marshal.FreeCoTaskMem(ptr);
            }
        }
    }

    internal const string MacCttyShimPath = "/bin/bash";

    /// <summary>
    ///     The shim's script: <c>$1</c> is the pty slave, <c>$2</c> the program, <c>$3</c> its
    ///     argv[0] and the rest its arguments. Opening the slave without <c>O_NOCTTY</c> as a
    ///     session leader with no controlling terminal makes it the controlling terminal, and the
    ///     terminal stays after the descriptor closes. <c>exec</c> keeps the pid, so the spawned
    ///     pid is still the session leader and the process the manager tracks and signals.
    /// </summary>
    internal const string MacCttyShimScript =
        "{ : <\"$1\"; } 2>/dev/null; p=$2 a=$3; shift 3; exec -a \"$a\" \"$p\" \"$@\"";

    /// <summary>
    ///     macOS: wraps a launch so the pty becomes the child's controlling terminal. XNU's
    ///     posix_spawn runs the file actions (the addopen of the slave) before
    ///     <c>POSIX_SPAWN_SETSID</c>, while the child still belongs to the game's session, so the
    ///     open does not attach the tty and setsid then leaves the child with none: /dev/tty fails
    ///     with ENXIO ("device not configured", e.g. atuin's search), ^C/^Z signal nothing and
    ///     closing the master sends no SIGHUP. Only the session leader itself can attach a tty
    ///     after setsid, so <c>/bin/bash</c>, which exists on every macOS, does it and then execs
    ///     the real program in place.
    ///     Platform-independent so it can be unit tested.
    /// </summary>
    internal static (string Program, string Argv0, string[] Arguments) WrapForControllingTerminal(
        string program, string argv0, IReadOnlyList<string> arguments, string slavePath)
        => (MacCttyShimPath, MacCttyShimPath,
            ["--noprofile", "--norc", "-c", MacCttyShimScript, "purrTTY", slavePath, program, argv0, .. arguments]);

    /// <summary>
    ///     Returns once the shim has attached the pty (the tty's foreground process group becomes
    ///     the child's, read through the master), so a returned spawn has its controlling terminal
    ///     as on Linux. Without this wait, a master closed before the shim opened the slave (the
    ///     game exiting right after a spawn) would leave the shim blocked in that open forever,
    ///     waiting for a carrier that never comes, and no hangup could reach it. Takes a few ms.
    /// </summary>
    private static void AwaitControllingTerminal(int masterFd, int pid, string slavePath, ILogger? logger)
    {
        var deadline = Environment.TickCount64 + 2_000;
        while (UnixPtyNative.tcgetpgrp(masterFd) != pid)
        {
            if (Environment.TickCount64 >= deadline)
            {
                logger?.LogWarning(
                    "The shell (pid {Pid}) did not take {Slave} as its controlling terminal within 2 s",
                    pid, slavePath);
                return;
            }

            Thread.Sleep(1);
        }
    }

    /// <summary>
    ///     The program as posix_spawnp would find it: a path containing '/' as is, otherwise the
    ///     first executable match on this process's PATH. Null when it does not exist.
    /// </summary>
    [UnsupportedOSPlatform("windows")]
    private static string? ResolveExecutable(string program)
    {
        if (program.Contains('/'))
        {
            return File.Exists(program) ? program : null;
        }

        string? path = Environment.GetEnvironmentVariable("PATH");
        if (string.IsNullOrEmpty(path))
        {
            path = "/usr/bin:/bin";
        }

        foreach (string directory in path.Split(':'))
        {
            string candidate = Path.Combine(directory.Length == 0 ? "." : directory, program);
            if (File.Exists(candidate)
                && (File.GetUnixFileMode(candidate) & (UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute)) != 0)
            {
                return candidate;
            }
        }

        return null;
    }

    private static int OpenSlave(string slavePath, string shellPath)
    {
        int fd = UnixPtyNative.open(NullTerminated(slavePath), UnixPtyNative.O_RDWR | UnixPtyNative.O_NOCTTY);
        if (fd < 0)
        {
            throw new ProcessStartException(
                $"open('{slavePath}') failed: {Marshal.GetLastPInvokeErrorMessage()}", shellPath);
        }

        return fd;
    }

    private static void ThrowIfSpawnError(int rc, string operation, string shellPath)
    {
        if (rc != 0)
        {
            throw new ProcessStartException(
                $"{operation} failed: {Marshal.GetPInvokeErrorMessage(rc)}", shellPath);
        }
    }

    private static byte[] NullTerminated(string value) => Encoding.UTF8.GetBytes(value + "\0");

    /// <summary>
    ///     Builds a NULL-terminated char** from managed strings. The individual UTF-8
    ///     strings are tracked in <paramref name="nativeStrings"/> for caller cleanup;
    ///     the pointer array itself is a pinned managed array.
    /// </summary>
    private static IntPtr BuildNativeStringArray(
        IReadOnlyList<string> values, List<IntPtr> nativeStrings, out GCHandle pinHandle)
    {
        var pointers = new IntPtr[values.Count + 1];
        for (int i = 0; i < values.Count; i++)
        {
            pointers[i] = Marshal.StringToCoTaskMemUTF8(values[i]);
            nativeStrings.Add(pointers[i]);
        }

        pointers[values.Count] = IntPtr.Zero;
        pinHandle = GCHandle.Alloc(pointers, GCHandleType.Pinned);
        return pinHandle.AddrOfPinnedObject();
    }

    private static readonly HashSet<string> KnownShellNames = new(StringComparer.Ordinal)
    {
        "sh", "bash", "zsh", "fish", "dash", "ksh", "csh", "tcsh", "ash", "nu", "elvish", "pwsh",
    };

    /// <summary>
    ///     Parent environment merged with the launch overrides, minus the removed names,
    ///     in "NAME=VALUE" form. SHELL is pointed at the launched program when it is a
    ///     recognized shell (and not explicitly overridden or removed), matching what
    ///     desktop terminal emulators do.
    /// </summary>
    internal static List<string> BuildEnvironment(IDictionary<string, string>? overrides, IReadOnlyCollection<string>? removed, string shellPath)
    {
        var env = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (DictionaryEntry entry in Environment.GetEnvironmentVariables())
        {
            if (entry.Key is string key && key.Length > 0)
            {
                env[key] = entry.Value?.ToString() ?? string.Empty;
            }
        }

        if (overrides != null)
        {
            foreach ((string key, string value) in overrides)
            {
                if (!string.IsNullOrEmpty(key))
                {
                    env[key] = value ?? string.Empty;
                }
            }
        }

        bool shellRemoved = false;
        if (removed != null)
        {
            foreach (string name in removed)
            {
                if (string.IsNullOrEmpty(name))
                {
                    continue;
                }

                env.Remove(name);
                shellRemoved |= name == "SHELL";
            }
        }

        if (!shellRemoved && overrides?.ContainsKey("SHELL") != true && KnownShellNames.Contains(Path.GetFileName(shellPath)))
        {
            env["SHELL"] = shellPath;
        }

        var result = new List<string>(env.Count);
        foreach ((string key, string value) in env)
        {
            result.Add($"{key}={value}");
        }

        return result;
    }
}
