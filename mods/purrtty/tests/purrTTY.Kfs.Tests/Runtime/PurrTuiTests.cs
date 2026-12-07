using NUnit.Framework;
using KSA.Kfs.KC;
using purrTTY.Kfs.Catalog;
using purrTTY.Kfs.Runtime;
using purrTTY.Kfs.Testing;
using purrTTY.Pty;

namespace purrTTY.Kfs.Tests.Runtime;

/// <summary>
/// <c>&lt;purrtui.h&gt;</c> compiled and run by the game's kC compiler and VM: its parser turns the
/// bytes a PTY delivers (keys, SGR mouse, size reports, focus events, view tags) into events, its
/// output helpers write what they say, and it is registered with <c>&lt;purrtty.h&gt;</c>.
/// </summary>
[TestFixture]
public sealed class PurrTuiTests : RuntimeFixture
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
    }

    [Test]
    public void The_header_is_registered_next_to_purrtty_h()
    {
        Assert.That(SystemHeaders.Files[PurrTui.HeaderName], Is.EqualTo(PurrTui.Header));
        Assert.That(PurrTui.Header, Does.Contain("#include <purrtty.h>").And.Contain("uint32_t tui_feed(tui_parser *p, uint32_t b)"));
        Assert.That(PurrTui.Header.Replace("\r\n", "", StringComparison.Ordinal), Does.Not.Contain("\n"), "CRLF, as the game's headers");
    }

    [Test]
    public void Tui_feed_turns_input_into_events()
    {
        GamePty pty = PtyRegistry.Shared.Create(1, 40, 12);
        using SimVehicle v = Vehicle(name: "tui-parse");
        KfsTty.BindComputer(v.Computer, 1);
        // The log takes a few lines a second: events are queued and logged one a tick.
        v.LoadKc(Kc.Ticked("""
            if (k == 0u) { tui_lit(1u, "\x1b[?7700h"); }
            uint8_t buf[64];
            int32_t n = x_pty_read(0u, buf, 64u);
            for (uint32_t i = 0u; i < 64u; i++) {
                if ((int32_t)i >= n) break;
                uint32_t e = tui_feed(&p, (uint32_t)buf[i]);
                if (e != TUI_NONE && queued < 16u) {
                    q[queued][0] = e; q[queued][1] = p.key; q[queued][2] = p.mods; q[queued][3] = p.button;
                    q[queued][4] = p.row * 100u + p.col; q[queued][5] = p.rows * 1000u + p.cols; q[queued][6] = p.view; q[queued][7] = p.focused;
                    queued = queued + 1u;
                }
            }
            if (tui_flush(&p) != TUI_NONE && queued < 16u) { q[queued][0] = 99u; q[queued][1] = p.key; queued = queued + 1u; }
            if (shown < queued) {
                uint32_t j = shown;
                kfs_logf("e%u k%u m%u b%u at%u size%u v%u f%u", q[j][0], q[j][1], q[j][2], q[j][3], q[j][4], q[j][5], q[j][6], q[j][7]);
                shown = shown + 1u;
            }
            """, globals: "#include <purrtui.h>\ntui_parser p;\nuint32_t q[16][8];\nuint32_t queued;\nuint32_t shown;"));
        v.Run(0.15);
        Assert.That(pty.HasCarrier, Is.True, v.Dump());
        var drain = new byte[64];
        pty.DrainOutput(drain);   // the program's ?7700h: view tags on

        pty.MasterInput("a\u001b[A\u001b[1;5C\u001b[3~"u8, 1);
        pty.MasterInput("\u001b[<0;7;3M\u001b[<0;7;3m\u001b[<32;8;3M\u001b[<64;1;1M"u8, 2);
        pty.MasterReply("\u001b[48;20;60;400;600t\u001b[I"u8);
        v.Run(0.5);   // 64 bytes a tick
        pty.MasterInput("\u001b"u8, 2);
        v.Run(1.5);

        string[] events = v.LogText.Where(l => l.StartsWith('e')).ToArray();
        Assert.That(events, Is.EqualTo(new[]
        {
            "e6 k0 m0 b0 at0 size0 v1 f0",          // view tag 1
            "e1 k97 m0 b0 at0 size0 v1 f0",         // a
            "e1 k257 m0 b0 at0 size0 v1 f0",        // Up
            "e1 k259 m4 b0 at0 size0 v1 f0",        // Ctrl+Right
            "e1 k264 m0 b0 at0 size0 v1 f0",        // Delete
            "e6 k264 m0 b0 at0 size0 v2 f0",        // view tag 2
            "e2 k264 m0 b1 at307 size0 v2 f0",        // left press at row 3, column 7
            "e3 k264 m0 b1 at307 size0 v2 f0",        // its release
            "e4 k264 m0 b1 at308 size0 v2 f0",        // drag to column 8
            "e2 k264 m0 b4 at101 size0 v2 f0",        // wheel up
            "e5 k264 m0 b4 at101 size20060 v2 f0",      // size report: 60x20
            "e7 k264 m0 b4 at101 size20060 v2 f1",      // focus in
            "e99 k27 m0 b0 at0 size0 v0 f0",          // a lone Escape, after the read (tui_flush; the queue keeps its key only)
        }), v.Dump());
        Assert.That(v.Trap, Is.Null);
    }

    [Test]
    public void Output_helpers_write_what_they_say()
    {
        GamePty pty = PtyRegistry.Shared.Create(1, 40, 12);
        using SimVehicle v = Vehicle(name: "tui-out");
        KfsTty.BindComputer(v.Computer, 1);
        v.LoadKc(Kc.Ticked("""
            if (k == 0u) {
                tui_goto(1u, 12u, 3u);
                tui_sgr(1u, 41u);
                tui_u32(1u, 0u);
                tui_u32(1u, 4294967295u);
                tui_repeat(1u, 45u, 3u);
                tui_str(1u, "ok");
                kfs_logf("r %d", tui_try_lit(1u, "!"));
            }
            """, globals: "#include <purrtui.h>"));
        v.Run(0.15);
        var buffer = new byte[256];
        string text = System.Text.Encoding.ASCII.GetString(buffer, 0, pty.DrainOutput(buffer));
        Assert.That(text, Is.EqualTo("\u001b[12;3H\u001b[41m04294967295---ok!"), v.Dump());
        Assert.That(v.LogText, Does.Contain("r 1"));
        Assert.That(v.LastBuild!.Diagnostics, Is.Empty, v.LastBuild.Text);
    }
}
