namespace purrTTY.Core.Terminal;

/// <summary>
///     Interface for managing shell processes and their lifecycle.
///     Provides bidirectional data flow between terminal emulator and shell process.
/// </summary>
public interface IProcessManager : IDisposable
{
    /// <summary>
    ///     Gets whether a shell process is currently running.
    /// </summary>
    bool IsRunning { get; }

    /// <summary>
    ///     Gets the process ID of the running shell, or null if no process is running.
    /// </summary>
    int? ProcessId { get; }

    /// <summary>
    ///     Gets the exit code of the last process, or null if no process has exited.
    /// </summary>
    int? ExitCode { get; }

    /// <summary>
    ///     Starts a new shell process with the specified options.
    /// </summary>
    /// <param name="options">Launch options for the shell process</param>
    /// <param name="cancellationToken">Cancellation token for the operation</param>
    /// <returns>A task that completes when the process has started</returns>
    /// <exception cref="InvalidOperationException">Thrown if a process is already running</exception>
    /// <exception cref="ProcessStartException">Thrown if the process fails to start</exception>
    Task StartAsync(ProcessLaunchOptions options, CancellationToken cancellationToken = default);

    /// <summary>
    ///     Stops the currently running shell process.
    /// </summary>
    /// <param name="cancellationToken">Cancellation token for the operation</param>
    /// <returns>A task that completes when the process has stopped</returns>
    Task StopAsync(CancellationToken cancellationToken = default);

    /// <summary>
    ///     Writes data to the shell process stdin. Never blocks: the real PTY
    ///     backends queue the bytes for a dedicated writer thread (a PTY write can
    ///     block indefinitely while the child is not reading its input, and this is
    ///     called on the render tick thread). Write failures are reported through
    ///     <see cref="ProcessError"/> rather than thrown.
    /// </summary>
    /// <param name="data">The data to write</param>
    /// <exception cref="InvalidOperationException">Thrown if no process is running</exception>
    void Write(ReadOnlySpan<byte> data);

    /// <summary>
    ///     Writes string data to the shell process stdin (same non-blocking,
    ///     queued semantics as the byte overload).
    /// </summary>
    /// <param name="text">The text to write (will be converted to UTF-8)</param>
    /// <exception cref="InvalidOperationException">Thrown if no process is running</exception>
    void Write(string text);

    /// <summary>
    ///     Resizes the shell process terminal dimensions.
    /// </summary>
    /// <param name="width">New width in columns</param>
    /// <param name="height">New height in rows</param>
    /// <exception cref="InvalidOperationException">Thrown if no process is running</exception>
    void Resize(int width, int height);

    /// <summary>
    ///     Resizes the terminal and tells the program the cell size in pixels (the PTY winsize's
    ///     pixel fields, where the platform has them). Implementations without pixel support
    ///     resize the grid only.
    /// </summary>
    /// <param name="width">New width in columns</param>
    /// <param name="height">New height in rows</param>
    /// <param name="cellPixelWidth">Cell width in pixels (0 = unknown)</param>
    /// <param name="cellPixelHeight">Cell height in pixels (0 = unknown)</param>
    void Resize(int width, int height, int cellPixelWidth, int cellPixelHeight) => Resize(width, height);

    /// <summary>
    ///     Event raised when data is received from the shell process stdout/stderr.
    /// </summary>
    event EventHandler<DataReceivedEventArgs>? DataReceived;

    /// <summary>
    ///     Event raised when the shell process exits.
    /// </summary>
    event EventHandler<ProcessExitedEventArgs>? ProcessExited;

    /// <summary>
    ///     Event raised when an error occurs during process operations.
    /// </summary>
    event EventHandler<ProcessErrorEventArgs>? ProcessError;
}
