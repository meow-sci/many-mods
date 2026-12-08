namespace purrTTY.Core.Terminal.Process;

/// <summary>
///     Repairs control strings (APC, DCS, OSC, PM, SOS) that ConPTY has cut open with sequences of its own.
/// </summary>
/// <remarks>
///     <para>
///         ConPTY passes a program's output through, but it keeps its own idea of the cursor: when the program calls
///         a console API that needs it (a size or cursor query, which kittybrowser makes from one thread while
///         another writes), ConPTY flushes what it has, asks the terminal for the cursor (<c>ESC [ 6 n</c>), waits
///         for the reply and then moves the cursor where its buffer says (<c>ESC [ row ; col H</c>). A program that
///         writes a long control string in several writes, such as a kitty graphics chunk split by its own 16 KiB
///         pieces, gets those sequences in the middle of the string. A terminal ends the string at the first ESC
///         that is not <c>ESC \</c>, so the rest of the image's base64 lands on the screen as text and the image
///         is lost.
///     </para>
///     <para>
///         ConPTY never puts an ESC inside a string it passes through, so an ESC inside one followed by a complete
///         CSI sequence is one of ConPTY's own. This filter holds each control string back until its terminator
///         and hands any such CSI on at once, ahead of the string: the terminal answers the cursor question
///         without delay (ConPTY waits for the answer), the cursor is where it was when the string began, and the
///         string arrives whole. Anything else ends a string as a terminal would end it (an ESC that starts some
///         other sequence, CAN, SUB, BEL for OSC). A string longer than <see cref="MaxHeldBytes"/> is passed on as
///         it comes, unrepaired, so a sixel picture of any size still shows.
///     </para>
///     Not thread-safe: one instance per output stream, fed from the stream's reader.
/// </remarks>
internal sealed class ConPtyStringRepair
{
    internal const int MaxHeldBytes = 8 * 1024 * 1024;
    private const int MaxCsiBytes = 64;
    private const byte Esc = 0x1b;

    private enum State
    {
        Ground,
        Escape,
        String,
        StringEscape,
        StringCsi,
        PassString,
        PassStringEscape,
    }

    private readonly int _maxHeld;
    private readonly List<byte> _held = new();
    private readonly List<byte> _csi = new();
    private State _state = State.Ground;
    private byte _introducer;

    internal ConPtyStringRepair(int maxHeld = MaxHeldBytes)
    {
        _maxHeld = maxHeld;
    }

    /// <summary>How many CSI sequences have been lifted out of control strings, for diagnostics.</summary>
    internal long Repairs { get; private set; }

    /// <summary>Whether a control string is being held back, waiting for its terminator.</summary>
    internal bool Holding => _state is State.String or State.StringEscape or State.StringCsi;

    /// <summary>
    ///     Filters the next piece of output. Returns what can go to the terminal now: possibly empty, possibly
    ///     including bytes held from earlier pieces.
    /// </summary>
    internal byte[] Process(ReadOnlySpan<byte> data)
    {
        var output = new List<byte>(data.Length + 16);
        foreach (byte b in data)
        {
            Step(b, output);
        }

        return output.ToArray();
    }

    /// <summary>Everything still held (an unfinished string or escape), for the end of the stream.</summary>
    internal byte[] Flush()
    {
        var output = new List<byte>();
        if (_state is State.Escape or State.PassStringEscape)
        {
            output.Add(Esc);
        }

        output.AddRange(_held);
        if (_state == State.StringEscape)
        {
            output.Add(Esc);
        }

        output.AddRange(_csi);
        _held.Clear();
        _csi.Clear();
        _state = State.Ground;
        return output.ToArray();
    }

    private void Step(byte b, List<byte> output)
    {
        switch (_state)
        {
            case State.Ground:
                if (b == Esc)
                {
                    _state = State.Escape;
                }
                else
                {
                    output.Add(b);
                }

                return;

            case State.Escape:
                if (b is (byte)'_' or (byte)'P' or (byte)']' or (byte)'^' or (byte)'X')
                {
                    _introducer = b;
                    _held.Add(Esc);
                    _held.Add(b);
                    _state = State.String;
                    return;
                }

                output.Add(Esc);
                if (b == Esc)
                {
                    return; // ESC ESC: the second may start the sequence
                }

                output.Add(b);
                _state = State.Ground;
                return;

            case State.String:
                if (b == Esc)
                {
                    _state = State.StringEscape;
                    return;
                }

                _held.Add(b);
                if (b is 0x18 or 0x1a || (b == 0x07 && _introducer == (byte)']'))
                {
                    Release(output); // CAN and SUB cancel the string; BEL ends an OSC
                    return;
                }

                if (_held.Count > _maxHeld)
                {
                    // Too long to hold: pass the rest on as it comes.
                    output.AddRange(_held);
                    _held.Clear();
                    _state = State.PassString;
                }

                return;

            case State.StringEscape:
                if (b == (byte)'\\')
                {
                    _held.Add(Esc);
                    _held.Add(b);
                    Release(output);
                    return;
                }

                if (b == (byte)'[')
                {
                    _csi.Add(Esc);
                    _csi.Add(b);
                    _state = State.StringCsi;
                    return;
                }

                // Some other sequence: it ends the string, as in a terminal.
                Release(output);
                _state = State.Escape;
                Step(b, output);
                return;

            case State.StringCsi:
                if (b is >= 0x20 and <= 0x3f && _csi.Count < MaxCsiBytes)
                {
                    _csi.Add(b); // parameters and intermediates
                    return;
                }

                if (b is >= 0x40 and <= 0x7e)
                {
                    // A complete CSI inside the string: ConPTY's own. On to the terminal now, ahead of the string.
                    _csi.Add(b);
                    output.AddRange(_csi);
                    _csi.Clear();
                    Repairs++;
                    _state = State.String;
                    return;
                }

                // Not a CSI after all: the ESC ended the string.
                Release(output);
                output.AddRange(_csi);
                _csi.Clear();
                _state = State.Ground;
                Step(b, output);
                return;

            case State.PassString:
                if (b == Esc)
                {
                    _state = State.PassStringEscape;
                    return;
                }

                output.Add(b);
                if (b is 0x18 or 0x1a || (b == 0x07 && _introducer == (byte)']'))
                {
                    _state = State.Ground;
                }

                return;

            case State.PassStringEscape:
                if (b == (byte)'\\')
                {
                    output.Add(Esc);
                    output.Add(b);
                    _state = State.Ground;
                    return;
                }

                _state = State.Escape; // emits the ESC with what follows it
                Step(b, output);
                return;
        }
    }

    private void Release(List<byte> output)
    {
        output.AddRange(_held);
        _held.Clear();
        _state = State.Ground;
    }
}
