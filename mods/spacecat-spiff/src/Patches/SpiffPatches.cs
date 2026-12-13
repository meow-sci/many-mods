using System;
using HarmonyLib;

namespace MeowSci.SpacecatSpiff;

/// <summary>Passive hooks; changes are gated by explicit session activation or saved anchor metadata.</summary>
public static class SpiffPatches
{
    public static bool Ready { get; private set; }

    public static void Apply(Harmony harmony)
    {
        try
        {
            SpiffConnectorPatches.Apply(harmony);
            SpiffEditorPatches.Apply(harmony);
            SpiffFlightPatches.Apply(harmony);
            SpiffFlightComputerPatches.Apply(harmony);
            SpiffControlFramePatches.Apply(harmony);
            SpiffNavballPatches.Apply(harmony);
            SpiffAeroPatches.Apply(harmony);
            SpiffEditorOrientationPatches.Apply(harmony);
            SpiffRcsOrientationPatches.Apply(harmony);
            SpiffTeleportPatches.Apply(harmony);
            Ready = true;
        }
        catch
        {
            Remove(harmony);
            throw;
        }
    }

    public static void Remove(Harmony harmony)
    {
        Ready = false;
        RemoveSafely(() => SpiffTeleportPatches.Remove(harmony));
        RemoveSafely(() => SpiffRcsOrientationPatches.Remove(harmony));
        RemoveSafely(() => SpiffEditorOrientationPatches.Remove(harmony));
        RemoveSafely(() => SpiffAeroPatches.Remove(harmony));
        RemoveSafely(() => SpiffNavballPatches.Remove(harmony));
        RemoveSafely(() => SpiffControlFramePatches.Remove(harmony));
        RemoveSafely(() => SpiffFlightComputerPatches.Remove(harmony));
        if (!SpiffConnectorUnload.PrepareForUnload())
        {
            Console.WriteLine("spacecat-spiff: retaining passive hooks because attached nodes could not be safely converted for unload");
            return;
        }
        RemoveSafely(() => SpiffFlightPatches.Remove(harmony));
        RemoveSafely(() => SpiffEditorPatches.Remove(harmony));
        RemoveSafely(() => SpiffConnectorPatches.Remove(harmony));
    }

    private static void RemoveSafely(Action action)
    {
        try { action(); }
        catch (Exception ex) { Console.WriteLine($"spacecat-spiff: removing patches: {ex}"); }
    }
}
