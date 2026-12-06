using NUnit.Framework;
using purrTTY.Display.Ghostty;
using PurrTTY.Terminal.Input;

namespace purrTTY.Display.Tests;

/// <summary>Pins Ghostty's macOS Option+Left/Right word-motion binds.</summary>
[TestFixture]
public sealed class MacTextEditingKeysTests
{
    private static readonly TerminalModifiers OptionOnly = new(Shift: false, Ctrl: false, Alt: true, Super: false);

    [Test]
    public void OptionLeft_IsEscB() =>
        Assert.That(MacTextEditingKeys.Sequence(TerminalKey.ArrowLeft, OptionOnly), Is.EqualTo("\u001bb"));

    [Test]
    public void OptionRight_IsEscF() =>
        Assert.That(MacTextEditingKeys.Sequence(TerminalKey.ArrowRight, OptionOnly), Is.EqualTo("\u001bf"));

    [Test]
    public void OtherKeysAndModifierCombos_AreEncodedNormally()
    {
        Assert.That(MacTextEditingKeys.Sequence(TerminalKey.ArrowUp, OptionOnly), Is.Null);
        Assert.That(MacTextEditingKeys.Sequence(TerminalKey.ArrowLeft, default), Is.Null);
        Assert.That(MacTextEditingKeys.Sequence(TerminalKey.ArrowLeft, OptionOnly with { Shift = true }), Is.Null);
        Assert.That(MacTextEditingKeys.Sequence(TerminalKey.ArrowLeft, OptionOnly with { Ctrl = true }), Is.Null);
        Assert.That(MacTextEditingKeys.Sequence(TerminalKey.ArrowRight, OptionOnly with { Super = true }), Is.Null);
    }
}
