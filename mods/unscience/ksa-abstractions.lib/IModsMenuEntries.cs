namespace MeowSci.KsaAbstractions;

/// <summary>
/// A submod with its own submenu in StarMap's <c>Mods</c> menu. The unscience host owns the suite's one entry there,
/// <c>Mods &gt; Unscience</c> (shared/ModsMenu is compiled into the host assembly only, so its static state has one
/// owner), and draws every submod that implements this as a submenu below it, in the host's submod order:
/// <c>Mods &gt; Unscience &gt; MenuLabel &gt; entries</c>. A submod's standalone development host draws the same entries
/// under its own <c>Mods &gt; MenuLabel</c>. No submod draws a menu-bar menu of its own.
/// </summary>
public interface IModsMenuEntries
{
    /// <summary>The submenu's label.</summary>
    string MenuLabel { get; }

    /// <summary>
    /// Draws the entries (MenuItem, Separator, nested BeginMenu...) inside the submenu, which the caller has already
    /// begun and ends. The game draws a menu bar for every camera window too, so this can run more than once a frame.
    /// </summary>
    void DrawMenuEntries();
}
