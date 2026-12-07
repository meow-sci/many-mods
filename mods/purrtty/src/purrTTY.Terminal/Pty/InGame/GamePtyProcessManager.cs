using System.Text;
using purrTTY.Core.Terminal;
using purrTTY.Pty;

namespace PurrTTY.Terminal.Pty.InGame;

/// <summary>
/// Lets a <see cref="Sessions.TerminalSession"/> drive an in-game <see cref="GamePty"/> instead of
/// an OS process, as <see cref="CustomShellPtyBridge"/> does for in-process shells: the session's
/// input (<see cref="Write(ReadOnlySpan{byte})"/>) goes to the PTY's stdin through its input line
/// discipline, and <see cref="Deliver"/> raises <see cref="DataReceived"/> with the PTY's processed
/// output. There is no process: it "runs" until disposed, and <see cref="Resize"/> does nothing
/// because the PTY, not a screen, owns the size. Main thread only (the session's tick thread).
/// </summary>
public sealed class GamePtyProcessManager : IProcessManager
{
    private readonly GamePty _pty;
    private bool _disposed;

    /// <summary>A manager over <paramref name="pty"/>.</summary>
    public GamePtyProcessManager(GamePty pty) => _pty = pty ?? throw new ArgumentNullException(nameof(pty));

    /// <summary>
    /// While true, writes are terminal replies (the emulator answering DSR/DA during
    /// <c>BuildFrame</c>): queued untagged and without <c>ISIG</c>. Set by <see cref="GamePtySession"/>.
    /// </summary>
    internal bool ReplyMode { get; set; }

    /// <summary>The view tag input written now is attributed to (set by the view sending it).</summary>
    internal int CurrentViewTag { get; set; }

    /// <inheritdoc/>
    public bool IsRunning => !_disposed;

    /// <inheritdoc/>
    public int? ProcessId => null;

    /// <inheritdoc/>
    public int? ExitCode => null;

    /// <inheritdoc/>
    public event EventHandler<DataReceivedEventArgs>? DataReceived;

    /// <inheritdoc/>
    public event EventHandler<ProcessExitedEventArgs>? ProcessExited { add { } remove { } }

    /// <inheritdoc/>
    public event EventHandler<ProcessErrorEventArgs>? ProcessError { add { } remove { } }

    /// <inheritdoc/>
    public Task StartAsync(ProcessLaunchOptions options, CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc/>
    public Task StopAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;

    /// <inheritdoc/>
    public void Write(ReadOnlySpan<byte> data)
    {
        if (_disposed || data.IsEmpty) return;
        if (ReplyMode) _pty.MasterReply(data);
        else _pty.MasterInput(data, CurrentViewTag);
    }

    /// <inheritdoc/>
    public void Write(string text) => Write(Encoding.UTF8.GetBytes(text));

    /// <inheritdoc/>
    public void Resize(int width, int height)
    {
    }

    /// <summary>Hands processed PTY output to the session (and so to the emulator).</summary>
    internal void Deliver(ReadOnlyMemory<byte> data)
    {
        if (!_disposed && !data.IsEmpty) DataReceived?.Invoke(this, new DataReceivedEventArgs(data));
    }

    /// <inheritdoc/>
    public void Dispose() => _disposed = true;
}
