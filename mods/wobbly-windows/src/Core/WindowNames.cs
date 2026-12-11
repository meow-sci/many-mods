namespace WobblyWindows.Core;

/// <summary>Player-facing labels for ImGui window names, for the settings window's exclusion list.</summary>
internal static class WindowNames
{
    /// <summary>
    /// The visible part of an ImGui window name: "Label###id" and "Label##id" show "Label"; a name that is only an
    /// id ("##id", what the game's console-style windows use) shows the id, since there is no label to show.
    /// </summary>
    public static string Label(string name)
    {
        int hashes = name.IndexOf("##", StringComparison.Ordinal);
        if (hashes < 0) return name;
        if (hashes > 0) return name[..hashes];
        string id = name.TrimStart('#');
        return id.Length > 0 ? id : name;
    }
}
