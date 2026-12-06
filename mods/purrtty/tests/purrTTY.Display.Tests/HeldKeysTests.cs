using NUnit.Framework;
using purrTTY.Display.Ghostty;
using PurrTTY.Terminal.Input;

namespace purrTTY.Display.Tests;

/// <summary>Every reported key press is owed exactly one release, to the same terminal.</summary>
[TestFixture]
public sealed class HeldKeysTests
{
    private readonly object _terminal = new();

    [Test]
    public void LiftedKeys_AreTakenOnce_InPressOrder()
    {
        var held = new HeldKeys();
        held.Press(_terminal, TerminalKey.W);
        held.Press(_terminal, TerminalKey.ArrowLeft);
        held.Press(_terminal, TerminalKey.ControlLeft);

        Span<TerminalKey> lifted = stackalloc TerminalKey[8];
        int n = held.TakeLifted(key => key == TerminalKey.ArrowLeft, lifted);

        Assert.That(lifted[..n].ToArray(), Is.EqualTo(new[] { TerminalKey.W, TerminalKey.ControlLeft }));
        Assert.That(held.IsHeld(TerminalKey.ArrowLeft), Is.True);
        Assert.That(held.TakeLifted(key => key == TerminalKey.ArrowLeft, lifted), Is.Zero);
        Assert.That(held.Owner, Is.SameAs(_terminal));
    }

    [Test]
    public void RepeatedPress_IsOwedOneRelease()
    {
        var held = new HeldKeys();
        held.Press(_terminal, TerminalKey.W);
        held.Press(_terminal, TerminalKey.W);

        Span<TerminalKey> released = stackalloc TerminalKey[8];
        Assert.That(held.TakeAll(released), Is.EqualTo(1));
    }

    [Test]
    public void TakeAll_ClearsTheOwner()
    {
        var held = new HeldKeys();
        held.Press(_terminal, TerminalKey.W);

        Span<TerminalKey> released = stackalloc TerminalKey[8];
        held.TakeAll(released);

        Assert.That(held.Count, Is.Zero);
        Assert.That(held.Owner, Is.Null);
        Assert.DoesNotThrow(() => held.Press(new object(), TerminalKey.A));
    }

    [Test]
    public void AnotherTerminal_MustNotInheritHeldKeys()
    {
        var held = new HeldKeys();
        held.Press(_terminal, TerminalKey.W);
        Assert.Throws<InvalidOperationException>(() => held.Press(new object(), TerminalKey.A));
    }

    [Test]
    public void PairText_OneKeyTakesAllText()
    {
        var text = new string?[4];
        HeldKeys.PairText(1, new[] { "é" }, text);
        Assert.That(text[0], Is.EqualTo("é"));

        HeldKeys.PairText(1, new[] { "a", "b" }, text);
        Assert.That(text[0], Is.EqualTo("ab"));
    }

    [Test]
    public void PairText_PairsPositionally_OrNotAtAll()
    {
        var text = new string?[4];
        HeldKeys.PairText(2, new[] { "a", "s" }, text);
        Assert.That(text[..2], Is.EqualTo(new[] { "a", "s" }));

        HeldKeys.PairText(2, new[] { "a" }, text);
        Assert.That(text[..2], Is.EqualTo(new string?[] { null, null }));

        HeldKeys.PairText(1, Array.Empty<string>(), text);
        Assert.That(text[0], Is.Null);
    }
}
