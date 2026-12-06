using Ghostty.Vt.Enums;
using Ghostty.Vt.Internals;
using Ghostty.Vt.Native;
using Ghostty.Vt.Types;

namespace Ghostty.Vt;

public sealed class TerminalOptions
{
    internal DelegatePinner Pinner { get; } = new();

    // Notification callbacks (void return) — native pushes data or event to managed code.
    // Note: there is no PWD-change callback in the native API; PWD changes are
    // observable only indirectly (an OnPwdChanged property here would silently
    // never fire — it was removed for exactly that reason).
    public Action<ReadOnlySpan<byte>>? OnWritePty { get; set; }
    public Action? OnBell { get; set; }
    public Action? OnTitleChanged { get; set; }

    // Data-returning callbacks — managed code must return bytes (or null for empty/default)
    public Func<byte[]?>? OnEnquiry { get; set; }
    public Func<byte[]?>? OnXtversion { get; set; }

    // Fill-and-return callbacks — managed code returns data or null to ignore the query
    public Func<(ushort Rows, ushort Cols, uint CellWidth, uint CellHeight)?>? OnSize { get; set; }
    public Func<ColorScheme?>? OnColorScheme { get; set; }
    public Func<DeviceAttributes?>? OnDeviceAttributes { get; set; }

    /// <summary>
    /// Maximum scrollback buffer size in <b>bytes</b>, applied right after creation as
    /// <c>GHOSTTY_TERMINAL_OPT_SCROLLBACK_MAX_BYTES</c> (the engine's own default is only
    /// 10,000 bytes). purrtty addition. Defaults to ~10&#160;MiB.
    /// </summary>
    public nuint MaxScrollback { get; set; } = 10 * 1024 * 1024;
}
