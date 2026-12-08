using System.Text;
using NUnit.Framework;
using purrTTY.Core.Terminal;
using purrTTY.Core.Terminal.Process;

namespace PurrTTY.Terminal.Tests;

/// <summary>
/// Integration tests for the POSIX pty backend (<see cref="UnixProcessManager"/>):
/// real /bin/sh children on a real pty. These run on macOS (dev) and linux-x64 (CI)
/// and are skipped on Windows — together with the Windows manual testing this is the
/// cross-platform coverage for shell launching.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class UnixProcessManagerTests
{
    [SetUp]
    public void SkipOnWindows()
    {
        if (OperatingSystem.IsWindows())
        {
            // POSIX pty backend is Linux/macOS only - skip silently
            Assert.Ignore();
        }
    }

    private sealed class Harness : IDisposable
    {
        public UnixProcessManager Manager { get; } = new();
        public TaskCompletionSource<int> Exited { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        private readonly StringBuilder _output = new();
        private readonly object _outputLock = new();

        public Harness()
        {
            Manager.DataReceived += (_, e) =>
            {
                lock (_outputLock)
                {
                    _output.Append(Encoding.UTF8.GetString(e.Data.Span));
                }
            };
            Manager.ProcessExited += (_, e) => Exited.TrySetResult(e.ExitCode);
        }

        public string Output
        {
            get
            {
                lock (_outputLock)
                {
                    return _output.ToString();
                }
            }
        }

        public async Task WaitForOutput(string fragment, int timeoutMs = 10_000)
        {
            var deadline = DateTime.UtcNow.AddMilliseconds(timeoutMs);
            while (DateTime.UtcNow < deadline)
            {
                if (Output.Contains(fragment))
                {
                    return;
                }

                await Task.Delay(25);
            }

            Assert.Fail($"Timed out waiting for output containing '{fragment}'. Output so far: {Output}");
        }

        public void Dispose() => Manager.Dispose();
    }

    private static ProcessLaunchOptions ShOptions(string script)
        => ProcessLaunchOptions.CreateCustom("/bin/sh", "-c", script);

    /// <summary>
    ///     For controlling-terminal tests: <c>/bin/dash</c> where it exists (macOS, and /bin/sh on
    ///     Debian/Ubuntu). macOS's /bin/sh is bash, which opens the tty itself at startup and so
    ///     acquires it even when the spawn did not, hiding the bug these tests guard.
    /// </summary>
    private static ProcessLaunchOptions CttyProbeOptions(string script)
        => ProcessLaunchOptions.CreateCustom(File.Exists("/bin/dash") ? "/bin/dash" : "/bin/sh", "-c", script);

    [Test]
    public async Task RunsCommand_CapturesOutput_AndExitCode()
    {
        using var harness = new Harness();
        await harness.Manager.StartAsync(ShOptions("echo purr-$((20+3)); exit 7"));

        await harness.WaitForOutput("purr-23");
        int exitCode = await harness.Exited.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.That(exitCode, Is.EqualTo(7));
        Assert.That(harness.Manager.IsRunning, Is.False);
        Assert.That(harness.Manager.ExitCode, Is.EqualTo(7));
    }

    [Test]
    public async Task Write_RoundTripsThroughPty_AndStopKillsChild()
    {
        using var harness = new Harness();
        await harness.Manager.StartAsync(ShOptions("cat"));
        Assert.That(harness.Manager.IsRunning, Is.True);
        Assert.That(harness.Manager.ProcessId, Is.Not.Null);

        harness.Manager.Write("meow\n");
        // pty echo + cat's own output both come back on the master
        await harness.WaitForOutput("meow");

        await harness.Manager.StopAsync();
        Assert.That(harness.Manager.IsRunning, Is.False);
        await harness.Exited.Task.WaitAsync(TimeSpan.FromSeconds(10));
    }

    // Prints the PTY's winsize (rows cols xpixel ypixel), once on start and once per SIGWINCH.
    private const string WinsizeProbe =
        "import fcntl,termios,struct,signal,sys,time\n" +
        "def p(*_):\n" +
        "  r=struct.unpack('HHHH',fcntl.ioctl(0,termios.TIOCGWINSZ,b'\\0'*8)); print('ws=%d,%d,%d,%d;'%r, flush=True)\n" +
        "signal.signal(signal.SIGWINCH,p); p()\n" +
        "time.sleep(10)\n";

    private static string? Python3()
        => new[] { "/usr/bin/python3", "/opt/homebrew/bin/python3", "/usr/local/bin/python3" }.FirstOrDefault(File.Exists);

    [Test]
    public async Task InitialWinsize_CarriesThePixelSize_WhenTheCellSizeIsKnown()
    {
        string python = Python3() ?? "";
        if (python.Length == 0)
        {
            Assert.Ignore("python3 not found");
        }

        using var harness = new Harness();
        var options = ProcessLaunchOptions.CreateCustom(python, "-c", WinsizeProbe);
        options.InitialWidth = 100;
        options.InitialHeight = 30;
        options.InitialCellPixelWidth = 9;
        options.InitialCellPixelHeight = 19;
        await harness.Manager.StartAsync(options);

        await harness.WaitForOutput("ws=30,100,900,570;");

        // Resizing with a cell size updates the pixels; a cols/rows-only resize keeps the cell size.
        harness.Manager.Resize(80, 20, 10, 21);
        await harness.WaitForOutput("ws=20,80,800,420;");
        harness.Manager.Resize(40, 10);
        await harness.WaitForOutput("ws=10,40,400,210;");
        await harness.Manager.StopAsync();
    }

    [Test]
    public async Task InitialWinsize_IsAppliedBeforeShellStarts()
    {
        using var harness = new Harness();
        var options = ShOptions("stty size");
        options.InitialWidth = 101;
        options.InitialHeight = 31;
        await harness.Manager.StartAsync(options);

        await harness.WaitForOutput("31 101");
    }

    [Test]
    public async Task WorkingDirectory_IsApplied()
    {
        string dir = Directory.CreateTempSubdirectory("purrtty-pty-test").FullName;
        try
        {
            using var harness = new Harness();
            var options = ShOptions("pwd");
            options.WorkingDirectory = dir;
            await harness.Manager.StartAsync(options);

            // Compare by basename: macOS temp paths traverse symlinks (/var → /private/var)
            await harness.WaitForOutput(Path.GetFileName(dir));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Test]
    public async Task Pty_IsTheControllingTerminal_SoDevTtyOpens()
    {
        // Full-screen tools such as atuin, fzf, sudo and ssh open /dev/tty, which only works when
        // the pty is the session's controlling terminal (ENXIO, "device not configured", otherwise).
        // `tty` alone is not enough: it is ttyname(0) and succeeds without a controlling terminal.
        using var harness = new Harness();
        await harness.Manager.StartAsync(CttyProbeOptions(
            "tty >/dev/null && echo tty-ok-$((1+1)); : </dev/tty && echo ctty-ok-$((2+2)); exit 0"));

        await harness.WaitForOutput("tty-ok-2");
        await harness.WaitForOutput("ctty-ok-4");
    }

    [Test]
    public void MacControllingTerminalShim_ExecsTheProgramWithItsArgv0()
    {
        var (program, argv0, arguments) = UnixPtySpawner.WrapForControllingTerminal(
            "/usr/bin/login", "/usr/bin/login", ["-flp", "meow"], "/dev/ttys004");

        Assert.That(program, Is.EqualTo("/bin/bash"));
        Assert.That(argv0, Is.EqualTo("/bin/bash"));
        Assert.That(arguments, Is.EqualTo(new[]
        {
            "--noprofile", "--norc", "-c", UnixPtySpawner.MacCttyShimScript, "purrTTY",
            "/dev/ttys004", "/usr/bin/login", "/usr/bin/login", "-flp", "meow",
        }));
    }

    [Test]
    public async Task CtrlC_InterruptsTheForegroundProcessGroup()
    {
        // ^C becomes SIGINT only for the foreground process group of the pty's session, which
        // needs the pty to be the controlling terminal.
        using var harness = new Harness();
        await harness.Manager.StartAsync(CttyProbeOptions(
            "trap 'echo got-int-$((3+3)); exit 3' INT; echo ready-$((4+4)); while :; do sleep 0.1; done"));
        await harness.WaitForOutput("ready-8");

        harness.Manager.Write("\u0003");

        await harness.WaitForOutput("got-int-6");
        int exitCode = await harness.Exited.Task.WaitAsync(TimeSpan.FromSeconds(10));
        Assert.That(exitCode, Is.EqualTo(3));
    }

    [Test]
    public async Task Resize_WhileRunning_DoesNotThrow()
    {
        using var harness = new Harness();
        await harness.Manager.StartAsync(ShOptions("cat"));

        Assert.DoesNotThrow(() => harness.Manager.Resize(120, 40));

        await harness.Manager.StopAsync();
    }

    [Test]
    public async Task AutoShell_ResolvesAndRuns()
    {
        using var harness = new Harness();
        // Auto resolves $SHELL or zsh/bash/sh; launch interactively-less by feeding exit
        await harness.Manager.StartAsync(ProcessLaunchOptions.CreateDefault());
        Assert.That(harness.Manager.IsRunning, Is.True);

        harness.Manager.Write("exit 0\n");
        int exitCode = await harness.Exited.Task.WaitAsync(TimeSpan.FromSeconds(15));
        Assert.That(exitCode, Is.EqualTo(0));
    }

    [Test]
    public async Task ClosingMaster_WithoutStop_HangsUpShell()
    {
        // Simulates the game process dying without StarMapUnload (KSA 5949 relaunches itself
        // via Process.Start + Environment.Exit when a system switch would run out of VRAM):
        // the kernel closes our pty master and the shell must get a hangup. That only happens
        // if no child holds its own copy of the master, i.e. the master is close-on-exec.
        const int WNOHANG = 1; // same value on Linux and macOS
        var spawn = UnixPtySpawner.Spawn("/bin/sh", ["-c", "cat"], null, null, 80, 24);
        bool masterClosed = false;
        try
        {
            UnixPtyNative.close(spawn.MasterFd);
            masterClosed = true;

            bool exited = false;
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (!exited && DateTime.UtcNow < deadline)
            {
                exited = UnixPtyNative.waitpid(spawn.Pid, out _, WNOHANG) == spawn.Pid;
                if (!exited)
                {
                    await Task.Delay(25);
                }
            }

            Assert.That(exited, Is.True,
                "shell kept running after its pty master closed (a child inherited a copy of the master)");
        }
        finally
        {
            if (!masterClosed)
            {
                UnixPtyNative.close(spawn.MasterFd);
            }

            // On failure the shell is still alive: kill its session and reap it.
            if (UnixPtyNative.waitpid(spawn.Pid, out _, WNOHANG) == 0)
            {
                UnixPtyNative.kill(-spawn.Pid, UnixPtyNative.SIGKILL);
                UnixPtyNative.waitpid(spawn.Pid, out _, 0);
            }
        }
    }

    [Test]
    public void UnixShellDetector_FindsAtLeastOneShell_WithDefaultFirst()
    {
        var shells = UnixShellDetector.GetInstalledShells(forceRefresh: true);
        Assert.That(shells, Is.Not.Empty);
        Assert.That(shells.Select(s => s.Path), Is.All.Matches<string>(File.Exists));

        if (Environment.GetEnvironmentVariable("SHELL") is { Length: > 0 } shell && File.Exists(shell))
        {
            Assert.That(shells[0].IsDefault, Is.True);
        }
    }
}
