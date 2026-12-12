using System.Linq;
using Brutal.ImGuiApi;
using MeowSci.Ui;

namespace MeowSci.PebblesLib;

public sealed partial class PebblesSubmod
{
    private static readonly string[] RestoreButton = { "RESTORE" };

    private void RenderAppliedClutter()
    {
        ConsoleUi.Section($"Changed planets ({_controller.Live.Count})");
        if (_controller.Live.Count == 0) ConsoleUi.Hint("Every planet has its own clutter.");
        foreach (var live in _controller.Live.ToArray())
        {
            ImGui.PushID(live.BodyId);
            if (ConsoleUi.Fold(live.BodyId, "pebbles-live", defaultOpen: true, note: $"{live.EcotypeCount} types", first: true))
            {
                ConsoleUi.Hint(live.Status);
                for (int i = 0; i < live.Recipe.Ecotypes.Count; i++)
                {
                    string name = live.Recipe.Ecotypes[i].Name;
                    ImGui.PushID(i);
                    if (ConsoleUi.ActionRow(name, "", "pebbles-restore", RestoreButton) == 0) Try(() => _controller.RestoreEcotype(live.BodyId, name));
                    ImGui.PopID();
                }
                float column = ConsoleUi.ButtonColumn(2);
                if (ConsoleUi.Button("SELECT THIS PLANET", column, id: "pebbles-select", enabled: !_workshop.IsOpen))
                {
                    _bodyId = live.BodyId;
                    _recipeBody = live.BodyId;
                    _recipe = RecipeCopy.Clone(live.Recipe);
                    _targetTypes.Clear();
                    _allTypes = false;
                }
                ConsoleUi.SameLine();
                if (ConsoleUi.Button("RESTORE PLANET", column, ConsoleButton.Danger, "pebbles-restore-planet"))
                    Try(() => _controller.QueueRestore(live.BodyId));
                ConsoleUi.Gap();
            }
            ImGui.PopID();
        }
        if (_controller.Live.Count == 0 && _assets.ImportedGlbCount == 0) return;
        if (ConsoleUi.Button("RESTORE EVERYTHING", ConsoleUi.ButtonColumn(2), ConsoleButton.Danger, "pebbles-release", !_workshop.IsOpen,
                $"Gives every planet its own clutter back and unloads {_assets.ImportedGlbCount} imported models.")) Try(ReleaseAll);
    }
}
