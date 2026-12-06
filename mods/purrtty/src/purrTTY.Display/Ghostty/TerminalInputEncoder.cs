using Brutal.ImGuiApi;
using purrTTY.Logging;
using PurrTTY.Terminal.Input;
using PurrTTY.Terminal.Sessions;
using TKeyMods = PurrTTY.Terminal.Input.KeyModifiers;

namespace purrTTY.Display.Ghostty;

/// <summary>
/// Encodes a frame's keyboard input — read from the <b>current</b> ImGui context's
/// IO — into PTY bytes for a terminal session: named keys, Ctrl/Alt chords, AltGr
/// text, printable text with surrogate pairing, and the Ctrl+Shift+C/V clipboard
/// chords. Shared by the 2D <see cref="TerminalWindow"/> and the in-world terminal
/// so both encode identically. The mouse path stays window-specific (it needs the
/// window's grid geometry).
/// <para>
/// Modifiers are the physical keys (<see cref="TerminalModifiers"/>), so on macOS
/// Ctrl is Ctrl, as in Ghostty, iTerm2 and Terminal.app. Cmd never reaches the
/// PTY there: Cmd+C and Cmd+V copy and paste, Cmd+Left/Right/Backspace send
/// Ghostty's ^A/^E/^U, and every other Cmd chord is dropped. Option is Alt (Ghostty's <c>macos-option-as-alt = true</c>, set on the
/// engine's encoder by <c>Ghostty.Vt.KeyEncoder</c>): Option+key sends ESC + key,
/// not the composed character. Option+Left/Right are word motion (ESC b / ESC f),
/// Ghostty's default macOS keybinds (<see cref="MacTextEditingKeys"/>).
/// </para>
/// </summary>
public static class TerminalInputEncoder
{
    private static readonly (ImGuiKey ImguiKey, TerminalKey Key)[] NamedKeys =
    {
        (ImGuiKey.Enter, TerminalKey.Enter),
        (ImGuiKey.KeypadEnter, TerminalKey.Enter),
        (ImGuiKey.Backspace, TerminalKey.Backspace),
        (ImGuiKey.Tab, TerminalKey.Tab),
        (ImGuiKey.Escape, TerminalKey.Escape),
        (ImGuiKey.UpArrow, TerminalKey.ArrowUp),
        (ImGuiKey.DownArrow, TerminalKey.ArrowDown),
        (ImGuiKey.RightArrow, TerminalKey.ArrowRight),
        (ImGuiKey.LeftArrow, TerminalKey.ArrowLeft),
        (ImGuiKey.Home, TerminalKey.Home),
        (ImGuiKey.End, TerminalKey.End),
        (ImGuiKey.Delete, TerminalKey.Delete),
        (ImGuiKey.Insert, TerminalKey.Insert),
        (ImGuiKey.PageUp, TerminalKey.PageUp),
        (ImGuiKey.PageDown, TerminalKey.PageDown),
        (ImGuiKey.F1, TerminalKey.F1), (ImGuiKey.F2, TerminalKey.F2), (ImGuiKey.F3, TerminalKey.F3),
        (ImGuiKey.F4, TerminalKey.F4), (ImGuiKey.F5, TerminalKey.F5), (ImGuiKey.F6, TerminalKey.F6),
        (ImGuiKey.F7, TerminalKey.F7), (ImGuiKey.F8, TerminalKey.F8), (ImGuiKey.F9, TerminalKey.F9),
        (ImGuiKey.F10, TerminalKey.F10), (ImGuiKey.F11, TerminalKey.F11), (ImGuiKey.F12, TerminalKey.F12),
    };

    private static readonly (ImGuiKey ImguiKey, TerminalKey Key)[] LetterKeys =
    {
        (ImGuiKey.A, TerminalKey.A), (ImGuiKey.B, TerminalKey.B), (ImGuiKey.C, TerminalKey.C),
        (ImGuiKey.D, TerminalKey.D), (ImGuiKey.E, TerminalKey.E), (ImGuiKey.F, TerminalKey.F),
        (ImGuiKey.G, TerminalKey.G), (ImGuiKey.H, TerminalKey.H), (ImGuiKey.I, TerminalKey.I),
        (ImGuiKey.J, TerminalKey.J), (ImGuiKey.K, TerminalKey.K), (ImGuiKey.L, TerminalKey.L),
        (ImGuiKey.M, TerminalKey.M), (ImGuiKey.N, TerminalKey.N), (ImGuiKey.O, TerminalKey.O),
        (ImGuiKey.P, TerminalKey.P), (ImGuiKey.Q, TerminalKey.Q), (ImGuiKey.R, TerminalKey.R),
        (ImGuiKey.S, TerminalKey.S), (ImGuiKey.T, TerminalKey.T), (ImGuiKey.U, TerminalKey.U),
        (ImGuiKey.V, TerminalKey.V), (ImGuiKey.W, TerminalKey.W), (ImGuiKey.X, TerminalKey.X),
        (ImGuiKey.Y, TerminalKey.Y), (ImGuiKey.Z, TerminalKey.Z),
    };

