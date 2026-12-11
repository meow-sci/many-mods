using System;
using System.Collections.Generic;
using System.Numerics;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.KsaAbstractions;

namespace MeowSci.Unscience;

/// <summary>
/// The suite's one entry in StarMap's Mods menu: <c>Mods &gt; Unscience &gt; Toolbox</c> (the Unscience Toolbox window,
/// as F11) and, below a separator, one submenu for every submod that implements <see cref="IModsMenuEntries"/>, in
/// the host's submod order (<c>Mods &gt; Unscience &gt; Don't Stifle Me &gt; ...</c>). shared/ModsMenu is compiled into
/// this assembly only, so the host is the single owner of its static state; submods never install it themselves.
/// (Spelled <c>ModsMenu.ModsMenu</c>: inside <c>MeowSci.*</c> the bare name binds to the namespace.)
/// </summary>
internal static class UnscienceMenu
{
    internal const string Label = "Unscience";
    internal const string ToolboxLabel = "Toolbox";

    private static Func<bool>? _isWindowVisible;
    private static Action? _toggleWindow;
    private static IReadOnlyList<IModsMenuEntries> _submenus = Array.Empty<IModsMenuEntries>();

    /// <summary>The Toolbox item and each submenu header as last drawn in the main menu bar (ImGui coordinates:
    /// min x, min y, max x, max y), and the ImGui frame each submenu was last open there; for unscience.menu.</summary>
    internal static Vector4 ToolboxItem { get; private set; }
    internal static IReadOnlyList<IModsMenuEntries> Submenus => _submenus;
    private static Vector4[] _submenuHeaders = Array.Empty<Vector4>();
    private static int[] _submenuOpenFrames = Array.Empty<int>();
    internal static Vector4 SubmenuHeader(int index) => _submenuHeaders[index];
    internal static int SubmenuOpenFrame(int index) => _submenuOpenFrames[index];

    /// <summary>Wires the host's window state and the submods' submenus, then installs the postfix (the caller's
    /// Harmony instance, so it is removed with the suite's other patches).</summary>
    internal static void Apply(Harmony harmony, Func<bool> isWindowVisible, Action toggleWindow,
        IReadOnlyList<IModsMenuEntries> submenus)
    {
        _isWindowVisible = isWindowVisible;
        _toggleWindow = toggleWindow;
        _submenus = submenus;
        _submenuHeaders = new Vector4[submenus.Count];
        _submenuOpenFrames = new int[submenus.Count];
        Array.Fill(_submenuOpenFrames, -1);
        ModsMenu.ModsMenu.Install(harmony, Label, DrawEntries,
            error => Console.WriteLine($"unscience: Mods > {Label} menu failed: {error}"));
        Console.WriteLine($"unscience: Mods > {Label} installed ({submenus.Count} submod submenus)");
    }

    internal static void Remove(Harmony harmony)
    {
        var hook = ModsMenu.ModsMenu.Hook;
        ModsMenu.ModsMenu.Uninstall();
        _isWindowVisible = null;
        _toggleWindow = null;
        _submenus = Array.Empty<IModsMenuEntries>();
        if (hook != null) harmony.Unpatch(hook, HarmonyPatchType.Postfix, harmony.Id);
    }

    private static Vector4 ItemRect()
    {
        float2 min = ImGui.GetItemRectMin(), max = ImGui.GetItemRectMax();
        return new Vector4(min.X, min.Y, max.X, max.Y);
    }

    private static void DrawEntries()
    {
        // Camera windows' menu bars run this too; only the main bar's rects are recorded (ModsMenu marks it).
        int frame = ImGui.GetFrameCount();
        bool mainBar = ModsMenu.ModsMenu.OpenFrame == frame;

        if (ImGui.MenuItem(ToolboxLabel, "F11", _isWindowVisible?.Invoke() ?? false))
            _toggleWindow?.Invoke();
        if (mainBar) ToolboxItem = ItemRect();

        var submenus = _submenus;
        if (submenus.Count > 0) ImGui.Separator();
        for (int i = 0; i < submenus.Count; i++)
        {
            bool open = ImGuiHelper.BeginMenu(submenus[i].MenuLabel);
            if (mainBar && i < _submenuHeaders.Length)
            {
                _submenuHeaders[i] = ItemRect();
                if (open) _submenuOpenFrames[i] = frame;
            }
            if (!open) continue;
            try { submenus[i].DrawMenuEntries(); }
            finally { ImGui.EndMenu(); }
        }
    }
}
