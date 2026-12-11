using System;
using System.IO;

namespace MeowSci.KsaAbstractions;

public static class KsaPaths
{
    /// <summary>The base KSA user data directory (e.g. My Documents\My Games\Kitten Space Agency): the game's own
    /// <c>Constants.DocumentsFolderPath</c>, so a StarMap <c>-InstancePath</c> (the test harness's separate
    /// instance) moves unscience's data with the game's saves instead of writing into the player's folder.</summary>
    public static string UserDataDir { get; } = KSA.Constants.DocumentsFolderPath;

    /// <summary>The shared custom-data directory used by the Unscience mod suite.</summary>
    public static string ModDataDir { get; } = Path.Combine(UserDataDir, ".unscience");
}
