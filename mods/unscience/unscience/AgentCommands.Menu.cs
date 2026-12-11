using System;
using System.Linq;
using System.Numerics;
using System.Text.Json.Nodes;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using HarmonyLib;

namespace MeowSci.Unscience;

internal static partial class AgentCommands
{
    [AgentCommand("unscience.menu",
        Summary = "Mods > Unscience in StarMap's Mods menu (unscience/UnscienceMenu.cs, shared/ModsMenu): installed, whether the suite's postfix is still on Program.DrawProgramMenusHook, and from the last frame that drew the main menu bar whether Mods and the Unscience submenu were open, with the centres (ui.pointer coordinates) of the Mods header, the Unscience entry, the Toolbox item and every submod submenu header (label, open). Also the Toolbox window's visibility. Read-only.")]
    internal static string Menu()
    {
        var mod = RequireMod();
        var menu = ModsMenu.ModsMenu.Hook;
        bool hookPatched = menu != null &&
            Harmony.GetPatchInfo(menu)?.Postfixes.Any(p => p.owner == Patcher.HarmonyId) == true;

        float2 viewport = ImGui.GetMainViewport().Pos;
        var origin = new Vector2(viewport.X, viewport.Y);
        int frame = ImGui.GetFrameCount();
        int menuFrame = ModsMenu.ModsMenu.HeaderFrame;
        bool drawn = menuFrame >= 0 && menuFrame >= frame - 2;
        bool modsOpen = drawn && ModsMenu.ModsMenu.ModHeaderFrame == menuFrame;
        bool open = drawn && ModsMenu.ModsMenu.OpenFrame == menuFrame;

        var submenus = new JsonArray();
        for (int i = 0; i < UnscienceMenu.Submenus.Count; i++)
        {
            submenus.Add(new JsonObject
            {
                ["label"] = UnscienceMenu.Submenus[i].MenuLabel,
                ["header"] = open ? Center(UnscienceMenu.SubmenuHeader(i), origin) : null,
                ["open"] = open && UnscienceMenu.SubmenuOpenFrame(i) == menuFrame,
            });
        }

        return new JsonObject
        {
            ["installed"] = ModsMenu.ModsMenu.Installed,
            ["hookPatched"] = hookPatched,
            ["label"] = ModsMenu.ModsMenu.ModLabel,
            ["drawn"] = drawn,
            ["modsHeader"] = drawn ? Center(ModsMenu.ModsMenu.ModsHeader, origin) : null,
            ["modsOpen"] = modsOpen,
            ["header"] = modsOpen ? Center(ModsMenu.ModsMenu.ModHeader, origin) : null,
            ["open"] = open,
            ["toolboxItem"] = open ? Center(UnscienceMenu.ToolboxItem, origin) : null,
            ["submenus"] = submenus,
            ["windowVisible"] = mod.WindowVisible,
        }.ToJsonString();
    }

    // ImGui positions are desktop coordinates when multi-viewports are on; ui.pointer counts from the game window.
    private static JsonObject Center(Vector4 rect, Vector2 origin) => new()
    {
        ["x"] = Math.Round((rect.X + rect.Z) * 0.5f - origin.X, 2),
        ["y"] = Math.Round((rect.Y + rect.W) * 0.5f - origin.Y, 2),
    };
}