    private static readonly (ImGuiKey ImguiKey, TerminalKey Key)[] DigitKeys =
    {
        (ImGuiKey._0, TerminalKey.Digit0), (ImGuiKey._1, TerminalKey.Digit1),
        (ImGuiKey._2, TerminalKey.Digit2), (ImGuiKey._3, TerminalKey.Digit3),
        (ImGuiKey._4, TerminalKey.Digit4), (ImGuiKey._5, TerminalKey.Digit5),
        (ImGuiKey._6, TerminalKey.Digit6), (ImGuiKey._7, TerminalKey.Digit7),
        (ImGuiKey._8, TerminalKey.Digit8), (ImGuiKey._9, TerminalKey.Digit9),
    };

    // Ctrl+Space/[/\/] produce the NUL/ESC/FS/GS controls (and ESC-prefixed forms
    // under Alt); the engine's key encoder derives the byte from key + mods.
    private static readonly (ImGuiKey ImguiKey, TerminalKey Key)[] ControlPunctuationKeys =
    {
        (ImGuiKey.Space, TerminalKey.Space),
        (ImGuiKey.LeftBracket, TerminalKey.BracketLeft),
        (ImGuiKey.RightBracket, TerminalKey.BracketRight),
        (ImGuiKey.Backslash, TerminalKey.Backslash),
    };

    // The rest of the punctuation row, encoded from key presses only under Alt
    // (Alt+. → ESC . for readline's yank-last-arg, and so on). Alt-modified keys
    // never reach the text path, so without these they sent nothing.
    private static readonly (ImGuiKey ImguiKey, TerminalKey Key)[] AltPunctuationKeys =
    {
        (ImGuiKey.Period, TerminalKey.Period),
        (ImGuiKey.Comma, TerminalKey.Comma),
        (ImGuiKey.Slash, TerminalKey.Slash),
        (ImGuiKey.Semicolon, TerminalKey.Semicolon),
        (ImGuiKey.Apostrophe, TerminalKey.Quote),
        (ImGuiKey.GraveAccent, TerminalKey.Backquote),
        (ImGuiKey.Minus, TerminalKey.Minus),
        (ImGuiKey.Equal, TerminalKey.Equal),
    };

    // Opt-in keyboard input diagnostics. Set PURRTTY_KEY_DIAG=1 (or =true) before
    // launching KSA, reproduce the issue, then read the "[keydiag]" lines in the
    // log. (Documented at length in the original TerminalWindow.Input.cs.)
    private static readonly bool KeyDiag =
        Environment.GetEnvironmentVariable("PURRTTY_KEY_DIAG") is "1" or "true";

