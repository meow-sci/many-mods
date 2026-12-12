using System;
using Brutal.ImGuiApi;
using MeowSci.Ui;

namespace MeowSci.KsaAbstractions;

/// <summary>The two questions every submod with named presets asks: a name for a new one, and whether to delete one.
/// Call <see cref="Render"/> from the submod's <see cref="ISubmod.RenderFloatingWindows"/>.</summary>
internal sealed class PresetDialogs
{
    private readonly ConsoleDialog _dialog;
    private readonly ImInputString _name = new(128);

    public PresetDialogs(string id) => _dialog = new ConsoleDialog(id + "-dialog", SubmodWindow.Signature);

    public bool IsOpen => _dialog.IsOpen;
    public void Close() => _dialog.Close();
    public void Render() => _dialog.Render();

    /// <summary>Asks for a name that is not taken, then calls <paramref name="save"/>, which returns an error text or
    /// null.</summary>
    public void AskName(string title, string action, Func<string, bool> taken, Func<string, string?> save)
    {
        _name.Clear();
        _dialog.Open(title, action, () => _dialog.NameField(_name), () =>
        {
            string name = _name.ToString().Trim();
            if (name.Length == 0) return "Give it a name.";
            return taken(name) ? "That name is already used." : save(name);
        });
    }

    /// <summary>Asks whether to delete <paramref name="name"/>, with <paramref name="note"/> on what else that does.</summary>
    public void AskDelete(string title, string name, Func<string?> delete, string note = "") =>
        _dialog.Open(title, "DELETE", () =>
        {
            ImGui.TextWrapped($"Delete '{name}'?");
            if (note.Length > 0) ConsoleUi.Hint(note);
        }, delete, ConsoleButton.Danger);
}
