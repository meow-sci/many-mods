using System.Text;
using NUnit.Framework;
using purrTTY.Kfs.Commands;
using purrTTY.Kfs.Runtime;
using purrTTY.Kfs.Testing;
using purrTTY.Pty;

namespace purrTTY.Kfs.Tests.Runtime;

/// <summary>
/// <c>purr pty</c> and <c>purr kfs tty</c> with a simulated console host, and phase 3's acceptance:
/// a few lines of kC print coloured text on the PTY the player bound to the vehicle.
/// </summary>
[TestFixture]
public sealed class PtyVerbTests : RuntimeFixture
{
    [SetUp]
    public void Fresh()
    {
        PtyRegistry.Shared.Clear();
        KfsTty.Clear();
    }

    [TearDown]
    public void Forget()
    {
        PtyServices.CloseAll();
        PtyRegistry.Shared.Clear();
        KfsTty.Clear();
        KfsTty.VehicleKeyOf = null;
        PtyVerbs.ViewCommands = null;
    }

    private static List<string> Run(SimConsoleHost host, string args)
    {
        host.Lines.Clear();
        PurrConsole.Run(args, host);
        return host.Lines;
    }

    [Test]
    public void New_ls_info_rm()
    {
        var host = new SimConsoleHost();
        Assert.That(Run(host, "pty ls"), Is.EqualTo(new[] { "no PTYs (create one: purr pty new 1 --size 40x12)" }));
        Assert.That(Run(host, "pty new 1 --size 40x12 --name lights")[0], Does.StartWith("PTY[1] created: 40x12, size fixed."));
        Assert.That(Run(host, "pty new 2 --policy program")[0], Does.StartWith("PTY[2] created: 80x24, size set by the program."));
        Assert.That(Run(host, "pty new 1")[0], Is.EqualTo("purr pty new: PTY[1] exists (purr pty rm 1 first)"));
        Assert.That(Run(host, "pty new 3 --size 900x2")[0], Does.StartWith("purr pty new: a PTY is 8-400 columns"));
        Assert.That(Run(host, "pty new 0")[0], Is.EqualTo("purr pty new: '0' is not a PTY number (1-255)"));
        Assert.That(Run(host, "pty new 3 --colour red")[0], Does.StartWith("purr pty new: cannot use '--colour' red"));

        Assert.That(Run(host, "pty ls"), Is.EqualTo(new[]
        {
            "PTY[1] \"lights\" 40x12 fixed: no program, 0 view(s)",
            "PTY[2] 80x24 set by the program: no program, 0 view(s)",
        }));

        PtyRegistry.Shared.Find(1)!.SlaveOpen();
        List<string> info = Run(host, "pty info 1");
        Assert.That(info[0], Is.EqualTo("PTY[1] \"lights\" 40x12 fixed: program attached (1 open), 0 view(s)"));
        Assert.That(info[1], Is.EqualTo("  flags onlcr; program modes: focus events off, resize reports off, view tags off"));

        Assert.That(Run(host, "pty rm 2")[0], Does.StartWith("PTY[2] removed"));
        Assert.That(Run(host, "pty rm 2")[0], Is.EqualTo("purr pty rm: there is no PTY[2]"));
        Assert.That(Run(host, "pty open 1")[0], Is.EqualTo("purr pty open: the purrTTY terminal is not loaded, so PTYs have no views"));
        Assert.That(Run(host, "pty frobnicate")[0], Does.StartWith("purr pty: unknown sub-command 'frobnicate'"));
    }

    [Test]
    public void The_display_adds_the_view_sub_commands()
    {
        var host = new SimConsoleHost();
        string? seen = null;
        PtyVerbs.ViewCommands = (c, sub, args) =>
        {
            if (sub != "open") return false;
            seen = string.Join(",", args);
            c.Print("opened");
            return true;
        };
        Assert.That(Run(host, "pty open 4 --view 2"), Is.EqualTo(new[] { "opened" }));
        Assert.That(seen, Is.EqualTo("4,--view,2"));
        Assert.That(Run(host, "pty attach 1 x")[0], Does.StartWith("purr pty attach: the purrTTY terminal is not loaded"));
    }

    [Test]
    public void Kfs_tty_binds_the_controlled_vehicle_and_a_running_program_follows()
    {
        using SimVehicle v = Vehicle(name: "tty-sim");
        KfsTty.VehicleKeyOf = c => ReferenceEquals(c, v.Computer) ? "tty-sim" : null;
        var host = new SimConsoleHost().Control(v);

        Assert.That(Run(host, "kfs tty")[0], Does.StartWith("tty-sim: no controlling PTY"));
        Assert.That(Run(host, "kfs tty 1")[0], Does.StartWith("tty-sim: controlling PTY is PTY[1], which does not exist yet"));
        Assert.That(Run(host, "kfs")[0], Is.EqualTo($"usage: {PtyVerbs.KfsUsage}"));

        // Hello world, phase 3's acceptance: the program prints coloured text on its stdout.
        v.LoadKc(Kc.Ticked("""
            if (k == 0u) { kfs_logf("w %d", x_pty_write(1u, "\x1b[32mhello\x1b[0m world\n", 21u)); }
            """));
        v.Run(0.2);
        Assert.That(v.LogText, Does.Contain($"w {-(int)PtyError.NotATty}"), "PTY[1] does not exist yet: " + v.Dump());

        Run(host, "pty new 1 --size 40x12");
        v.Stop();
        v.Run(0.1);
        v.Start();
        v.Run(0.2);
        Assert.That(v.LogText, Does.Contain("w 21"), v.Dump());
        GamePty pty = PtyRegistry.Shared.Find(1)!;
        var buffer = new byte[256];
        Assert.That(Encoding.ASCII.GetString(buffer, 0, pty.DrainOutput(buffer)), Is.EqualTo("\u001b[32mhello\u001b[0m world\r\n"));
        Assert.That(Run(host, "kfs tty")[0], Is.EqualTo("tty-sim: controlling PTY is PTY[1]"));

        Assert.That(Run(host, "kfs tty none")[0], Is.EqualTo("tty-sim: no controlling PTY now"));
        Assert.That(KfsTty.ForVehicle("tty-sim"), Is.EqualTo(0));
    }
}
