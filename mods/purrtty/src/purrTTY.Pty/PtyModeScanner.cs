namespace purrTTY.Pty;

/// <summary>
/// Watches a program's output for the DEC private modes the PTY itself implements, because the
/// terminal emulator does not know them or they concern the PTY rather than the screen:
/// <c>?1004</c> (focus events), <c>?2048</c> (in-band resize reports) and <c>?7700</c> (purrTTY's
/// view tags). Recognises <c>CSI ? Pn[;Pn…] h</c> / <c>l</c> across write boundaries; every byte
/// still goes to the emulator unchanged. Not thread-safe (the master side runs it).
/// </summary>
public sealed class PtyModeScanner
{
    /// <summary>Focus in/out reports (<c>ESC [ I</c> / <c>ESC [ O</c>).</summary>
    public const int FocusEvents = 1004;

    /// <summary>In-band window resize notifications (<c>ESC [ 48 ; rows ; cols ; 0 ; 0 t</c>).</summary>
    public const int InBandResize = 2048;

    /// <summary>purrTTY view tags (<c>ESC _ purr;view=N ESC \</c> before input from another screen).</summary>
    public const int ViewTags = 7700;

    private const int MaxParams = 8;

    private enum State : byte { Ground, Escape, CsiEntry, CsiPrivate, Ignore }

    private State _state;
    private readonly int[] _params = new int[MaxParams];
    private int _count;
    private bool _hasDigit;

    /// <summary>True while the program has <c>?1004</c> set.</summary>
    public bool Focus { get; private set; }

    /// <summary>True while the program has <c>?2048</c> set.</summary>
    public bool Resize { get; private set; }

    /// <summary>True while the program has <c>?7700</c> set.</summary>
    public bool Views { get; private set; }

    /// <summary>Set when <c>?2048</c> was just enabled (the PTY answers with the current size); cleared by the reader.</summary>
    public bool ResizeJustEnabled { get; set; }

    /// <summary>Forgets every mode (hangup) and any half-read sequence.</summary>
    public void Reset()
    {
        Focus = Resize = Views = ResizeJustEnabled = false;
        _state = State.Ground;
    }

    /// <summary>Scans <paramref name="bytes"/> (output on its way to the emulator).</summary>
    public void Scan(ReadOnlySpan<byte> bytes)
    {
        foreach (byte b in bytes)
        {
            switch (_state)
            {
                case State.Ground:
                    if (b == 0x1B) _state = State.Escape;
                    break;
                case State.Escape:
                    _state = b == (byte)'[' ? State.CsiEntry : b == 0x1B ? State.Escape : State.Ground;
                    break;
                case State.CsiEntry:
                    if (b == (byte)'?')
                    {
                        _state = State.CsiPrivate;
                        _count = 0;
                        _hasDigit = false;
                        _params[0] = 0;
                    }
                    else
                    {
                        _state = IsFinal(b) ? State.Ground : State.Ignore;
                    }
                    break;
                case State.CsiPrivate:
                    if (b is >= (byte)'0' and <= (byte)'9')
                    {
                        if (_count < MaxParams)
                        {
                            _params[_count] = Math.Min(_params[_count] * 10 + (b - '0'), 100000);
                            _hasDigit = true;
                        }
                    }
                    else if (b == (byte)';')
                    {
                        if (_count < MaxParams) _count++;
                        if (_count < MaxParams) _params[_count] = 0;
                        _hasDigit = false;
                    }
                    else if (b == (byte)'h' || b == (byte)'l')
                    {
                        int n = Math.Min(_hasDigit ? _count + 1 : _count, MaxParams);
                        for (int i = 0; i < n; i++) Apply(_params[i], b == (byte)'h');
                        _state = State.Ground;
                    }
                    else if (b == 0x1B)
                    {
                        _state = State.Escape;
                    }
                    else
                    {
                        _state = IsFinal(b) ? State.Ground : State.Ignore;
                    }
                    break;
                case State.Ignore:
                    if (b == 0x1B) _state = State.Escape;
                    else if (IsFinal(b)) _state = State.Ground;
                    break;
            }
        }
    }

    private static bool IsFinal(byte b) => b is >= 0x40 and <= 0x7E;

    private void Apply(int mode, bool on)
    {
        switch (mode)
        {
            case FocusEvents: Focus = on; break;
            case InBandResize:
                if (on && !Resize) ResizeJustEnabled = true;
                Resize = on;
                break;
            case ViewTags: Views = on; break;
        }
    }
}