    /// <summary>
    /// Processes the current frame's keyboard input for <paramref name="session"/>,
    /// reading the current ImGui context's IO (<paramref name="io"/>). Optional
    /// <paramref name="suppress"/> skips a frame (e.g. to swallow the open hotkey);
    /// optional <paramref name="onInputSent"/> is raised whenever bytes were sent
    /// (the 2D window uses it to reset the cursor blink phase).
    /// </summary>
    public static void ProcessKeyboard(
        TerminalSession session, ImGuiIOPtr io, Func<bool>? suppress = null, Action? onInputSent = null)
    {
        if (suppress?.Invoke() == true)
        {
            return;
        }

        var phys = TerminalModifiers.Read(io);

        if (KeyDiag)
        {
            LogChordDiagnostics(io, phys);
        }

        if (OperatingSystem.IsMacOS())
        {
            // Cmd is the app's key on macOS (Ghostty, iTerm2, Terminal.app):
            // Cmd+C/V copy and paste, Ghostty's Cmd+Left/Right/Backspace binds
            // send ^A/^E/^U, and no other Cmd chord ever reaches the shell.
            if (phys.Super)
            {
                if (ImGui.IsKeyPressed(ImGuiKey.V))
                {
                    Paste(session, onInputSent);
                }
                else if (ImGui.IsKeyPressed(ImGuiKey.C))
                {
                    Copy(session);
                }
                else
                {
                    SendMacCmdBind(session, phys, ImGuiKey.LeftArrow, TerminalKey.ArrowLeft, onInputSent);
                    SendMacCmdBind(session, phys, ImGuiKey.RightArrow, TerminalKey.ArrowRight, onInputSent);
                    SendMacCmdBind(session, phys, ImGuiKey.Backspace, TerminalKey.Backspace, onInputSent);
                }

                return;
            }
        }
        else
        {
            // Standard terminal clipboard chords; never forwarded to the shell.
            if (phys.Ctrl && phys.Shift && ImGui.IsKeyPressed(ImGuiKey.V))
            {
                Paste(session, onInputSent);
                return;
            }

            if (phys.Ctrl && phys.Shift && ImGui.IsKeyPressed(ImGuiKey.C))
            {
                Copy(session);
                return;
            }
        }

        var mods = phys.ToKeyModifiers();

        bool macOS = OperatingSystem.IsMacOS();
        foreach (var (imguiKey, key) in NamedKeys)
        {
            if (ImGui.IsKeyPressed(imguiKey))
            {
                // Ghostty's macOS text-editing keybinds win over the encoder, as in
                // Ghostty itself (Option+Left/Right → ESC b / ESC f, word motion).
                if (macOS && MacTextEditingKeys.Sequence(key, phys) is { } sequence)
                {
                    Send(session, System.Text.Encoding.ASCII.GetBytes(sequence), onInputSent);
                    continue;
                }

                EncodeAndSend(session, new TerminalKeyEvent(key, KeyAction.Press, mods), onInputSent);
            }
        }

        // AltGr (Windows international layouts) is delivered as Ctrl+Alt with the
        // produced character in the ImGui character queue. When both are held AND
        // text arrived, the text is what the user typed (@, {, €, ...) — prefer it
        // over a spurious Ctrl+Alt chord (the standard terminal heuristic). macOS
        // has no AltGr: Option is Alt there, so its composed text is never typed.
        bool altGrText = !OperatingSystem.IsMacOS()
            && phys.Ctrl && phys.Alt && io.InputQueueCharacters.Count > 0;

        // Ctrl/Alt-modified keys never enter the ImGui character queue, so they are
        // encoded from key presses: Ctrl+letter controls, Alt+letter Meta chords,
        // Ctrl/Alt+digit, the Ctrl punctuation controls (NUL/ESC/FS/GS) and
        // Alt+punctuation.
        if ((phys.Ctrl || phys.Alt) && !altGrText)
        {
            foreach (var (imguiKey, key) in LetterKeys)
            {
                if (ImGui.IsKeyPressed(imguiKey))
                {
                    EncodeAndSend(session, new TerminalKeyEvent(key, KeyAction.Press, mods), onInputSent);
                }
            }

            foreach (var (imguiKey, key) in DigitKeys)
            {
                if (ImGui.IsKeyPressed(imguiKey))
                {
                    EncodeAndSend(session, new TerminalKeyEvent(key, KeyAction.Press, mods), onInputSent);
                }
            }

            foreach (var (imguiKey, key) in ControlPunctuationKeys)
            {
                if (ImGui.IsKeyPressed(imguiKey))
                {
                    EncodeAndSend(session, new TerminalKeyEvent(key, KeyAction.Press, mods), onInputSent);
                }
            }

            if (phys.Alt)
            {
                foreach (var (imguiKey, key) in AltPunctuationKeys)
                {
                    if (ImGui.IsKeyPressed(imguiKey))
                    {
                        EncodeAndSend(session, new TerminalKeyEvent(key, KeyAction.Press, mods), onInputSent);
                    }
                }
            }
        }

        // Printable text. Skip when Ctrl/Alt are held (command combos handled above)
        // unless it's AltGr input, where the queued characters ARE the typed text.
        if (((!phys.Ctrl && !phys.Alt) || altGrText) && io.InputQueueCharacters.Count > 0)
        {
            int count = io.InputQueueCharacters.Count;
            Span<char> chars = stackalloc char[2];
            Span<byte> utf8 = stackalloc byte[4];
            for (int i = 0; i < count; i++)
            {
                char ch = (char)io.InputQueueCharacters[i];

                // Astral-plane input arrives as two queue entries (a UTF-16 surrogate
                // pair); encode the pair as one code point — a lone half yields U+FFFD.
                if (char.IsHighSurrogate(ch))
                {
                    if (i + 1 < count && char.IsLowSurrogate((char)io.InputQueueCharacters[i + 1]))
                    {
                        chars[0] = ch;
                        chars[1] = (char)io.InputQueueCharacters[++i];
                        Send(session, utf8[..System.Text.Encoding.UTF8.GetBytes(chars, utf8)], onInputSent);
                    }

                    continue; // unpaired high surrogate: drop
                }

                if (char.IsLowSurrogate(ch) || ch < 32 || ch == 127)
                {
                    continue;
                }

                chars[0] = ch;
                Send(session, utf8[..System.Text.Encoding.UTF8.GetBytes(chars[..1], utf8)], onInputSent);
            }
        }
    }

