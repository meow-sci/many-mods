using System.Text.RegularExpressions;
using NUnit.Framework;
using purrTTY.Core.Terminal;
using purrTTY.Core.Terminal.Process;

namespace PurrTTY.Terminal.Tests;

/// <summary>
/// macOS login-shell launch (<see cref="MacLoginShell"/>): the login(1) argument vector on
/// every platform, and on macOS a real interactive zsh started by <see cref="UnixProcessManager"/>
/// that must be a login shell and must die when the session is stopped.
/// </summary>
[TestFixture]
[NonParallelizable]
public sealed class MacLoginShellTests
{
    [Test]
    public void CreateLoginLaunch_MatchesGhosttyCommand()
    {
        var launch = MacLoginShell.CreateLoginLaunch("/bin/zsh", [], "meow", hushLogin: false);

        Assert.That(launch.Program, Is.EqualTo("/usr/bin/login"));
        Assert.That(launch.Argv0, Is.EqualTo("/usr/bin/login"));
        Assert.That(launch.Arguments, Is.EqualTo(new[]
        {
            "-flp", "meow", "/bin/bash", "--noprofile", "--norc", "-c", "exec -l '/bin/zsh'",
        }));
    }

    [Test]
    public void CreateLoginLaunch_HushLogin_AddsQuietFlag_AndQuotesArguments()
    {
        var launch = MacLoginShell.CreateLoginLaunch(
            "/opt/my shells/fish", ["--private", "-it's"], "meow", hushLogin: true);

        Assert.That(launch.Arguments[0], Is.EqualTo("-q"));
        Assert.That(launch.Arguments[1], Is.EqualTo("-flp"));
        Assert.That(launch.Arguments[^1], Is.EqualTo("exec -l '/opt/my shells/fish' '--private' '-it'\\''s'"));
    }

    [TestCase("/bin/zsh", new string[0], true)]
    [TestCase("/bin/bash", new[] { "-l" }, true)]
    [TestCase("/bin/bash", new[] { "--login", "-i" }, true)]
    [TestCase("/bin/bash", new[] { "--norc" }, true)]
    [TestCase("/bin/sh", new[] { "-c", "echo hi" }, false)]
    [TestCase("/bin/zsh", new[] { "-ic", "echo hi" }, false)]
    [TestCase("/bin/zsh", new[] { "script.zsh" }, false)]
    [TestCase("/usr/local/bin/nu", new string[0], false)]
    [TestCase("/usr/bin/python3", new string[0], false)]
    public void IsInteractiveShell(string shell, string[] arguments, bool expected)
        => Assert.That(MacLoginShell.IsInteractiveShell(shell, arguments), Is.EqualTo(expected));

    [Test]
    public void TryCreate_LeavesCommandsUnchanged()
        => Assert.That(MacLoginShell.TryCreate("/bin/sh", ["-c", "true"]), Is.Null);

    [Test]
    public async Task MacOS_InteractiveZsh_IsLoginShell_AndStopKillsIt()
    {
        if (!OperatingSystem.IsMacOS() || !File.Exists("/bin/zsh"))
        {
            Assert.Ignore("macOS only");
        }

        using var manager = new UnixProcessManager();
        var output = new System.Text.StringBuilder();
        var outputLock = new object();
        var exited = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        manager.DataReceived += (_, e) =>
        {
            lock (outputLock)
            {
                output.Append(System.Text.Encoding.UTF8.GetString(e.Data.Span));
            }
        };
        manager.ProcessExited += (_, e) => exited.TrySetResult(e.ExitCode);

        string Output()
        {
            lock (outputLock)
            {
                return output.ToString();
            }
        }

        async Task<Match> WaitFor(Regex pattern)
        {
            var deadline = DateTime.UtcNow.AddSeconds(20);
            while (DateTime.UtcNow < deadline)
            {
                Match match = pattern.Match(Output());
                if (match.Success)
                {
                    return match;
                }

                await Task.Delay(50);
            }

            Assert.Fail($"Timed out waiting for {pattern}. Output so far: {Output()}");
            return null!;
        }

        await manager.StartAsync(ProcessLaunchOptions.CreateCustom("/bin/zsh"));

        // Arithmetic keeps the pty's echo of the typed line from matching.
        manager.Write("[[ -o login ]] && echo PURR-LOGIN-$((40+2)) A0=$0 PID=$$\n");
        Match login = await WaitFor(new Regex(@"PURR-LOGIN-42 A0=(\S+) PID=(\d+)"));
        // bash's `exec -l '/bin/zsh'` prefixes the path as given, so argv[0] is "-/bin/zsh";
        // the leading '-' is what makes zsh a login shell (`-o login` above).
        Assert.That(login.Groups[1].Value, Is.EqualTo("-/bin/zsh"));
        int shellPid = int.Parse(login.Groups[2].Value);
        Assert.That(shellPid, Is.Not.EqualTo(manager.ProcessId), "zsh should run under login(1)");

        // The pty must be the controlling terminal through login(1) too: atuin's up-arrow
        // search opens /dev/tty and failed with "device not configured" (ENXIO).
        manager.Write(": </dev/tty && echo PURR-CTTY-$((40+2))\n");
        await WaitFor(new Regex(@"PURR-CTTY-42"));

        await manager.StopAsync();
        await exited.Task.WaitAsync(TimeSpan.FromSeconds(10));

        bool shellGone = false;
        var goneDeadline = DateTime.UtcNow.AddSeconds(5);
        while (!shellGone && DateTime.UtcNow < goneDeadline)
        {
            shellGone = UnixPtyNative.kill(shellPid, 0) != 0;
            if (!shellGone)
            {
                await Task.Delay(50);
            }
        }

        Assert.That(shellGone, Is.True, $"zsh pid {shellPid} survived StopAsync");
    }
}
