using Ghostty.Vt.Internals;
using Ghostty.Vt.Native;

namespace Ghostty.Vt;

public sealed class KeyEncoder : IDisposable
{
    private readonly KeyEncoderSafeHandle _handle;

    public unsafe KeyEncoder()
    {
        nint handle;
        var result = NativeMethods.ghostty_key_encoder_new(nint.Zero, &handle);
        GhosttyException.ThrowIfFailure(result);
        _handle = new KeyEncoderSafeHandle(handle);
    }

    // purrtty addition: GHOSTTY_KEY_ENCODER_OPT_MACOS_OPTION_AS_ALT (key/encoder.h).
    private const int MacosOptionAsAltOption = 7;

    /// <summary>
    /// purrtty addition: libghostty's macOS option-as-alt setting, the engine side
    /// of Ghostty's <c>macos-option-as-alt</c>. With <see cref="OptionAsAlt.True"/>,
    /// Option+key encodes as Alt (ESC + key, or the kitty Alt form) instead of the
    /// character macOS composes. purrTTY defaults it to <c>True</c>; upstream's
    /// default is <c>False</c>. Engine builds for other platforms ignore it.
    /// </summary>
    public OptionAsAlt MacosOptionAsAlt { get; set; } = OptionAsAlt.True;

    public void ConfigureFromTerminal(Terminal terminal)
    {
        ObjectDisposedException.ThrowIf(_handle.IsInvalid, this);
        NativeMethods.ghostty_key_encoder_set_from_terminal(
            _handle.DangerousGetHandle(), terminal.NativeHandle);

        // purrtty addition: set_from_terminal resets option-as-alt to false (it is
        // not terminal state), so re-apply ours after every call. The result is
        // ignored like set_from_terminal's: a failure here must not stop key input.
        ApplyMacosOptionAsAlt();
    }

    private unsafe void ApplyMacosOptionAsAlt()
    {
        int value = (int)MacosOptionAsAlt;
        NativeMethods.ghostty_key_encoder_set(
            _handle.DangerousGetHandle(), MacosOptionAsAltOption, &value);
    }

    public unsafe byte[] Encode(KeyEvent keyEvent)
    {
        ObjectDisposedException.ThrowIf(_handle.IsInvalid, this);
        Span<byte> buf = stackalloc byte[256];
        fixed (byte* ptr = buf)
        {
            nuint len;
            var result = NativeMethods.ghostty_key_encoder_encode(
                _handle.DangerousGetHandle(), keyEvent.NativeHandle, ptr, 256, &len);
            GhosttyException.ThrowIfFailure(result);
            // purrtty fix: copy out of the stack buffer while it is still alive.
            // Returning a span into `buf` (upstream behavior) is a
            // use-after-scope (the stackalloc is freed when this method
            // returns); the caller then reads clobbered stack memory. That was
            // the real cause of the cross-platform "first-use misfire" (garbage
            // byte read: 0x00 on macOS, 0xB0 on Windows x64).
            return buf[..(int)len].ToArray();
        }
    }

    public void Dispose() => _handle.Dispose();

    private sealed class KeyEncoderSafeHandle : GhosttySafeHandle
    {
        public KeyEncoderSafeHandle(nint handle) { SetHandle(handle); }
        protected override void Free(nint h) => NativeMethods.ghostty_key_encoder_free(h);
        public new nint DangerousGetHandle() => handle;
    }
}

/// <summary>
/// purrtty addition: <c>GhosttyOptionAsAlt</c> (key/encoder.h), which Option keys
/// libghostty treats as Alt on macOS.
/// </summary>
public enum OptionAsAlt
{
    False = 0,
    True = 1,
    Left = 2,
    Right = 3,
}
