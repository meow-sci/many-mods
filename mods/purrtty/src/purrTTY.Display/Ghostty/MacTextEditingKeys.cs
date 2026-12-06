using PurrTTY.Terminal.Input;

namespace purrTTY.Display.Ghostty;

/// <summary>
/// Ghostty's default macOS "natural text editing" keybinds that purrTTY mirrors.
/// Ghostty sends these as fixed legacy sequences ahead of its key encoder (also
/// under the kitty keyboard protocol), so readline/zle word motion works without
/// any shell config: <c>\e[1;3D</c>, the encoder's Alt+Left, is unbound in zsh
/// and bash and prints as <c>;3D</c>.
/// </summary>
/// <remarks>
/// Option+Left/Right → ESC b / ESC f (word motion) and Cmd+Left → ^A,
/// Cmd+Right → ^E, Cmd+Backspace → ^U (line start, line end, kill line). These
/// fixed bytes are the only way Cmd reaches the PTY; no Cmd chord is encoded.
/// </remarks>
public static class MacTextEditingKeys
{
    /// <summary>
    /// The bytes to send instead of encoding <paramref name="key"/>, or null to
    /// encode it normally. Each bind matches its modifier alone (Option only, or
    /// Cmd only, with no Shift or Ctrl), like Ghostty's <c>alt+…</c>/<c>super+…</c> binds.
    /// </summary>
    public static string? Sequence(TerminalKey key, TerminalModifiers mods)
    {
        if (mods.Shift || mods.Ctrl || mods.Alt == mods.Super)
        {
            return null; // neither or both of Option/Cmd, or extra modifiers
        }

        if (mods.Alt)
        {
            return key switch
            {
                TerminalKey.ArrowLeft => "\u001bb",
                TerminalKey.ArrowRight => "\u001bf",
                _ => null,
            };
        }

        return key switch
        {
            TerminalKey.ArrowLeft => "\u0001",
            TerminalKey.ArrowRight => "\u0005",
            TerminalKey.Backspace => "\u0015",
            _ => null,
        };
    }
}
