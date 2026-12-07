using System.Text;
using NUnit.Framework;
using purrTTY.Pty;
using PurrTTY.Terminal.Ghostty;
using PurrTTY.Terminal.Input;
using PurrTTY.Terminal.Pty.InGame;
using TerminalKit.Model;

namespace PurrTTY.Terminal.Tests;

/// <summary>
/// The in-game PTY: its byte-level core (rings, line discipline, carrier, poll bits, private
/// modes) and its master side (one emulator per PTY shared by every view). The program side is
/// played by calling the slave members directly, as the kFS services do.
/// </summary>
[TestFixture]
public sealed class GamePtyTests
{
    private long _now;
    private PtyRegistry _registry = null!;

    [SetUp]
    public void SetUp()
    {
        _now = 0;
        _registry = new PtyRegistry(() => _now);
    }

    private GamePty Open(int cols = 40, int rows = 12, PtySizePolicy policy = PtySizePolicy.Fixed)
    {
        GamePty pty = _registry.Create(1, cols, rows, policy: policy);
        Assert.That(pty.SlaveOpen(), Is.True);
        return pty;
    }

    private static string ReadAll(GamePty pty)
    {
        var buffer = new byte[GamePty.StdinCapacity];
        return Encoding.ASCII.GetString(buffer, 0, pty.SlaveRead(buffer));
    }

    private static string Drain(GamePty pty)
    {
        var buffer = new byte[4096];
        return Encoding.ASCII.GetString(buffer, 0, pty.DrainOutput(buffer));
    }

    private static string RowText(TerminalFrame frame, int row)
    {
        var sb = new StringBuilder();
        var cells = frame.RowData[row].Cells;
        for (int c = 0; c < frame.Cols; c++) sb.Append(cells[c].Grapheme ?? " ");
        return sb.ToString().TrimEnd();
    }

    // ------------------------------------------------------------------ core

    [Test]
    public void ByteRing_wraps_and_writes_short_when_full()
    {
        var ring = new ByteRing(8);
        Assert.That(ring.Write("abcdef"u8), Is.EqualTo(6));
        var four = new byte[4];
        Assert.That(ring.Read(four), Is.EqualTo(4));
        Assert.That(ring.Write("ghijklmn"u8), Is.EqualTo(6), "8 - 2 waiting");
        var all = new byte[8];
        Assert.That(Encoding.ASCII.GetString(all, 0, ring.Read(all)), Is.EqualTo("efghijkl"));
        Assert.That(ring.TryWriteAll(new byte[9]), Is.False);
    }

    [Test]
    public void Program_output_is_a_short_write_when_stdout_is_full()
    {
        GamePty pty = Open();
        var big = new byte[1000];
        int total = 0;
        for (int i = 0; i < 70; i++) total += pty.SlaveWrite(big);
        Assert.That(total, Is.EqualTo(GamePty.StdoutCapacity));
        Assert.That(pty.SlaveWrite(big), Is.EqualTo(0));
        Assert.That(pty.SlavePoll() & PtyPoll.Out, Is.EqualTo(0u));
        Assert.That(pty.Counters.DroppedOut, Is.EqualTo(70_000 - GamePty.StdoutCapacity + 1000));
    }

    [Test]
    public void Onlcr_turns_newline_into_cr_lf_and_can_be_turned_off()
    {
        GamePty pty = Open();
        pty.SlaveWrite("a\nb"u8);
        Assert.That(Drain(pty), Is.EqualTo("a\r\nb"));
        Assert.That(pty.SlaveSetFlags(0), Is.EqualTo(0));
        pty.SlaveWrite("a\nb"u8);
        Assert.That(Drain(pty), Is.EqualTo("a\nb"));
        Assert.That(pty.SlaveSetFlags(64), Is.EqualTo(-(int)PtyError.Invalid));
    }

    [Test]
    public void Isig_turns_ctrl_c_into_the_interrupt_edge()
    {
        GamePty pty = Open();
        pty.SlaveSetFlags((uint)(PtyFlags.Onlcr | PtyFlags.Isig));
        Assert.That(pty.MasterInput("a\u0003b"u8, 0), Is.EqualTo(2));
        Assert.That(pty.SlavePoll() & PtyPoll.Int, Is.EqualTo(PtyPoll.Int));
        Assert.That(pty.SlavePoll() & PtyPoll.Int, Is.EqualTo(0u), "edges clear when returned");
        Assert.That(ReadAll(pty), Is.EqualTo("ab"));
    }

