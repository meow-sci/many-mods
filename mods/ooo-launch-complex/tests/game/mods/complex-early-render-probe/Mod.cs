using HarmonyLib;
using KSA;
using StarMap.API;

namespace ComplexEarlyRenderProbe;

/// <summary>Recreates the render caller being compiled before the spaceport installs its patches.</summary>
[StarMapMod]
public sealed class Mod
{
    private readonly Harmony _harmony = new("complex-early-render-probe");

    [StarMapBeforeMain]
    public void BeforeMain()
    {
        var caller = AccessTools.DeclaredMethod(typeof(KSA.Program), nameof(KSA.Program.UpdateRenderingResources), [typeof(int)])
            ?? throw new MissingMethodException("Program.UpdateRenderingResources(int)");
        _harmony.Patch(caller, prefix: new HarmonyMethod(typeof(Mod), nameof(BeforeRender)));
        Console.WriteLine("complex-early-render-probe: patched the render caller before content initialization");
    }

    private static void BeforeRender() { }

    [StarMapUnload]
    public void Unload() => _harmony.UnpatchAll(_harmony.Id);
}
