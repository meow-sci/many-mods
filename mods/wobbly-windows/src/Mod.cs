using Brutal.ImGuiApi;
using HarmonyLib;
using KSA;
using MeowSci.ModsMenu;
using StarMap.API;
using WobblyWindows.Runtime;

namespace WobblyWindows;

[StarMapMod]
public sealed class Mod
{
    private Harmony? _harmony;
    private string _directory = Path.GetDirectoryName(typeof(Mod).Assembly.Location)!;
    private static WobbleRuntime? _runtime;
    private const string HarmonyId = "meow-sci.wobbly-windows";
    internal const string MenuLabel = "Wobbly Windows";
    // The patched game methods, kept so the harness can ask Harmony whether each patch is still installed.
    private static readonly List<(string Name, System.Reflection.MethodBase Method)> Patched = [];
    internal static WobbleRuntime? Runtime => _runtime;

    [StarMapImmediateLoad]
    public void ImmediateLoad(KSA.Mod mod) => _directory = mod.DirectoryPath;

    [StarMapAllModsLoaded]
    public void AllModsLoaded()
    {
        if (_runtime != null) return;
        try
        {
            _runtime = new WobbleRuntime(_directory);
            _harmony = new Harmony(HarmonyId);
            Patched.Clear();
            Patch(typeof(Program), "PrepareImGui", nameof(PrepareFrame), true, [typeof(double)]);
            // Mods > Wobbly Windows > Enabled, Settings (shared/ModsMenu: a postfix on Program.DrawProgramMenusHook).
            ModsMenu.Install(_harmony, MenuLabel, Menu);
            Patched.Add((nameof(Program.DrawProgramMenusHook), ModsMenu.Hook!));
            Patch(typeof(ImGuiBackend), nameof(ImGuiBackend.Shutdown), nameof(BeforeBackendShutdown), true, []);
            Patch(typeof(GameSettings), nameof(GameSettings.OnKeyAll), nameof(GuardTextInput), true);
            WobbleRuntime.Log("Loaded. Open Mods > Wobbly Windows for settings.");
        }
        catch (Exception error)
        {
            WobbleRuntime.Log("Initialization failed: " + error);
            _runtime?.Dispose(); _runtime = null;
            ModsMenu.Uninstall();
            _harmony?.UnpatchAll(_harmony.Id); _harmony = null;
        }
    }

    private void Patch(Type type, string name, string patch, bool prefix, Type[]? arguments = null)
    {
        var original = AccessTools.Method(type, name, arguments)
            ?? throw new MissingMethodException(type.FullName, name);
        var hook = new HarmonyMethod(typeof(Mod), patch);
        _harmony!.Patch(original, prefix: prefix ? hook : null, postfix: prefix ? null : hook);
        Patched.Add((name, original)); // Method names are unique here and keep scenario paths dot-free.
    }

    private static void PrepareFrame() => _runtime?.PrepareMainFrame();
    private static void Menu()
    {
        try { _runtime?.DrawMenuEntries(); }
        catch (Exception error) { _runtime?.Fail(error); }
    }
    private static void BeforeBackendShutdown()
    {
        try { _runtime?.SaveSettings(); _runtime?.Dispose(); }
        catch (Exception error) { WobbleRuntime.Log("Shutdown cleanup failed: " + error); }
    }
    private static bool GuardTextInput(ref bool __result)
    {
        // Preserve the normal console path and only consume keys while a UI text editor is active.
        WobbleRuntime? runtime = _runtime;
        if (runtime == null) return true;
        ++runtime.GuardCalls;
        if (ShouldConsumeKeys(runtime)) { ++runtime.GuardConsumed; __result = true; return false; }
        return true;
    }

    internal static bool ShouldConsumeKeys(WobbleRuntime runtime) =>
        runtime.CanReadInput && !(Program.ConsoleWindow?.IsOpen ?? false) && ImGui.GetIO().WantTextInput;

    /// <summary>Each patched game method and whether this mod's patch is installed on it now (for the harness).</summary>
    internal static IEnumerable<(string Name, bool Installed)> PatchStatus()
    {
        foreach (var (name, method) in Patched)
            yield return (name, Harmony.GetPatchInfo(method)?.Owners.Contains(HarmonyId) == true);
    }

    [StarMapAfterGui]
    public void AfterGui(double dt)
    {
        try { _runtime?.DrawUi(); }
        catch (Exception error) { _runtime?.Fail(error); }
    }

    [StarMapUnload]
    public void Unload()
    {
        try { _runtime?.SaveSettings(); _runtime?.Dispose(); }
        finally
        {
            ModsMenu.Uninstall();
            _harmony?.UnpatchAll(_harmony.Id);
            _harmony = null; _runtime = null;
        }
    }
}
