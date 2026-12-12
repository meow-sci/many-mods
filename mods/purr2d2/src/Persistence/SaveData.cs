namespace Purr2D2.Persistence;

/// <summary>What a save's folder says about the mod data in it. Only the current version is ever read.</summary>
internal enum SaveDataState { Outdated, Newer, Unreadable, Current }

internal static class SaveData
{
    /// <summary>
    /// The one version of everything the mod keeps with a save: purr2d2.json, where it is stored, and the sliced pieces
    /// beside it. Raise it with every change that makes earlier data wrong or unreadable. There is no conversion: a save
    /// of another version loads as if the mod had stored nothing in it.
    /// </summary>
    internal const int Version = 2;
}
