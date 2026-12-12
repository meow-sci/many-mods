using System;
using System.Numerics;
using System.Reflection;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using HarmonyLib;
using KSA;

namespace MeowSci.ModsMenu;

/// <summary>
/// A mod's submenu inside StarMap's <c>Mods</c> menu: <c>Mods &gt; &lt;Mod&gt; &gt; entries</c>.
/// <para>
/// StarMap's <c>IModMenuService.AddModMenuItem</c> adds only a plain item to its Mods menu (no submenu, no check
/// mark). A mod with a single action uses that service. A mod with several entries draws its submenu here: StarMap
/// draws its Mods menu from a prefix on <c>Program.DrawProgramMenusHook()</c>, the game's place for mod menus, and
/// Dear ImGui appends to a menu already begun this frame under the same label, so the submenu lands in StarMap's
/// Mods menu (and makes that menu when no mod registered a plain item). No mod draws a top-level menu of its own.
/// </para>
/// Usage: call <see cref="Install"/> once with the mod's Harmony instance and a draw callback that emits the
/// entries (MenuItem, nested BeginMenu...). The game calls the hook once for every menu bar it draws (the main
/// window first, then camera windows), so the callback can run more than once a frame. The read-only state below
/// (open flags, header rectangles) lets in-game tests find and assert the menu without build-specific coordinates.
/// </summary>
internal static class ModsMenu
{
    /// <summary>The label StarMap gives its menu; the submenu must use the same one to merge with it.</summary>
    internal const string Label = "Mods";

    private static string _modLabel = "";
    private static Action? _draw;
    private static Action<Exception>? _onError;
    private static bool _reportedError;

    private static bool _barShownDrawing;
    private static bool _openDrawing;

    /// <summary>Whether the postfix is installed.</summary>
    internal static bool Installed { get; private set; }

    /// <summary>The patched game method (<c>Program.DrawProgramMenusHook()</c>), once installed, so a mod can ask
    /// Harmony whether its patch is still there.</summary>
    internal static MethodBase? Hook { get; private set; }

    /// <summary>The label of the mod's submenu.</summary>
    internal static string ModLabel => _modLabel;

    /// <summary>Set while the game drew its menu bar in the last interface pass (after <see cref="EndFrame"/>).</summary>
    internal static bool LastFrameBarShown { get; private set; }

    /// <summary>Set when the mod's submenu was open in the last interface pass (after <see cref="EndFrame"/>).</summary>
    internal static bool LastFrameOpen { get; private set; }

    /// <summary>The ImGui frame in which the first (main window's) menu bar last ran the hook, or -1.</summary>
    internal static int HeaderFrame { get; private set; } = -1;

    /// <summary>Frames in which the hook ran (counted once per frame, however many menu bars the game drew).</summary>
    internal static long FramesDrawn { get; private set; }

    /// <summary>The <c>Mods</c> header in the main menu bar as drawn in <see cref="HeaderFrame"/>: min x, min y,
    /// max x, max y in ImGui coordinates (desktop coordinates when multi-viewports are on).</summary>
    internal static Vector4 ModsHeader { get; private set; }

    /// <summary>The ImGui frame in which the main bar's Mods menu was open and showed the mod's entry, or -1.</summary>
    internal static int ModHeaderFrame { get; private set; } = -1;

    /// <summary>The mod's entry inside the open Mods menu as drawn in <see cref="ModHeaderFrame"/> (ImGui
    /// coordinates, like <see cref="ModsHeader"/>).</summary>
    internal static Vector4 ModHeader { get; private set; }

    /// <summary>The ImGui frame in which the main bar's submenu was open (the callback ran), or -1.</summary>
    internal static int OpenFrame { get; private set; } = -1;

