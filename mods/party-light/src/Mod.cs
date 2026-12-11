using System;
using HarmonyLib;
using StarMap.API;

namespace MeowSci.PartyLight;

[StarMapMod]
public sealed class Mod
{
    private const string HarmonyId = "meowsci.party-light";
    public bool ImmediateUnload => false;

    // Before Main: the game builds its part XML schema while loading content, long before ImmediateLoad.
    [StarMapBeforeMain]
    public void BeforeMain()
    {
        try { Hooks.Apply(new Harmony(HarmonyId)); }
        catch (Exception ex)
        {
            Console.WriteLine($"[PartyLight] patching failed: {ex}");
            new Harmony(HarmonyId).UnpatchAll(HarmonyId);
        }
    }

    [StarMapUnload]
    public void Unload() => new Harmony(HarmonyId).UnpatchAll(HarmonyId);
}
