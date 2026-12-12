using System;
using System.Collections.Generic;
using System.Reflection;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using HarmonyLib;
using KSA;
using MeowSci.TheDish.Core;
using MeowSci.TheDish.Game;

namespace MeowSci.TheDish.Ui;

/// <summary>
/// The dish's controls on the part itself, like a stock deployable's: Track, Stow and Manual with its two sliders, in
/// the part's right-click menu and in its details window. <c>Part.ShowContextMenu</c> draws both. A postfix on its
/// "Control From Here" item puts them where the stock Deploy and Retract buttons are; a craft that is not flown has no
/// such item, so a postfix on the menu itself adds them at its end. Every other part returns at the first test.
/// </summary>
internal static class DishPartMenu
{
    private static MethodInfo? _menu;
    private static MethodInfo? _item;
    private static Part? _drawn;
    private static DishController? _controller;

    public static bool IsApplied => _menu != null && _item != null;

    /// <summary>The first failure, for the harness; the controls then stay away.</summary>
    public static string? Error { get; private set; }

    /// <summary>Frames the controls were drawn, and their centres in game-window pixels (the harness reads them).</summary>
    public static long DrawnFrames { get; private set; }

    /// <summary>Left edge of the controls on screen: the window's value column.</summary>
    public static float ControlX { get; private set; }

    public static Dictionary<string, float2> UiPoints { get; } = new();

    public static void Apply(Harmony harmony, DishController controller)
    {
        MethodInfo menu = AccessTools.Method(typeof(Part), nameof(Part.ShowContextMenu), [typeof(Vehicle), typeof(Vehicle)])
            ?? throw new MissingMethodException(typeof(Part).FullName, nameof(Part.ShowContextMenu));
        MethodInfo item = AccessTools.Method(typeof(Part), nameof(Part.ShowControlFromHereItem),
                [typeof(Vehicle), typeof(Part), typeof(Part.Connector)])
            ?? throw new MissingMethodException(typeof(Part).FullName, nameof(Part.ShowControlFromHereItem));
        _controller = controller;
        Error = null;
        harmony.Patch(menu, postfix: new HarmonyMethod(typeof(DishPartMenu), nameof(AfterMenu)));
        _menu = menu;
        harmony.Patch(item, postfix: new HarmonyMethod(typeof(DishPartMenu), nameof(AfterControlFromHere)));
        _item = item;
    }

    public static void Remove(Harmony harmony)
    {
        if (_item != null) harmony.Unpatch(_item, AccessTools.Method(typeof(DishPartMenu), nameof(AfterControlFromHere)));
        if (_menu != null) harmony.Unpatch(_menu, AccessTools.Method(typeof(DishPartMenu), nameof(AfterMenu)));
        _item = _menu = null;
        _controller = null;
        _drawn = null;
    }

    /// <param name="__result">True when the player picked the item: the game ends the menu there.</param>
    private static void AfterControlFromHere(Part part, Part.Connector? connector, bool __result)
    {
        if (part.Template.Id != Dish.PartId || connector != null || __result) return;
        if (TryDraw(part)) _drawn = part;
    }

    private static void AfterMenu(Part __instance, bool __result)
    {
        if (__instance.Template.Id != Dish.PartId) return;
        if (!__result && !ReferenceEquals(_drawn, __instance)) TryDraw(__instance);
        _drawn = null;
    }

    private static bool TryDraw(Part part)
    {
        if (Error != null || _controller is not { } controller || controller.Find(part) is not { } dish) return false;
        try { Draw(controller, dish); }
        catch (Exception ex)
        {
            Error = ex.Message;
            Console.WriteLine($"the-dish: part menu: {ex}");
        }
        return true;
    }

    /// <summary>The game's own two-column rows, so that the controls line up with the Power Switch below them.</summary>
    private static void Draw(DishController controller, Dish dish)
    {
        DrawnFrames++;
        ReserveWidth();
        ImGuiHelper.BeginColumns(2);
        try
        {
            ModeRow(controller, dish);
            if (dish.Mode == DishMode.Manual) ManualRows(controller, dish);
            ImGuiHelper.Draw2ColumnTextWidget("Dish:"u8, DishWindow.Doing(dish));
        }
        finally
        {
            ImGuiHelper.EndColumns();
        }
    }

    /// <summary>
    /// Menu and window are as wide as their contents, and columns only share that width out. An empty item makes room
    /// for the mode switch in half of it; without one its three labels touch and the game's own rows are cut short.
    /// </summary>
    private static void ReserveWidth()
    {
        float2 corner = ImGui.GetCursorScreenPos();
        float spacing = ImGui.GetStyle().ItemSpacing.X;
        float segment = ImGui.CalcTextSize("Manual"u8).X + 2f * ConsoleWidgets.ComboTextPaddingPx;
        ImGui.Dummy(new float2(2f * (DishWindow.ModeLabels.Length * segment + 2f * spacing), 0f));
        ImGui.SetCursorScreenPos(corner);
    }

    private static void ModeRow(DishController controller, Dish dish)
    {
        ImGui.Text("Mode"u8);
        ImGui.NextColumn();
        float2 corner = ImGui.GetCursorScreenPos();
        ControlX = corner.X;
        DishPartRows.Offset = 0f;
        float width = ConsoleStyle.ContentAvailWidth(), height = ConsoleStyle.FrameHeightPx;
        int picked = ConsoleWidgets.Segmented("the-dish-part-mode", DishWindow.ModeLabels, (int)dish.Mode);
        // The switch takes back the spacing under it; the rows around it have theirs.
        ImGui.SetCursorScreenPos(corner);
        ImGui.Dummy(new float2(width, height));
        ImGui.NextColumn();
        for (int i = 0; i < DishWindow.ModeLabels.Length; i++)
            Track(DishWindow.ModeLabels[i],
                corner + new float2(width * (i + 0.5f) / DishWindow.ModeLabels.Length, height * 0.5f));
        if (picked >= 0 && picked != (int)dish.Mode) controller.SetMode(dish, (DishMode)picked);
    }

    private static void ManualRows(DishController controller, Dish dish)
    {
        float azimuth = (float)(dish.Manual.Azimuth / DishPointing.DegreesToRadians);
        float zenith = (float)(dish.Manual.Zenith / DishPointing.DegreesToRadians);
        bool changed = ImGuiHelper.DrawSliderFloat("Azimuth"u8, ref azimuth, false, 0f, 360f, "%.0f deg", "",
            ImGuiSliderFlags.AlwaysClamp);
        TrackItem("Azimuth");
        changed |= ImGuiHelper.DrawSliderFloat("Zenith angle"u8, ref zenith, false, 0f,
            (float)DishPointing.MaxZenithDegrees, "%.0f deg", "", ImGuiSliderFlags.AlwaysClamp);
        TrackItem("Zenith");
        if (changed)
            controller.PointAt(dish, new DishAngles(Math.Min(azimuth, 359.999f) * DishPointing.DegreesToRadians,
                zenith * DishPointing.DegreesToRadians));
    }

    /// <summary>The middle of the slider just drawn: the label is an item of its own.</summary>
    private static void TrackItem(string key) => Track(key, (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f);

    private static void Track(string key, float2 center) => UiPoints[key] = center - ImGui.GetMainViewport().Pos;
}
