using System.Text;
using NUnit.Framework;
using purrTTY.Core.Terminal.Process;

namespace PurrTTY.Terminal.Tests;

/// <summary>
/// <see cref="ConPtyStringRepair"/>: ConPTY's own cursor queries cut into a kitty graphics chunk are lifted out
/// ahead of it, the chunk arrives whole, and everything else passes unchanged however the stream is split.
/// </summary>
[TestFixture]
public sealed class ConPtyStringRepairTests
{
    private static byte[] B(string s) => Encoding.Latin1.GetBytes(s);

    private static string S(byte[] b) => Encoding.Latin1.GetString(b);

    /// <summary>The output for <paramref name="input"/> fed whole, and checked to be the same fed one byte at a time.</summary>
    private static string Run(string input, int maxHeld = ConPtyStringRepair.MaxHeldBytes)
    {
        var whole = new ConPtyStringRepair(maxHeld);
        string all = S(whole.Process(B(input))) + S(whole.Flush());

        var bytewise = new ConPtyStringRepair(maxHeld);
        var pieces = new StringBuilder();
        foreach (byte b in B(input))
        {
            pieces.Append(S(bytewise.Process(new[] { b })));
        }

        pieces.Append(S(bytewise.Flush()));
        Assert.That(pieces.ToString(), Is.EqualTo(all), "the result must not depend on how the stream is split");
        return all;
    }

    [Test]
    public void Plain_output_and_sequences_pass_unchanged()
    {
        const string text = "hello\r\n\x1b[1;31mred\x1b[0m \x1b[?2026h\x1b[6n\u001b7\u001b8\x1b\x1b[H done";
        Assert.That(Run(text), Is.EqualTo(text));
    }

    [Test]
    public void Whole_control_strings_pass_unchanged()
    {
        const string text = "a\x1b_Ga=T,f=100,m=1;QUJD\x1b\\b\x1b]0;title\u0007c\x1b]8;;http://x\x1b\\d\x1bPq#0;2;0;0;0~-\x1b\\e";
        Assert.That(Run(text), Is.EqualTo(text));
    }

    [Test]
    public void A_cursor_query_inside_a_kitty_chunk_goes_ahead_of_the_chunk()
    {
        // As captured from kittybrowser under the bundled ConPTY: ESC [ 6 n and a CUP in the middle of a chunk.
        string cut = "x\x1b_Gm=1;5rUlcNpipTt\x1b[6n\x1b[12;1H6QGgkctDg5\x1b\\y";
        Assert.That(Run(cut), Is.EqualTo("x\x1b[6n\x1b[12;1H\x1b_Gm=1;5rUlcNpipTt6QGgkctDg5\x1b\\y"));
    }

    [Test]
    public void The_query_is_handed_on_before_the_string_ends()
    {
        // ConPTY waits for the answer before it lets the program write the rest of the string.
        var repair = new ConPtyStringRepair();
        Assert.That(S(repair.Process(B("\x1b_Gm=1;AAAA\x1b[6n"))), Is.EqualTo("\x1b[6n"));
        Assert.That(repair.Holding, Is.True);
        Assert.That(S(repair.Process(B("BBBB\x1b\\"))), Is.EqualTo("\x1b_Gm=1;AAAABBBB\x1b\\"));
        Assert.That(repair.Repairs, Is.EqualTo(1));
    }

    [Test]
    public void Another_escape_sequence_ends_the_string_as_a_terminal_would()
    {
        Assert.That(Run("\x1b_Gabc\u001b7rest"), Is.EqualTo("\x1b_Gabc\u001b7rest"));
        Assert.That(Run("\x1b_Gabc\x1b_Gdef\x1b\\"), Is.EqualTo("\x1b_Gabc\x1b_Gdef\x1b\\"));
        // CAN and SUB cancel a string; BEL ends an OSC (but not an APC).
        Assert.That(Run("\x1bPabc\x18x"), Is.EqualTo("\x1bPabc\x18x"));
        Assert.That(Run("\x1b]2;t\x07\x1b[6n"), Is.EqualTo("\x1b]2;t\x07\x1b[6n"));
        Assert.That(Run("\x1b_Ga\u0007b\x1b[6nc\x1b\\"), Is.EqualTo("\x1b[6n\x1b_Ga\u0007bc\x1b\\"));
    }

    [Test]
    public void A_csi_that_never_ends_ends_the_string()
    {
        Assert.That(Run("\x1b_Gab\x1b[12\x1b\\"), Is.EqualTo("\x1b_Gab\x1b[12\x1b\\"));
    }

    [Test]
    public void A_string_too_long_to_hold_passes_on_unrepaired()
    {
        string payload = new('A', 40);
        Assert.That(Run("\x1bPq" + payload + "\x1b\\z", maxHeld: 16), Is.EqualTo("\x1bPq" + payload + "\x1b\\z"));
        Assert.That(Run("\x1bPq" + payload + "\u001b7z", maxHeld: 16), Is.EqualTo("\x1bPq" + payload + "\u001b7z"));
    }

    [Test]
    public void An_unfinished_string_comes_out_at_the_end_of_the_stream()
    {
        var repair = new ConPtyStringRepair();
        Assert.That(repair.Process(B("ok\x1b_Gm=1;AB\x1b")), Is.EqualTo(B("ok")));
        Assert.That(S(repair.Flush()), Is.EqualTo("\x1b_Gm=1;AB\x1b"));
    }
}
