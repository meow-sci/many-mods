using System;
using System.Linq;
using Brutal.ImGuiApi;
using MeowSci.Ui;

namespace MeowSci.KittenAnimationsLib.Ui;

/// <summary>Facial expression triggers and the envelope that shapes how hard they land.</summary>
internal static class ExpressionSection
{
    private const int ButtonColumns = 3;

    private static string[] _variantNames = Array.Empty<string>();

    public static void Render(AnimationUiContext ctx)
    {
        RenderTriggers(ctx);
        RenderEnvelope(ctx);
    }

    private static void RenderTriggers(AnimationUiContext ctx)
    {
        var faces = ctx.Expressions;
        int variants = MaxVariantCount(ctx);
        if (_variantNames.Length != variants + 1)
            _variantNames = Enumerable.Range(0, variants + 1).Select(i => i == 0 ? "Random" : $"Variant {i}").ToArray();
        int index = ctx.ExpressionVariant + 1;
        if (ConsoleUi.ComboRow("Variant", "ka-variant", _variantNames, ref index, "A face with fewer variants uses its last one."))
            ctx.ExpressionVariant = index - 1;
        ConsoleUi.Gap();

        var types = KittenExpressionController.AllExpressions;
        float width = ConsoleUi.ButtonColumn(ButtonColumns);
        for (int i = 0; i <= types.Length; i++)
        {
            if (i % ButtonColumns != 0) ConsoleUi.SameLine();
            if (i == types.Length)
            {
                if (ConsoleUi.Button("CLEAR", width, id: "ka-face-clear", enabled: faces.Current != KittenExpressionController.ExpressionType.None)) faces.Clear();
                break;
            }
            int count = KittenExpressionController.GetVariants(ctx.Avatar, types[i])?.Count ?? 0;
            string name = types[i].ToString();
            ImGui.PushID(i);
            if (ConsoleUi.Button(name.ToUpperInvariant(), width, faces.Current == types[i] ? ConsoleButton.Primary : ConsoleButton.Normal, "ka-face", count > 0,
                    count == 0 ? "This kitten has no such face." : count == 1 ? "1 variant" : $"{count} variants"))
                faces.Trigger(ctx.Avatar, types[i], ctx.ExpressionVariant, ctx.Random);
            ImGui.PopID();
        }
        ConsoleUi.Gap();
        ConsoleUi.Readout("Playing", faces.Current == KittenExpressionController.ExpressionType.None ? "None"
            : $"{faces.CurrentVariant}, {(faces.Latch ? "held" : ConsoleUi.Number(faces.Remaining, 1) + " s left")}");
    }

    private static void RenderEnvelope(AnimationUiContext ctx)
    {
        var faces = ctx.Expressions;
        ConsoleUi.Section("Timing");
        Field("Strength", "ka-face-strength", faces.PeakWeight, 0.01f, 1f, "", "1 is the full face.", v => faces.PeakWeight = v);
        Field("Fade in", "ka-face-in", faces.EaseInDuration, 0.01f, 3f, " s", null, v => faces.EaseInDuration = v);
        bool latch = faces.Latch;
        if (ConsoleUi.CheckboxRow("Hold until cleared", "ka-face-latch", ref latch)) faces.Latch = latch;
        if (latch) return;
        Field("Hold", "ka-face-hold", faces.HoldDuration, 0.05f, 30f, " s", null, v => faces.HoldDuration = v);
        Field("Fade out", "ka-face-out", faces.EaseOutDuration, 0.01f, 3f, " s", null, v => faces.EaseOutDuration = v);
    }

    /// <summary>
    /// One value of the envelope. The range limits dragging only (<c>clamp: false</c>): a typed value (double-click or
    /// Ctrl+click) may go past it, for a stronger face or a longer hold than the mouse can reach. Keep it that way.
    /// </summary>
    private static void Field(string label, string id, float value, float speed, float max, string unit, string? tip, Action<float> apply)
    {
        tip = (tip == null ? "" : tip + "\n") + "Double-click to type a value beyond the range.";
        if (ConsoleUi.DragFloatRow(label, id, ref value, 0f, max, speed, "%.2f", ConsoleUi.Number(value, 2, unit), tip, clamp: false))
            apply(value);
    }

    private static int MaxVariantCount(AnimationUiContext ctx)
    {
        int max = 1;
        foreach (var type in KittenExpressionController.AllExpressions)
        {
            var variants = KittenExpressionController.GetVariants(ctx.Avatar, type);
            if (variants != null) max = Math.Max(max, variants.Count);
        }
        return max;
    }
}
