using NUnit.Framework;
using purrTTY.Display.Ghostty;
using PurrTTY.Terminal.Input;

namespace purrTTY.Display.Tests;

/// <summary>Pins Ghostty's macOS Option+Left/Right and Cmd+Left/Right/Backspace binds.</summary>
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

    private static readonly TerminalModifiers CmdOnly = new(Shift: false, Ctrl: false, Alt: false, Super: true);

    [Test]
    public void CmdLeft_IsCtrlA() =>
        Assert.That(MacTextEditingKeys.Sequence(TerminalKey.ArrowLeft, CmdOnly), Is.EqualTo("\u0001"));

    [Test]
    public void CmdRight_IsCtrlE() =>
        Assert.That(MacTextEditingKeys.Sequence(TerminalKey.ArrowRight, CmdOnly), Is.EqualTo("\u0005"));

    [Test]
    public void CmdBackspace_IsCtrlU() =>
        Assert.That(MacTextEditingKeys.Sequence(TerminalKey.Backspace, CmdOnly), Is.EqualTo("\u0015"));

    [Test]
    public void CmdBinds_NeedCmdAlone()
    {
        Assert.That(MacTextEditingKeys.Sequence(TerminalKey.ArrowUp, CmdOnly), Is.Null);
        Assert.That(MacTextEditingKeys.Sequence(TerminalKey.ArrowLeft, CmdOnly with { Shift = true }), Is.Null);
        Assert.That(MacTextEditingKeys.Sequence(TerminalKey.Backspace, CmdOnly with { Ctrl = true }), Is.Null);
        Assert.That(MacTextEditingKeys.Sequence(TerminalKey.Backspace, OptionOnly), Is.Null);
    }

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