    [Test]
    public void Without_a_carrier_input_is_discarded_and_hangup_clears_stdin()
    {
        GamePty pty = _registry.Create(1);
        Assert.That(pty.MasterInput("x"u8, 0), Is.EqualTo(0), "nobody has it open");
        pty.SlaveOpen();
        pty.MasterInput("abc"u8, 0);
        Assert.That(pty.InputAvailable, Is.EqualTo(3));
        pty.SlaveClose();
        Assert.That(pty.InputAvailable, Is.EqualTo(0));
        Assert.That(pty.TakeHangup(), Is.True);
        Assert.That(pty.TakeHangup(), Is.False, "once per hangup");
    }

    [Test]
    public void View_tags_prefix_input_from_a_different_view_once_mode_7700_is_set()
    {
        GamePty pty = Open();
        pty.MasterInput("a"u8, 3);
        Assert.That(ReadAll(pty), Is.EqualTo("a"), "no tags until the program asks");
        pty.SlaveWrite("\u001b[?7700h"u8);
        Drain(pty);
        pty.MasterInput("b"u8, 3);
        pty.MasterInput("c"u8, 3);
        pty.MasterInput("d"u8, 5);
        Assert.That(ReadAll(pty), Is.EqualTo("\u001b_purr;view=3\u001b\\bc\u001b_purr;view=5\u001b\\d"));
    }

    [Test]
    public void Size_policy_decides_who_may_resize()
    {
        GamePty fixedPty = Open();
        Assert.That(fixedPty.SlaveSetSize(50, 20), Is.EqualTo(-(int)PtyError.Invalid));
        GamePty programPty = _registry.Create(2, 40, 12, policy: PtySizePolicy.Program);
        Assert.That(programPty.SlaveSetSize(50, 20), Is.EqualTo(0));
        Assert.That((programPty.Cols, programPty.Rows), Is.EqualTo((50, 20)));
        Assert.That(programPty.SlavePoll() & PtyPoll.Winch, Is.EqualTo(PtyPoll.Winch));
        Assert.That(programPty.SlaveSetSize(4000, 20), Is.EqualTo(-(int)PtyError.Invalid));
    }

    [Test]
    public void A_removed_pty_fails_every_call_and_polls_hup()
    {
        GamePty pty = Open();
        Assert.That(_registry.Remove(1), Is.True);
        Assert.That(_registry.Find(1), Is.Null);
        Assert.That(pty.SlaveWrite("x"u8), Is.EqualTo(-(int)PtyError.Io));
        Assert.That(pty.SlaveRead(new byte[4]), Is.EqualTo(-(int)PtyError.Io));
        Assert.That(pty.SlavePoll(), Is.EqualTo(PtyPoll.Hup));
        Assert.That(pty.SlaveOpen(), Is.False);
    }

    [Test]
    public void Stall_is_measured_on_the_registry_clock()
    {
        GamePty pty = Open();
        _now = 10_000;
        Assert.That(pty.SlaveIdleMs, Is.EqualTo(10_000));
        pty.SlavePoll();
        Assert.That(pty.SlaveIdleMs, Is.EqualTo(0));
    }

    // ------------------------------------------------------------------ master side: one emulator, many views

    private GamePtySession Session(GamePty pty) => new(pty, new GhosttyTerminalSurface(pty.Cols, pty.Rows));

    [Test]
    public void A_terminal_reply_reaches_the_program_once_with_three_views_attached()
    {
        GamePty pty = Open();
        using GamePtySession session = Session(pty);
        object a = new(), b = new(), c = new();
        session.Attach(a);
        session.Attach(b);
        session.Attach(c);

        pty.SlaveWrite("\u001b[3;5H\u001b[6n"u8);
        session.Tick();
        session.Tick();

        Assert.That(ReadAll(pty), Is.EqualTo("\u001b[3;5R"));
        Assert.That(pty.Views, Is.EqualTo(3));
    }

