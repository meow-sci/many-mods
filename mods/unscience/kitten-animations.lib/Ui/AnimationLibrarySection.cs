using Brutal.ImGuiApi;
using MeowSci.Ui;

namespace MeowSci.KittenAnimationsLib.Ui;

/// <summary>Every animation the game loaded for this kitten, one button per clip.</summary>
internal static class AnimationLibrarySection
{
    private const int ButtonColumns = 3;

    public static void Render(AnimationUiContext ctx)
    {
        for (int i = 0; i < ctx.Catalog.Groups.Count; i++)
            RenderGroup(ctx, ctx.Catalog.Groups[i], i);

        if (ctx.Catalog.UnresolvedFields.Count == 0) return;
        ConsoleUi.Gap();
        ConsoleUi.Warning($"{ctx.Catalog.UnresolvedFields.Count} animations are missing: this KSA build moved them.\n"
            + string.Join(", ", ctx.Catalog.UnresolvedFields));
    }

    private static void RenderGroup(AnimationUiContext ctx, AnimationGroup group, int groupIndex)
    {
        if (group.Entries.Count == 0) return;
        ImGui.PushID(groupIndex);
        if (ConsoleUi.Fold(group.Name, "ka-group", defaultOpen: true, note: group.Entries.Count.ToString()))
        {
            float width = ConsoleUi.ButtonColumn(ButtonColumns);
            for (int i = 0; i < group.Entries.Count; i++)
            {
                if (i % ButtonColumns != 0) ConsoleUi.SameLine();
                var entry = group.Entries[i];
                bool active = ReferenceEquals(ctx.Driver.ForcedAnimation, entry.Animation);
                ImGui.PushID(i);
                if (ConsoleUi.Button(entry.Label.ToUpperInvariant(), width, active ? ConsoleButton.Primary : ConsoleButton.Normal, "ka-clip",
                        tip: $"{entry.Label}, {ConsoleUi.Number(entry.Length, 2)} s\n{entry.Source}"))
                    ctx.Driver.Play(entry);
                ImGui.PopID();
            }
        }
        ImGui.PopID();
    }
}
