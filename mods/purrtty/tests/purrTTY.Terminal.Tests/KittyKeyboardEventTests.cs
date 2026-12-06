using System.Text;
using NUnit.Framework;
using PurrTTY.Terminal.Ghostty;
using PurrTTY.Terminal.Input;

namespace PurrTTY.Terminal.Tests;

/// <summary>
/// The kitty keyboard protocol's event types and "report all keys" through the real
/// engine, pinned to what Ghostty sends. terminal-doom (libvaxis) queries with
/// <c>CSI ? u</c>, then pushes <c>CSI &gt; 31 u</c> and treats every key as held until
/// its release arrives, so presses, repeats and releases must all encode, and text
/// keys must encode as key events (not bare text) under "report all keys".
/// </summary>
[TestFixture]
public sealed class KittyKeyboardEventTests
{
    private static GhosttyTerminalSurface Surface(int flags)
    {
        var surface = new GhosttyTerminalSurface(40, 10);
        if (flags != 0)
        {
            surface.Write(Encoding.ASCII.GetBytes($"\x1b[>{flags}u"));
        }

        surface.BuildFrame();
        return surface;
    }

    private static string Encode(
        GhosttyTerminalSurface surface, TerminalKey key, KeyAction action,
        KeyModifiers mods = KeyModifiers.None, string? text = null)
    {
        Span<byte> buf = stackalloc byte[64];
        int n = surface.EncodeKey(new TerminalKeyEvent(key, action, mods, text), buf);
        return Encoding.UTF8.GetString(buf[..n]);
    }

    [Test]
    public void Flags_FollowThePushedStack()
    {
        using var surface = Surface(31);
        Assert.That(surface.KittyKeyboardFlags, Is.EqualTo(
            KittyKeyboardFlags.Disambiguate | KittyKeyboardFlags.ReportEvents | KittyKeyboardFlags.ReportAlternates
            | KittyKeyboardFlags.ReportAll | KittyKeyboardFlags.ReportAssociatedText));

        surface.Write(Encoding.ASCII.GetBytes("\x1b[<u"));
        surface.BuildFrame();
        Assert.That(surface.KittyKeyboardFlags, Is.EqualTo(KittyKeyboardFlags.None));
    }

    [Test]
    public void FlagsQuery_IsAnswered()
    {
        using var surface = Surface(31);
        var reply = new List<byte>();
        surface.PtyReply += bytes => reply.AddRange(bytes);

        surface.Write(Encoding.ASCII.GetBytes("\x1b[?u"));
        surface.BuildFrame();

        Assert.That(Encoding.ASCII.GetString(reply.ToArray()), Is.EqualTo("\x1b[?31u"));
    }

    [Test]
    public void Legacy_ReleaseIsSilent_RepeatRepeatsThePress()
    {
        using var surface = Surface(0);
        Assert.That(Encode(surface, TerminalKey.ArrowUp, KeyAction.Release), Is.Empty);
        Assert.That(Encode(surface, TerminalKey.W, KeyAction.Release), Is.Empty);
        Assert.That(Encode(surface, TerminalKey.ControlLeft, KeyAction.Press, KeyModifiers.Ctrl), Is.Empty);
        Assert.That(Encode(surface, TerminalKey.ArrowUp, KeyAction.Repeat), Is.EqualTo("\x1b[A"));
        Assert.That(Encode(surface, TerminalKey.W, KeyAction.Repeat, text: "w"), Is.EqualTo("w"));
        Assert.That(Encode(surface, TerminalKey.W, KeyAction.Press, KeyModifiers.Shift, "W"), Is.EqualTo("W"));
    }

