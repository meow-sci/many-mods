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
/// <para>
/// Every key reaches the engine's encoder as Ghostty's apprt delivers it: a press,
/// then repeats while held, then a release, plus the modifier keys themselves. The
/// encoder decides what each event is worth for the app's kitty keyboard flags
/// (nothing for a release in legacy mode; <c>CSI 119;1:3u</c> under "report event
/// types"). Every reported press is paired with one release to the same terminal,
/// even when focus leaves mid-press (<see cref="HeldKeys"/>). Under "report all keys
/// as escape codes" text keys go through the encoder too, with their typed text
/// attached; otherwise typed text is sent as text, as before.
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

    // The modifier keys themselves, reported (press and release) when an app asks
    // for "report all keys as escape codes": terminal-doom fires on Ctrl and runs on
    // Shift. ImGui's macOS Ctrl/Super key swap is undone as for the modifier flags
    // (TerminalModifiers), so these are the physical keys. Super is never reported,
    // as in the modifier flags (Cmd never reaches the PTY on macOS).
    private static readonly (ImGuiKey ImguiKey, TerminalKey Key)[] ModifierKeys =
    {
        (ImGuiKey.LeftShift, TerminalKey.ShiftLeft), (ImGuiKey.RightShift, TerminalKey.ShiftRight),
        (ImGuiKey.LeftCtrl, TerminalKey.ControlLeft), (ImGuiKey.RightCtrl, TerminalKey.ControlRight),
        (ImGuiKey.LeftAlt, TerminalKey.AltLeft), (ImGuiKey.RightAlt, TerminalKey.AltRight),
    };

    private static readonly (ImGuiKey ImguiKey, TerminalKey Key)[] MacSwappedModifierKeys =
    {
        (ImGuiKey.LeftShift, TerminalKey.ShiftLeft), (ImGuiKey.RightShift, TerminalKey.ShiftRight),
        (ImGuiKey.LeftSuper, TerminalKey.ControlLeft), (ImGuiKey.RightSuper, TerminalKey.ControlRight),
        (ImGuiKey.LeftAlt, TerminalKey.AltLeft), (ImGuiKey.RightAlt, TerminalKey.AltRight),
    };

    // Every key with a TerminalKey mapping, for looking a held key's ImGui key back up.
    private static readonly Dictionary<TerminalKey, ImGuiKey> ImguiKeyOf = BuildReverseMap();

    // One terminal holds the keyboard at a time (the 2D window and the in-world
    // terminal are mutually exclusive), so one set of owed releases suffices.
    private static readonly HeldKeys Held = new();
    private static int _lastKeyboardFrame = -1;

    // Per-frame scratch for text keys under "report all keys" (no per-frame allocation).
    private static readonly List<(TerminalKey Key, KeyAction Action)> TextKeyEvents = new();
    private static readonly List<string> TypedCharacters = new();
    private static readonly string?[] TextPerKey = new string?[64];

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
        _lastKeyboardFrame = ImGui.GetFrameCount();
        var phys = TerminalModifiers.Read(io);
        var mods = phys.ToKeyModifiers();

        // Owed releases go out first, every frame, before any early return below: a
        // key let go during a suppressed frame or under a Cmd chord must still be
        // reported, or a kitty app keeps it held forever.
        if (Held.Owner is TerminalSession previous && !ReferenceEquals(previous, session))
        {
            ReleaseHeldKeys(previous);
        }

        ReleaseLiftedKeys(session, mods, onInputSent);

        if (suppress?.Invoke() == true)
        {
            return;
        }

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

        bool macOS = OperatingSystem.IsMacOS();
        var kitty = session.Surface.KittyKeyboardFlags;
        bool reportAll = (kitty & KittyKeyboardFlags.ReportAll) != 0;

        // The modifier keys themselves. Only the press edge: modifier keys do not
        // auto-repeat in Ghostty. The encoder emits nothing for them unless the app
        // asked for "report all keys as escape codes".
        foreach (var (imguiKey, key) in io.ConfigMacOSXBehaviors ? MacSwappedModifierKeys : ModifierKeys)
        {
            if (ImGui.IsKeyPressed(imguiKey, repeat: false))
            {
                PressAndSend(session, key, KeyAction.Press, mods, null, onInputSent);
            }
        }

        foreach (var (imguiKey, key) in NamedKeys)
        {
            if (KeyActionThisFrame(imguiKey) is not { } action)
            {
                continue;
            }

            // Ghostty's macOS text-editing keybinds win over the encoder, as in
            // Ghostty itself (Option+Left/Right → ESC b / ESC f, word motion). A
            // keybind consumes the key: no release is reported for it.
            if (macOS && MacTextEditingKeys.Sequence(key, phys) is { } sequence)
            {
                Send(session, System.Text.Encoding.ASCII.GetBytes(sequence), onInputSent);
                continue;
            }

            PressAndSend(session, key, action, mods, null, onInputSent);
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
            SendChordKeys(session, LetterKeys, mods, onInputSent);
            SendChordKeys(session, DigitKeys, mods, onInputSent);
            SendChordKeys(session, ControlPunctuationKeys, mods, onInputSent);
            if (phys.Alt)
            {
                SendChordKeys(session, AltPunctuationKeys, mods, onInputSent);
            }

            return;
        }

        CollectTypedCharacters(io);

        if (reportAll && !altGrText)
        {
            // "Report all keys as escape codes" (terminal-doom, CSI > 31 u): text
            // keys are key events too, each with its typed text attached, so the
            // app sees press/repeat/release for W instead of a bare "w". Text with
            // no key behind it (an IME commit, the numpad) is still sent as text.
            CollectTextKeyEvents();
            if (TextKeyEvents.Count > 0)
            {
                int count = Math.Min(TextKeyEvents.Count, TextPerKey.Length);
                HeldKeys.PairText(count, TypedCharacters, TextPerKey);
                for (int i = 0; i < count; i++)
                {
                    var (key, action) = TextKeyEvents[i];
                    PressAndSend(session, key, action, mods, TextPerKey[i], onInputSent);
                }

                return;
            }
        }
        else
        {
            // Text keys send their typed text (below), but their press is still
            // recorded so the release is reported: under "report event types"
            // Ghostty sends CSI 119;1:3u when W comes up even though its press
            // was the plain text "w".
            RecordTextKeyPresses(session, LetterKeys);
            RecordTextKeyPresses(session, DigitKeys);
            RecordTextKeyPresses(session, ControlPunctuationKeys);
            RecordTextKeyPresses(session, AltPunctuationKeys);
        }

        // Printable text: plain keys, Shift, or AltGr input (where the queued
        // characters ARE the typed text).
        foreach (var text in TypedCharacters)
        {
            Send(session, text, onInputSent);
        }
    }

    /// <summary>
    /// Call once per frame after every terminal had its chance at the keyboard. When
    /// no terminal processed keyboard input this frame (focus moved to the game or a
    /// window was hidden), the keys still held are reported released now rather than
    /// whenever that terminal next gets focus.
    /// </summary>
    public static void EndFrame()
    {
        if (Held.Owner is TerminalSession owner && _lastKeyboardFrame != ImGui.GetFrameCount())
        {
            ReleaseHeldKeys(owner);
        }
    }

    /// <summary>
    /// Reports the release of every key still held for <paramref name="session"/>:
    /// call it when that terminal stops receiving keyboard input (focus left it), so
    /// a kitty keyboard app never sees a key held forever. No-op for other terminals.
    /// </summary>
    public static void ReleaseHeldKeys(TerminalSession session)
    {
        if (!ReferenceEquals(Held.Owner, session))
        {
            return;
        }

        Span<TerminalKey> released = stackalloc TerminalKey[Held.Count];
        int n = Held.TakeAll(released);
        try
        {
            for (int i = 0; i < n; i++)
            {
                EncodeAndSend(session, new TerminalKeyEvent(released[i], KeyAction.Release, TKeyMods.None), null);
            }
        }
        catch (ObjectDisposedException)
        {
            // The terminal closed while keys were held: nobody is owed a release.
        }
    }

    private static void ReleaseLiftedKeys(TerminalSession session, TKeyMods mods, Action? onInputSent)
    {
        if (Held.Count == 0)
        {
            return;
        }

        Span<TerminalKey> lifted = stackalloc TerminalKey[Held.Count];
        int n = Held.TakeLifted(IsKeyDown, lifted);
        for (int i = 0; i < n; i++)
        {
            EncodeAndSend(session, new TerminalKeyEvent(lifted[i], KeyAction.Release, mods), onInputSent);
        }
    }

    // A held key is down while either of its ImGui keys is (the macOS Ctrl/Super
    // swap means ControlLeft may be LeftSuper there).
    private static bool IsKeyDown(TerminalKey key) => key switch
    {
        TerminalKey.ControlLeft => ImGui.IsKeyDown(ImGuiKey.LeftCtrl) || ImGui.IsKeyDown(ImGuiKey.LeftSuper),
        TerminalKey.ControlRight => ImGui.IsKeyDown(ImGuiKey.RightCtrl) || ImGui.IsKeyDown(ImGuiKey.RightSuper),
        TerminalKey.Enter => ImGui.IsKeyDown(ImGuiKey.Enter) || ImGui.IsKeyDown(ImGuiKey.KeypadEnter),
        _ => ImguiKeyOf.TryGetValue(key, out var imguiKey) && ImGui.IsKeyDown(imguiKey),
    };

    // Press on the down edge, Repeat on ImGui's auto-repeat ticks, null otherwise.
    private static KeyAction? KeyActionThisFrame(ImGuiKey imguiKey)
    {
        if (ImGui.IsKeyPressed(imguiKey, repeat: false))
        {
            return KeyAction.Press;
        }

        return ImGui.IsKeyPressed(imguiKey, repeat: true) ? KeyAction.Repeat : null;
    }

    private static void SendChordKeys(
        TerminalSession session, (ImGuiKey ImguiKey, TerminalKey Key)[] group, TKeyMods mods, Action? onInputSent)
    {
        foreach (var (imguiKey, key) in group)
        {
            if (KeyActionThisFrame(imguiKey) is { } action)
            {
                PressAndSend(session, key, action, mods, null, onInputSent);
            }
        }
    }

    private static void RecordTextKeyPresses(TerminalSession session, (ImGuiKey ImguiKey, TerminalKey Key)[] group)
    {
        foreach (var (imguiKey, key) in group)
        {
            if (ImGui.IsKeyPressed(imguiKey, repeat: false))
            {
                Held.Press(session, key);
            }
        }
    }

    private static void CollectTextKeyEvents()
    {
        TextKeyEvents.Clear();
        AddTextKeyEvents(LetterKeys);
        AddTextKeyEvents(DigitKeys);
        AddTextKeyEvents(ControlPunctuationKeys);
        AddTextKeyEvents(AltPunctuationKeys);
    }

    private static void AddTextKeyEvents((ImGuiKey ImguiKey, TerminalKey Key)[] group)
    {
        foreach (var (imguiKey, key) in group)
        {
            if (KeyActionThisFrame(imguiKey) is { } action)
            {
                TextKeyEvents.Add((key, action));
            }
        }
    }

    // The frame's typed text, one entry per code point. Astral-plane input arrives
    // as two queue entries (a UTF-16 surrogate pair) and is joined; a lone half and
    // control characters are dropped.
    private static void CollectTypedCharacters(ImGuiIOPtr io)
    {
        TypedCharacters.Clear();
        int count = io.InputQueueCharacters.Count;
        for (int i = 0; i < count; i++)
        {
            char ch = (char)io.InputQueueCharacters[i];
            if (char.IsHighSurrogate(ch))
            {
                if (i + 1 < count && char.IsLowSurrogate((char)io.InputQueueCharacters[i + 1]))
                {
                    TypedCharacters.Add(string.Create(2, (ch, (char)io.InputQueueCharacters[++i]), static (span, pair) =>
                    {
                        span[0] = pair.Item1;
                        span[1] = pair.Item2;
                    }));
                }

                continue; // unpaired high surrogate: drop
            }

            if (char.IsLowSurrogate(ch) || ch < 32 || ch == 127)
            {
                continue;
            }

            TypedCharacters.Add(CharString(ch));
        }
    }

    // Records a press as owed a release, then encodes and sends the event.
    private static void PressAndSend(
        TerminalSession session, TerminalKey key, KeyAction action, TKeyMods mods, string? text, Action? onInputSent)
    {
        if (action == KeyAction.Press)
        {
            Held.Press(session, key);
        }

        EncodeAndSend(session, new TerminalKeyEvent(key, action, mods, text), onInputSent);
    }

    private static Dictionary<TerminalKey, ImGuiKey> BuildReverseMap()
    {
        var map = new Dictionary<TerminalKey, ImGuiKey>();
        foreach (var group in new[] { NamedKeys, LetterKeys, DigitKeys, ControlPunctuationKeys, AltPunctuationKeys, ModifierKeys })
        {
            foreach (var (imguiKey, key) in group)
            {
                map.TryAdd(key, imguiKey);
            }
        }

        return map;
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

    private static void Send(TerminalSession session, string text, Action? onInputSent)
    {
        Span<byte> utf8 = stackalloc byte[8];
        int n = System.Text.Encoding.UTF8.GetBytes(text, utf8);
        Send(session, utf8[..n], onInputSent);
    }

    // ASCII characters are cached so plain typing allocates nothing per key.
    private static readonly string[] AsciiStrings = BuildAsciiStrings();

    private static string CharString(char ch) => ch < 128 ? AsciiStrings[ch] : ch.ToString();

    private static string[] BuildAsciiStrings()
    {
        var strings = new string[128];
        for (int i = 0; i < strings.Length; i++)
        {
            strings[i] = ((char)i).ToString();
        }

        return strings;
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
