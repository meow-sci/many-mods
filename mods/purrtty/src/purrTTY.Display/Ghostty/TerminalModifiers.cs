using Brutal.ImGuiApi;
using TKeyMods = PurrTTY.Terminal.Input.KeyModifiers;

namespace purrTTY.Display.Ghostty;

/// <summary>
/// The modifier keys the user is physically holding, with Dear ImGui's macOS
/// Ctrl/Cmd swap undone. A terminal needs the real Ctrl (Ctrl+L must reach the
/// shell as <c>0x0C</c>), whereas ImGui reports Cmd as Ctrl on macOS.
/// </summary>
/// <remarks>
/// Since Dear ImGui 1.90.7, <c>ImGuiIO::AddKeyEvent</c> swaps <c>ImGuiMod_Ctrl</c>
/// and <c>ImGuiMod_Super</c> (and the Left/Right Ctrl/Super keys) whenever
/// <c>io.ConfigMacOSXBehaviors</c> is set, which is the default on Apple builds.
/// KSA ships 1.92.2, so on macOS <c>io.KeyCtrl</c> means Cmd and
/// <c>io.KeySuper</c> means Ctrl. The swap is undone here from the flag rather
/// than the OS, so it stays right if KSA ever turns the flag off.
/// </remarks>
public readonly record struct TerminalModifiers(bool Shift, bool Ctrl, bool Alt, bool Super)
{
    /// <summary>Reads the physical modifiers from the current ImGui IO.</summary>
    public static TerminalModifiers Read(ImGuiIOPtr io) =>
        FromImGui(io.KeyShift, io.KeyCtrl, io.KeyAlt, io.KeySuper, io.ConfigMacOSXBehaviors);

    /// <summary>
    /// Undoes ImGui's macOS Ctrl/Super swap. Pure, so the mapping is unit-testable
    /// without an ImGui context.
    /// </summary>
    public static TerminalModifiers FromImGui(
        bool keyShift, bool keyCtrl, bool keyAlt, bool keySuper, bool macOSXBehaviors) =>
        macOSXBehaviors
            ? new TerminalModifiers(keyShift, Ctrl: keySuper, keyAlt, Super: keyCtrl)
            : new TerminalModifiers(keyShift, keyCtrl, keyAlt, keySuper);

    /// <summary>
    /// The modifiers sent to the engine's key and mouse encoders: Shift, Ctrl and
    /// Alt only. Super (Cmd on macOS, Win/Meta elsewhere) is never sent, as before.
    /// </summary>
    public TKeyMods ToKeyModifiers()
    {
        var mods = TKeyMods.None;
        if (Shift) mods |= TKeyMods.Shift;
        if (Ctrl) mods |= TKeyMods.Ctrl;
        if (Alt) mods |= TKeyMods.Alt;
        return mods;
    }
}
