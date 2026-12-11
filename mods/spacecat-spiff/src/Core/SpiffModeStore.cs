using System;
using System.Runtime.CompilerServices;
using KSA;

namespace MeowSci.SpacecatSpiff;

/// <summary>
/// Carries a kitten's Spacecat Spiff mode through KSA's own save: the anchor record's <c>Mode</c> attribute is
/// written from <see cref="Capturer"/> when the kitten's root part is serialized, and remembered per rebuilt root
/// part on load until the controller finds the kitten that owns it (<see cref="TryTake"/>). Strings only, so the
/// save patches stay independent of the controller.
/// </summary>
internal static class SpiffModeStore
{
    private static readonly ConditionalWeakTable<Part, string> Loaded = new();

    /// <summary>Returns the mode record to save for a root part, or empty (set by the controller).</summary>
    public static Func<Part, string>? Capturer { get; set; }

    public static string Capture(Part root)
    {
        try { return Capturer?.Invoke(root) ?? ""; }
        catch (Exception ex)
        {
            // A save must never fail because of the mode: the kitten then loads in EVA mode.
            Console.WriteLine($"spacecat-spiff: mode not saved: {ex.Message}");
            return "";
        }
    }

    public static void Remember(Part root, string? mode)
    {
        if (string.IsNullOrEmpty(mode) || mode.Length > 16000) return;
        Loaded.AddOrUpdate(root, mode);
    }

    public static bool TryTake(Part root, out string mode)
    {
        if (Loaded.TryGetValue(root, out var found))
        {
            Loaded.Remove(root);
            mode = found;
            return true;
        }
        mode = "";
        return false;
    }

    public static void Clear() => Loaded.Clear();
}
