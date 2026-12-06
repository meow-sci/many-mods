using NUnit.Framework;
using purrTTY.Display.Ghostty;
using PurrTTY.Terminal.Input;

namespace purrTTY.Display.Tests;

/// <summary>
/// Pins the undo of Dear ImGui's macOS Ctrl/Cmd swap: with
/// <c>io.ConfigMacOSXBehaviors</c> set, ImGui reports Cmd as Ctrl and Ctrl as
/// Super, and the terminal must see the physical keys (Ctrl+L is ^L, as in
/// Ghostty, iTerm2 and Terminal.app).
/// </summary>
[TestFixture]
public sealed class TerminalModifiersTests
{
    [Test]
    public void MacBehaviors_PhysicalCtrl_ArrivesAsImGuiSuper_IsCtrl()
    {
        var m = TerminalModifiers.FromImGui(
            keyShift: false, keyCtrl: false, keyAlt: false, keySuper: true, macOSXBehaviors: true);

        Assert.That(m.Ctrl, Is.True);
        Assert.That(m.Super, Is.False);
        Assert.That(m.ToKeyModifiers(), Is.EqualTo(KeyModifiers.Ctrl));
    }

    [Test]
    public void MacBehaviors_Cmd_ArrivesAsImGuiCtrl_IsSuperAndNeverSent()
    {
        var m = TerminalModifiers.FromImGui(
            keyShift: false, keyCtrl: true, keyAlt: false, keySuper: false, macOSXBehaviors: true);

        Assert.That(m.Super, Is.True);
        Assert.That(m.Ctrl, Is.False);
        Assert.That(m.ToKeyModifiers(), Is.EqualTo(KeyModifiers.None));
    }

    [Test]
    public void NoMacBehaviors_FlagsPassThrough()
    {
        var m = TerminalModifiers.FromImGui(
            keyShift: true, keyCtrl: true, keyAlt: true, keySuper: false, macOSXBehaviors: false);

        Assert.That(m, Is.EqualTo(new TerminalModifiers(Shift: true, Ctrl: true, Alt: true, Super: false)));
        Assert.That(m.ToKeyModifiers(),
            Is.EqualTo(KeyModifiers.Shift | KeyModifiers.Ctrl | KeyModifiers.Alt));
    }

    [Test]
    public void ShiftAndAlt_AreNeverSwapped()
    {
        var m = TerminalModifiers.FromImGui(
            keyShift: true, keyCtrl: false, keyAlt: true, keySuper: false, macOSXBehaviors: true);

        Assert.That(m.ToKeyModifiers(), Is.EqualTo(KeyModifiers.Shift | KeyModifiers.Alt));
    }
}