    private static void SendMacCmdBind(
        TerminalSession session, TerminalModifiers phys, ImGuiKey imguiKey, TerminalKey key, Action? onInputSent)
    {
        if (ImGui.IsKeyPressed(imguiKey) && MacTextEditingKeys.Sequence(key, phys) is { } sequence)
        {
            Send(session, System.Text.Encoding.ASCII.GetBytes(sequence), onInputSent);
        }
    }

    private static void EncodeAndSend(TerminalSession session, in TerminalKeyEvent keyEvent, Action? onInputSent)
    {
        Span<byte> buf = stackalloc byte[64];
        int n = session.Surface.EncodeKey(keyEvent, buf);
        if (KeyDiag)
        {
            string text = string.IsNullOrEmpty(keyEvent.Text) ? "-" : keyEvent.Text;
            string bytes = n > 0 ? Convert.ToHexString(buf[..n]) : "";
            ModLog.Log.Info(
                $"[keydiag] send key={keyEvent.Key} action={keyEvent.Action} mods={keyEvent.Modifiers} " +
                $"text={text} bytes=[{bytes}] ({n})");
        }

        if (n > 0)
        {
            Send(session, buf[..n], onInputSent);
        }
    }

    private static void Send(TerminalSession session, ReadOnlySpan<byte> bytes, Action? onInputSent)
    {
        session.SendInput(bytes);
        onInputSent?.Invoke();
    }

    private static void Copy(TerminalSession session)
    {
        var text = session.Surface.GetSelectionText();
        if (!string.IsNullOrEmpty(text))
        {
            ImGui.SetClipboardText(text);
        }
    }

    private static void Paste(TerminalSession session, Action? onInputSent)
    {
        var text = ImGui.GetClipboardText();
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        var encoded = session.Surface.EncodePaste(System.Text.Encoding.UTF8.GetBytes(text));
        Send(session, encoded, onInputSent);
    }

    /// <summary>
    /// Reads the physical Shift/Ctrl/Alt into terminal key modifiers, with ImGui's
    /// macOS Ctrl/Cmd swap undone (<see cref="TerminalModifiers"/>).
    /// </summary>
    public static TKeyMods ReadModifiers(ImGuiIOPtr io) => TerminalModifiers.Read(io).ToKeyModifiers();

    private static void LogChordDiagnostics(ImGuiIOPtr io, TerminalModifiers phys)
    {
        LogKeyGroup(io, phys, LetterKeys);
        LogKeyGroup(io, phys, DigitKeys);
        LogKeyGroup(io, phys, ControlPunctuationKeys);
        LogKeyGroup(io, phys, AltPunctuationKeys);
    }

    private static void LogKeyGroup(
        ImGuiIOPtr io, TerminalModifiers phys, (ImGuiKey ImguiKey, TerminalKey Key)[] group)
    {
        foreach (var (imguiKey, key) in group)
        {
            if (!ImGui.IsKeyPressed(imguiKey, repeat: true))
            {
                continue;
            }

            // Plain text input is handled by the character queue, not the chord path.
            bool printable = !phys.Ctrl && !phys.Alt && !phys.Super && io.InputQueueCharacters.Count > 0;
            if (printable)
            {
                continue;
            }

            bool edge = ImGui.IsKeyPressed(imguiKey, repeat: false);
            ModLog.Log.Info(
                $"[keydiag] press key={key} {(edge ? "edge" : "repeat")} " +
                $"ctrl={phys.Ctrl} alt={phys.Alt} shift={phys.Shift} super={phys.Super} " +
                $"imguiCtrl={io.KeyCtrl} imguiSuper={io.KeySuper} macBehaviors={io.ConfigMacOSXBehaviors} " +
                $"chars={io.InputQueueCharacters.Count}");
        }
    }
}
