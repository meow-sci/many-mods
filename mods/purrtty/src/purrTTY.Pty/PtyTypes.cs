namespace purrTTY.Pty;

/// <summary>
/// The line-discipline flags of a <see cref="GamePty"/> (a tiny termios). The kFS services expose
/// the same values as <c>X_ONLCR</c>, <c>X_ISIG</c>, <c>X_ICANON</c> and <c>X_ECHO</c>.
/// </summary>
[Flags]
public enum PtyFlags : uint
{
    /// <summary>Raw: bytes pass both ways unchanged.</summary>
    None = 0,

    /// <summary>Output: the program's <c>\n</c> reaches the screen as <c>\r\n</c>. On by default.</summary>
    Onlcr = 1,

    /// <summary>Input: Ctrl+C (0x03) from a screen raises the interrupt poll bit instead of arriving as a byte.</summary>
    Isig = 2,

    /// <summary>Reserved (canonical line editing); accepted and stored, not implemented.</summary>
    Icanon = 4,

    /// <summary>Reserved (local echo); accepted and stored, not implemented.</summary>
    Echo = 8,

    /// <summary>Every flag a program may set.</summary>
    All = Onlcr | Isig | Icanon | Echo,
}

/// <summary>The bits <c>x_pty_poll</c> returns (<c>X_POLL*</c>).</summary>
public static class PtyPoll
{
    /// <summary>Level: input bytes are waiting on stdin.</summary>
    public const uint In = 1;

    /// <summary>Level: stdout has room for at least one byte.</summary>
    public const uint Out = 2;

    /// <summary>Edge: the grid size changed since the last poll.</summary>
    public const uint Winch = 4;

    /// <summary>Edge: Ctrl+C arrived while <see cref="PtyFlags.Isig"/> is set.</summary>
    public const uint Int = 8;

    /// <summary>Edge: a screen was attached or detached, or focus moved between screens.</summary>
    public const uint View = 16;

    /// <summary>Level: the PTY was deleted; every call on it now fails.</summary>
    public const uint Hup = 32;

    /// <summary>The bits that clear when <c>x_pty_poll</c> returns them.</summary>
    public const uint Edges = Winch | Int | View;
}

/// <summary>Who decides a PTY's grid size.</summary>
public enum PtySizePolicy
{
    /// <summary>Set by the player (<c>purr pty new --size</c>); a program cannot change it.</summary>
    Fixed,

    /// <summary>The program sets it (<c>x_pty_seti(fd, X_PTY_SIZE, cols &lt;&lt; 16 | rows)</c>).</summary>
    Program,
}

/// <summary>Why a PTY call failed (the kFS services return the negated value).</summary>
public enum PtyError
{
    /// <summary>No PTY with that id.</summary>
    NoEntry = 2,

    /// <summary>The PTY was deleted while the descriptor was open.</summary>
    Io = 5,

    /// <summary>Not an open descriptor.</summary>
    BadFd = 9,

    /// <summary>The buffer lies outside the program's RAM.</summary>
    Fault = 14,

    /// <summary>A bad argument (property, size, id).</summary>
    Invalid = 22,

    /// <summary>The descriptor table is full.</summary>
    TooManyFiles = 24,

    /// <summary>A standard descriptor with no controlling PTY bound to the computer.</summary>
    NotATty = 25,
}
