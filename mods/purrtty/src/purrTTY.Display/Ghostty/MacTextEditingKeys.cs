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
/// Only Option+Left/Right for now. Ghostty's Cmd binds (Cmd+Left → ^A,
/// Cmd+Right → ^E, Cmd+Backspace → ^U) are not mirrored: Cmd never reaches the PTY.
/// </remarks>
public static class MacTextEditingKeys
{
    /// <summary>
    /// The bytes to send instead of encoding <paramref name="key"/>, or null to
    /// encode it normally. Matches only Option alone (no Shift, Ctrl or Cmd),
    /// like Ghostty's <c>alt+left</c>/<c>alt+right</c> binds.
    /// </summary>
    public static string? Sequence(TerminalKey key, TerminalModifiers mods)
    {
        if (!mods.Alt || mods.Shift || mods.Ctrl || mods.Super)
        {
            return null;
        }

        return key switch
        {
            TerminalKey.ArrowLeft => "\u001bb",
            TerminalKey.ArrowRight => "\u001bf",
            _ => null,
        };
    }
}