    /// <summary>
    /// Patches a postfix onto <c>Program.DrawProgramMenusHook()</c> that draws <c>Mods &gt; modLabel</c> and calls
    /// <paramref name="draw"/> inside it. <paramref name="onError"/> receives the first exception the callback throws
    /// (later ones are swallowed so a broken menu never breaks the game's menu bar).
    /// </summary>
    internal static void Install(Harmony harmony, string modLabel, Action draw, Action<Exception>? onError = null)
    {
        ArgumentNullException.ThrowIfNull(harmony);
        ArgumentException.ThrowIfNullOrEmpty(modLabel);
        ArgumentNullException.ThrowIfNull(draw);
        var hook = AccessTools.Method(typeof(Program), nameof(Program.DrawProgramMenusHook), Type.EmptyTypes);
        if (hook is null || hook.IsStatic || hook.DeclaringType != typeof(Program))
            throw new MissingMethodException(typeof(Program).FullName, nameof(Program.DrawProgramMenusHook));
        _modLabel = modLabel;
        _draw = draw;
        _onError = onError;
        _reportedError = false;
        harmony.Patch(hook, postfix: new HarmonyMethod(typeof(ModsMenu), nameof(AfterProgramMenus)));
        Hook = hook;
        Installed = true;
    }

    /// <summary>Forgets the callback and the recorded state (the caller unpatches its own Harmony id).</summary>
    internal static void Uninstall()
    {
        _draw = null;
        _onError = null;
        Installed = false;
        LastFrameBarShown = LastFrameOpen = _barShownDrawing = _openDrawing = false;
        HeaderFrame = ModHeaderFrame = OpenFrame = -1;
    }

    /// <summary>
    /// Moves the "drawn this pass" flags to <see cref="LastFrameBarShown"/> / <see cref="LastFrameOpen"/>. Call once
    /// per frame after the interface pass (for example from <c>[StarMapAfterGui]</c>) when a test needs them.
    /// </summary>
    internal static void EndFrame()
    {
        LastFrameBarShown = _barShownDrawing;
        LastFrameOpen = _openDrawing;
        _barShownDrawing = false;
        _openDrawing = false;
    }

    private static Vector4 ItemRect()
    {
        float2 min = ImGui.GetItemRectMin(), max = ImGui.GetItemRectMax();
        return new Vector4(min.X, min.Y, max.X, max.Y);
    }

    private static void AfterProgramMenus()
    {
        var draw = _draw;
        if (draw is null) return;
        _barShownDrawing = true;
        try
        {
            // The game draws the main window's menu bar first; camera windows' bars call the hook again later.
            int frame = ImGui.GetFrameCount();
            bool mainBar = frame != HeaderFrame;
            bool modsOpen = ImGuiHelper.BeginMenu(Label);
            if (mainBar)
            {
                // ImGui leaves the header as the last item whether or not the menu opened.
                HeaderFrame = frame;
                ++FramesDrawn;
                ModsHeader = ItemRect();
            }
            if (!modsOpen) return;
            try
            {
                // What the game's own menus do while open: a menu bar set to auto-hide would otherwise vanish (and
                // the menu with it) as soon as the pointer moves down onto the entries.
                if (Program.HoveredViewport is IGameViewportLifecycle viewport) viewport.SetMenuBarInUse(true);
                bool open = ImGuiHelper.BeginMenu(_modLabel);
                if (mainBar)
                {
                    ModHeaderFrame = frame;
                    ModHeader = ItemRect();
                }
                if (!open) return;
                try
                {
                    _openDrawing = true;
                    if (mainBar) OpenFrame = frame;
                    draw();
                }
                finally
                {
                    ImGui.EndMenu();
                }
            }
            finally
            {
                ImGui.EndMenu();
            }
        }
        catch (Exception error)
        {
            if (_reportedError) return;
            _reportedError = true;
            try
            {
                if (_onError is not null) _onError(error);
                else Console.WriteLine($"[{_modLabel}] Mods menu failed: {error}");
            }
            catch
            {
                // Never let error reporting break the game's menu bar.
            }
        }
    }
}