    [Test]
    public void Disambiguate_ShiftedTextStaysText()
    {
        // Shift is consumed by the text "W": Ghostty sends the text, not CSI 119;2u.
        using var surface = Surface(1);
        Assert.That(Encode(surface, TerminalKey.W, KeyAction.Press, KeyModifiers.Shift, "W"), Is.EqualTo("W"));
        Assert.That(Encode(surface, TerminalKey.W, KeyAction.Press, KeyModifiers.Ctrl), Is.EqualTo("\x1b[119;5u"));
    }

    [Test]
    public void ReportEvents_ReportsRepeatAndRelease()
    {
        using var surface = Surface(3);
        Assert.That(Encode(surface, TerminalKey.ArrowUp, KeyAction.Press), Is.EqualTo("\x1b[1;1:1A"));
        Assert.That(Encode(surface, TerminalKey.ArrowUp, KeyAction.Repeat), Is.EqualTo("\x1b[1;1:2A"));
        Assert.That(Encode(surface, TerminalKey.ArrowUp, KeyAction.Release), Is.EqualTo("\x1b[1;1:3A"));

        // A text key's press is its text; its release is still reported.
        Assert.That(Encode(surface, TerminalKey.W, KeyAction.Press, text: "w"), Is.EqualTo("w"));
        Assert.That(Encode(surface, TerminalKey.W, KeyAction.Release), Is.EqualTo("\x1b[119;1:3u"));
    }

    [Test]
    public void ReportAll_TextKeysAreKeyEvents()
    {
        using var surface = Surface(11);
        Assert.That(Encode(surface, TerminalKey.W, KeyAction.Press, text: "w"), Is.EqualTo("\x1b[119u"));
        Assert.That(Encode(surface, TerminalKey.W, KeyAction.Repeat, text: "w"), Is.EqualTo("\x1b[119;1:2u"));
        Assert.That(Encode(surface, TerminalKey.W, KeyAction.Release), Is.EqualTo("\x1b[119;1:3u"));
        Assert.That(Encode(surface, TerminalKey.Space, KeyAction.Press, text: " "), Is.EqualTo("\x1b[32u"));
        Assert.That(Encode(surface, TerminalKey.Enter, KeyAction.Release), Is.EqualTo("\x1b[13;1:3u"));
    }

    [Test]
    public void ReportAll_ModifierKeysAreReported()
    {
        // terminal-doom fires on Ctrl and runs on Shift.
        using var surface = Surface(11);
        Assert.That(Encode(surface, TerminalKey.ControlLeft, KeyAction.Press, KeyModifiers.Ctrl), Is.EqualTo("\x1b[57442;5u"));
        Assert.That(Encode(surface, TerminalKey.ControlLeft, KeyAction.Release), Is.EqualTo("\x1b[57442;1:3u"));
        Assert.That(Encode(surface, TerminalKey.ShiftLeft, KeyAction.Press, KeyModifiers.Shift), Is.EqualTo("\x1b[57441;2u"));
        Assert.That(Encode(surface, TerminalKey.ShiftLeft, KeyAction.Release), Is.EqualTo("\x1b[57441;1:3u"));
    }

    [Test]
    public void TerminalDoomFlags_ReportTextWithEachKey()
    {
        // libvaxis's defaults plus report_events: CSI > 31 u.
        using var surface = Surface(31);
        Assert.That(Encode(surface, TerminalKey.W, KeyAction.Press, text: "w"), Is.EqualTo("\x1b[119;;119u"));
        Assert.That(Encode(surface, TerminalKey.W, KeyAction.Repeat, text: "w"), Is.EqualTo("\x1b[119;1:2;119u"));
        Assert.That(Encode(surface, TerminalKey.W, KeyAction.Release), Is.EqualTo("\x1b[119;1:3u"));
        Assert.That(Encode(surface, TerminalKey.W, KeyAction.Press, KeyModifiers.Shift, "W"), Is.EqualTo("\x1b[119:87;2;87u"));
        Assert.That(Encode(surface, TerminalKey.ArrowLeft, KeyAction.Release), Is.EqualTo("\x1b[1;1:3D"));
    }
}