    [Test]
    public void Every_view_sees_the_same_frame_and_keys_from_the_focused_view_arrive_once()
    {
        GamePty pty = Open();
        using GamePtySession session = Session(pty);
        object panel1 = new(), panel2 = new(), window = new();
        session.Attach(panel1);
        session.Attach(panel2);
        session.Attach(window);

        pty.SlaveWrite("\u001b[32mhello\u001b[0m\nworld"u8);
        session.Tick();
        Assert.That(RowText(session.Frame, 0), Is.EqualTo("hello"));
        Assert.That(RowText(session.Frame, 1), Is.EqualTo("world"), "ONLCR: the newline returned the carriage");

        session.SetFocus(panel2, true);
        session.Tick();
        Assert.That(pty.FocusedViews, Is.EqualTo(1));
        Assert.That(pty.SlavePoll() & PtyPoll.View, Is.EqualTo(PtyPoll.View));

        Span<byte> key = stackalloc byte[16];
        int n = session.Surface.EncodeKey(new TerminalKeyEvent { Action = KeyAction.Press, Key = TerminalKey.Space, Text = " " }, key);
        session.SendInput(key[..n], 2);
        Assert.That(ReadAll(pty), Is.EqualTo(" "));
    }

    [Test]
    public void A_click_maps_to_the_same_cell_report_from_any_view()
    {
        GamePty pty = Open();
        using GamePtySession session = Session(pty);
        pty.SlaveWrite("\u001b[?1000h\u001b[?1006h"u8);
        session.Tick();
        Assert.That(session.Surface.IsMouseTrackingEnabled, Is.True);

        // Column 7, row 3 (0-based) at the canonical cell size: every view synthesises this centre.
        var press = new TerminalMouseEvent
        {
            Action = MouseAction.Press, Button = MouseButton.Left,
            X = 7 * GamePtySession.CellWidth + GamePtySession.CellWidth / 2f,
            Y = 3 * GamePtySession.CellHeight + GamePtySession.CellHeight / 2f,
        };
        Span<byte> buffer = stackalloc byte[32];
        int n = session.Surface.EncodeMouse(press, buffer);
        session.SendInput(buffer[..n], 0);
        Assert.That(ReadAll(pty), Is.EqualTo("\u001b[<0;8;4M"));
    }

    [Test]
    public void Hangup_keeps_the_picture_turns_mouse_reports_off_and_shows_no_program()
    {
        GamePty pty = Open();
        using GamePtySession session = Session(pty);
        pty.SlaveWrite("\u001b[?1000h\u001b[?1006hOFF"u8);
        session.Tick();
        Assert.That((session.Surface.IsMouseTrackingEnabled, session.Badge), Is.EqualTo((true, (string?)null)));

        pty.SlaveClose();
        session.Tick();

        Assert.That(session.Surface.IsMouseTrackingEnabled, Is.False);
        Assert.That(RowText(session.Frame, 0), Is.EqualTo("OFF"));
        Assert.That(session.Badge, Is.EqualTo("no program"));
        Assert.That(session.Hangups, Is.EqualTo(1));
    }

    [Test]
    public void Stalled_badge_after_three_seconds_without_a_call()
    {
        GamePty pty = Open();
        using GamePtySession session = Session(pty);
        _now = 3500;
        Assert.That(session.Badge, Is.EqualTo("stalled"));
        pty.Touch();
        Assert.That(session.Badge, Is.Null);
    }

    [Test]
    public void Focus_events_and_in_band_resize_reports_follow_the_program_modes()
    {
        GamePty pty = Open();
        using GamePtySession session = Session(pty);
        object view = new();
        session.Attach(view);
        pty.SlaveWrite("\u001b[?1004h\u001b[?2048h"u8);
        session.Tick();
        Assert.That(ReadAll(pty), Is.EqualTo("\u001b[48;12;40;240;400t"), "enabling 2048 reports the size at once");

        session.SetFocus(view, true);
        session.Tick();
        Assert.That(ReadAll(pty), Is.EqualTo("\u001b[I"));

        pty.MasterSetSize(60, 20);
        session.Tick();
        Assert.That((session.Surface.Cols, session.Surface.Rows), Is.EqualTo((60, 20)));
        Assert.That(ReadAll(pty), Is.EqualTo("\u001b[48;20;60;400;600t"));

        session.Detach(view);
        session.Tick();
        Assert.That(ReadAll(pty), Is.EqualTo("\u001b[O"));
    }

    [Test]
    public void The_hub_follows_the_registry()
    {
        using var hub = new GamePtyHub(_registry, p => new GhosttyTerminalSurface(p.Cols, p.Rows));
        Assert.That(hub.Get(1), Is.Null);
        _registry.Create(1);
        _registry.Create(4);
        hub.Tick();
        Assert.That(hub.Sessions.Select(s => s.Pty.Id), Is.EqualTo(new[] { 1, 4 }));
        _registry.Remove(1);
        hub.Tick();
        Assert.That(hub.Sessions.Select(s => s.Pty.Id), Is.EqualTo(new[] { 4 }));
    }
}
