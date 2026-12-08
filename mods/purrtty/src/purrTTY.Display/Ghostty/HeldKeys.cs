using PurrTTY.Terminal.Input;

namespace purrTTY.Display.Ghostty;

/// <summary>
/// The keys whose press reached a terminal and whose release is still owed to it.
/// Kitty keyboard apps that ask for event types (terminal-doom pushes
/// <c>CSI &gt; 31 u</c>) treat a key as held until its release arrives, so every
/// reported press must be paired with exactly one release, to the same terminal,
/// even when focus moves away while the key is down. Keys a keybind consumed
/// (Cmd chords, Ghostty's macOS text-editing binds) are never added, as in Ghostty.
/// Pure (no ImGui), so the bookkeeping is unit-testable.
/// </summary>
public sealed class HeldKeys
{
    private readonly List<TerminalKey> _keys = new();

    /// <summary>The terminal the held keys were reported to (null when none are held).</summary>
    public object? Owner { get; private set; }

    /// <summary>Number of keys awaiting their release.</summary>
    public int Count => _keys.Count;

    public bool IsHeld(TerminalKey key) => _keys.Contains(key);

    /// <summary>
    /// Records a press reported to <paramref name="owner"/>. Callers hand the keys
    /// held for any previous owner back first (<see cref="TakeAll"/>), so all held
    /// keys always belong to one terminal.
    /// </summary>
    public void Press(object owner, TerminalKey key)
    {
        if (!ReferenceEquals(Owner, owner) && _keys.Count > 0)
        {
            throw new InvalidOperationException("Release the previous terminal's held keys first.");
        }

        Owner = owner;
        if (!_keys.Contains(key))
        {
            _keys.Add(key);
        }
    }

    /// <summary>
    /// Removes and returns, in press order, the held keys for which
    /// <paramref name="isDown"/> is false: the keys to report as released now.
    /// </summary>
    public int TakeLifted(Func<TerminalKey, bool> isDown, Span<TerminalKey> lifted)
    {
        int n = 0;
        for (int i = 0; i < _keys.Count && n < lifted.Length;)
        {
            if (isDown(_keys[i]))
            {
                i++;
                continue;
            }

            lifted[n++] = _keys[i];
            _keys.RemoveAt(i);
        }

        if (_keys.Count == 0)
        {
            Owner = null;
        }

        return n;
    }

    /// <summary>Removes and returns every held key (focus left the terminal).</summary>
    public int TakeAll(Span<TerminalKey> released) => TakeLifted(static _ => false, released);

    /// <summary>
    /// Pairs the text typed this frame with the text keys pressed or repeated this
    /// frame. ImGui queues characters apart from key events, so the pairing is
    /// positional: one key takes all the text; as many keys as characters take one
    /// each; anything else is ambiguous and the keys go without text (the kitty
    /// encoder then reports their codes alone).
    /// </summary>
    public static void PairText(int keyCount, IReadOnlyList<string> characters, Span<string?> textPerKey)
    {
        textPerKey[..keyCount].Clear();
        if (keyCount == 0 || characters.Count == 0)
        {
            return;
        }

        if (keyCount == 1)
        {
            textPerKey[0] = characters.Count == 1 ? characters[0] : string.Concat(characters);
            return;
        }

        if (keyCount == characters.Count)
        {
            for (int i = 0; i < keyCount; i++)
            {
                textPerKey[i] = characters[i];
            }
        }
    }
}
