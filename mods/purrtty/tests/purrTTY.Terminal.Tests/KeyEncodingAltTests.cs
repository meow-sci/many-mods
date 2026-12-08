using System.Text;
using Ghostty.Vt;
using NUnit.Framework;
using PurrTTY.Terminal.Ghostty;
using PurrTTY.Terminal.Input;

namespace PurrTTY.Terminal.Tests;

/// <summary>
/// Alt chords through the real engine. On macOS these pin Option-as-Alt
/// (<see cref="KeyEncoder.MacosOptionAsAlt"/>): the engine build for macOS only
/// prefixes ESC when that option is set, so without it Alt+L encodes nothing.
/// Other platforms always prefix, so the expectations are the same everywhere.
/// </summary>
[TestFixture]
public sealed class KeyEncodingAltTests
{
    private static string Encode(GhosttyTerminalSurface surface, TerminalKey key, KeyModifiers mods)
    {
        Span<byte> buf = stackalloc byte[64];
        int n = surface.EncodeKey(new TerminalKeyEvent(key, KeyAction.Press, mods), buf);
        return Encoding.UTF8.GetString(buf[..n]);
    }

    [Test]
    public void KeyEncoder_DefaultsOptionAsAltToTrue()
    {
        using var encoder = new KeyEncoder();
        Assert.That(encoder.MacosOptionAsAlt, Is.EqualTo(OptionAsAlt.True));
    }

    [Test]
    public void AltLetter_LegacyMode_IsEscPrefixed()
    {
        using var surface = new GhosttyTerminalSurface(40, 10);
        surface.BuildFrame();

        Assert.That(Encode(surface, TerminalKey.L, KeyModifiers.Alt), Is.EqualTo("\x1bl"));
    }

    [Test]
    public void AltPunctuation_LegacyMode_IsEscPrefixed()
    {
        using var surface = new GhosttyTerminalSurface(40, 10);
        surface.BuildFrame();

        Assert.That(Encode(surface, TerminalKey.Period, KeyModifiers.Alt), Is.EqualTo("\x1b."));
        Assert.That(Encode(surface, TerminalKey.Digit1, KeyModifiers.Alt), Is.EqualTo("\u001b1"));
    }

    [Test]
    public void CtrlL_LegacyMode_IsFormFeed()
    {
        using var surface = new GhosttyTerminalSurface(40, 10);
        surface.BuildFrame();

        Assert.That(Encode(surface, TerminalKey.L, KeyModifiers.Ctrl), Is.EqualTo("\x0c"));
    }

    [Test]
    public void AltLetter_StaysEscPrefixed_AfterTerminalStateReconfigure()
    {
        // ConfigureFromTerminal runs before every encode and resets option-as-alt
        // in the engine; the binding must re-apply it each time, not once.
        using var surface = new GhosttyTerminalSurface(40, 10);
        surface.BuildFrame();
        Assert.That(Encode(surface, TerminalKey.A, KeyModifiers.Alt), Is.EqualTo("\u001ba"));
        Assert.That(Encode(surface, TerminalKey.B, KeyModifiers.Alt), Is.EqualTo("\u001bb"));
    }

    [Test]
    public void AltLetter_KittyMode_UsesCsiU()
    {
        using var surface = new GhosttyTerminalSurface(40, 10);
        surface.Write(Encoding.UTF8.GetBytes("\x1b[>1u"));
        surface.BuildFrame();

        // 'l' = 108, modifiers = 1 + alt(2) = 3.
        Assert.That(Encode(surface, TerminalKey.L, KeyModifiers.Alt), Is.EqualTo("\x1b[108;3u"));
    }
}
