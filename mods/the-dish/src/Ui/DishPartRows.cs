using System;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;
using Brutal.ImGuiApi;
using HarmonyLib;
using KSA;
using MeowSci.TheDish.Game;

namespace MeowSci.TheDish.Ui;

/// <summary>
/// One value column in the dish's own menu and details window. The game draws a part's rows in two ways: controls and
/// <c>Draw2ColumnTextWidget</c> put the value at half the width, <c>DrawTextWidget</c> right behind a label padded to 18
/// characters. While a Dish is drawn the second kind uses the first kind's columns; every other window keeps its rows.
/// </summary>
internal static class DishPartRows
{
    private static readonly List<(MethodBase Target, MethodInfo Patch)> Installed = new();
    private static bool _active;
    private static bool _opened;

    public static bool IsApplied { get; private set; }

    /// <summary>Rows moved so far, and the furthest a value has been from the dish's own controls since those
    /// were drawn, in pixels (the harness reads them).</summary>
    public static long Rows { get; private set; }

    public static float Offset { get; internal set; }

    public static void Apply(Harmony harmony)
    {
        Type[] byteColors = [typeof(string), typeof(ImString), typeof(Brutal.Numerics.byte4), typeof(Brutal.Numerics.byte4), typeof(int)];
        MethodInfo row = Find(typeof(ImGuiHelper), nameof(ImGuiHelper.DrawTextWidget), byteColors);
        MethodInfo menu = Find(typeof(Part), nameof(Part.ShowContextMenu), [typeof(Vehicle), typeof(Vehicle)]);
        MethodInfo info = Find(typeof(Part), nameof(Part.DrawPartInfo), []);
        Patch(harmony, row, prefix: nameof(BeforeRow), transpiler: nameof(MoveValue), finalizer: nameof(AfterRow));
        Patch(harmony, menu, prefix: nameof(BeforePart), finalizer: nameof(AfterPart));
        Patch(harmony, info, prefix: nameof(BeforePart), finalizer: nameof(AfterPart));
        IsApplied = true;
    }

    public static void Remove(Harmony harmony)
    {
        foreach ((MethodBase target, MethodInfo patch) in Installed) harmony.Unpatch(target, patch);
        Installed.Clear();
        IsApplied = _active = _opened = false;
    }

    private static MethodInfo Find(Type type, string name, Type[] parameters)
        => AccessTools.Method(type, name, parameters) ?? throw new MissingMethodException(type.FullName, name);

    private static void Patch(Harmony harmony, MethodInfo target, string prefix, string finalizer, string? transpiler = null)
    {
        MethodInfo before = AccessTools.Method(typeof(DishPartRows), prefix);
        MethodInfo after = AccessTools.Method(typeof(DishPartRows), finalizer);
        MethodInfo? edit = transpiler == null ? null : AccessTools.Method(typeof(DishPartRows), transpiler);
        Installed.Add((target, before));
        Installed.Add((target, after));
        if (edit != null) Installed.Add((target, edit));
        harmony.Patch(target, new HarmonyMethod(before), null, edit == null ? null : new HarmonyMethod(edit), new HarmonyMethod(after));
    }

    // The editor's part window has its own layout, and no controls of ours to line up with.
    private static void BeforePart(Part __instance)
        => _active = __instance.Template.Id == Dish.PartId && Program.Editor == null;

    private static void AfterPart() => _active = false;

    private static void BeforeRow()
    {
        if (!_active || ImGui.GetColumnsCount() > 1) return;
        ImGuiHelper.BeginColumns(2);
        _opened = true;
    }

    private static void AfterRow()
    {
        if (!_active) return;
        ImGui.NextColumn();
        if (!_opened) return;
        _opened = false;
        ImGuiHelper.EndColumns();
    }

    private static IEnumerable<CodeInstruction> MoveValue(IEnumerable<CodeInstruction> instructions)
    {
        MethodInfo sameLine = Find(typeof(ImGui), nameof(ImGui.SameLine), [typeof(float), typeof(float)]);
        int moved = 0;
        foreach (CodeInstruction instruction in instructions)
        {
            if (instruction.Calls(sameLine))
            {
                instruction.opcode = OpCodes.Call;
                instruction.operand = AccessTools.Method(typeof(DishPartRows), nameof(ToValue));
                moved++;
            }
            yield return instruction;
        }
        if (moved != 1) throw new InvalidOperationException($"DrawTextWidget has {moved} SameLine calls, not 1");
    }

    private static void ToValue(float offsetFromStartX, float spacing)
    {
        if (!_active)
        {
            ImGui.SameLine(offsetFromStartX, spacing);
            return;
        }
        ImGui.NextColumn();
        Rows++;
        Offset = MathF.Max(Offset, MathF.Abs(ImGui.GetCursorScreenPos().X - DishPartMenu.ControlX));
    }
}
