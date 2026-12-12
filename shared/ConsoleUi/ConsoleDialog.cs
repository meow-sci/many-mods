using System;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;

namespace MeowSci.Ui;

/// <summary>
/// A modal dialog in the game's console style: a title strip, a body as tall as its content, and Cancel and one action
/// in the footer. Escape cancels; Enter in a <see cref="NameField"/> confirms. Open it from anywhere; call
/// <see cref="Render"/> every frame after the mod's own <c>EndWindow</c> (a console modal cannot start inside a
/// console window).
/// <code>
/// _dialog.Open("DELETE PRESET", "DELETE", () => ConsoleUi.Hint("Delete 'x'?"), () => Delete(x) ? null : "Could not delete it.", ConsoleButton.Danger);
/// </code>
/// </summary>
internal sealed class ConsoleDialog
{
    private readonly string _id;
    private readonly string _signature;
    private readonly float _widthEm;
    private string _title = "";
    private string _action = "";
    private ConsoleButton _kind;
    private Action? _body;
    private Func<string?>? _confirm;
    private Func<bool>? _ready;
    private string _error = "";
    private float _bodyHeight;
    private bool _submit;
    private bool _close;

    public ConsoleDialog(string id, string signature, float widthEm = 26f)
    {
        _id = id;
        _signature = signature;
        _widthEm = widthEm;
    }

    public bool IsOpen => _body != null;

    /// <summary>
    /// Opens the dialog. <paramref name="confirm"/> runs when the <paramref name="action"/> button is pressed: null
    /// closes the dialog, a text keeps it open and is shown as the error. While <paramref name="ready"/> returns false
    /// the button is dimmed.
    /// </summary>
    public void Open(string title, string action, Action body, Func<string?> confirm,
        ConsoleButton kind = ConsoleButton.Primary, Func<bool>? ready = null)
    {
        (_title, _action, _body, _confirm, _kind, _ready) = (title, action, body, confirm, kind, ready);
        _error = "";
        _bodyHeight = 0f;
        _submit = _close = false;
    }

    /// <summary>Closes the dialog without its action (the thing it asks about is gone).</summary>
    public void Close() => _close = true;

    /// <summary>In the body: a name box across the dialog with the keyboard in it; Enter confirms.</summary>
    public void NameField(ImInputString name, string hint = "Name...")
    {
        if (ImGui.IsWindowAppearing()) ImGui.SetKeyboardFocusHere();
        if (ConsoleUi.TextField(_id + "-name", name, ImGuiInputTextFlags.EnterReturnsTrue, hint)) _submit = true;
    }

    /// <summary>Draws the dialog when it is open.</summary>
    public void Render()
    {
        if (_body == null) return;
        // ConsoleStyle's modal has a fixed size, set each frame: the body as measured last frame between its strips.
        float em = ImGui.GetFontSize();
        float body = _bodyHeight > 0f ? _bodyHeight : 6f * em;
        float2 view = ImGui.GetMainViewport().WorkSize;
        var size = new float2(MathF.Min(_widthEm * em, view.X - 2f * em),
            MathF.Min(ConsoleStyle.TitlebarHeight + ConsoleStyle.FooterHeight + body, view.Y - 2f * em));
        if (!ConsoleStyle.BeginModal(_id, _title, _signature, size)) return;

        bool cancel = _close, confirm = false;
        try
        {
            ConsoleStyle.BeginBody(_id + "-body");
            ConsoleStyle.PushWidgetStyle();
            try
            {
                _body();
                ConsoleUi.Message(_error, isError: true);
                _bodyHeight = ImGui.GetCursorPosY() + ConsoleStyle.ContentPaddingPx * 2f + em;
                cancel |= ImGui.IsWindowFocused(ImGuiFocusedFlags.RootAndChildWindows) && ImGui.IsKeyPressed(ImGuiKey.Escape, false);
            }
            finally
            {
                ConsoleStyle.PopWidgetStyle();
                ConsoleStyle.EndBody();
            }

            ConsoleStyle.BeginFooter();
            float cancelWidth = ConsoleWidgets.ButtonWidth("CANCEL"), actionWidth = ConsoleWidgets.ButtonWidth(_action);
            ConsoleStyle.FooterRightAlign(cancelWidth + actionWidth + ImGui.GetStyle().ItemSpacing.X);
            cancel |= ConsoleUi.Button("CANCEL", cancelWidth, id: _id + "-cancel");
            ConsoleUi.SameLine();
            bool ready = _ready == null || _ready();
            confirm = ConsoleUi.Button(_action, actionWidth, _kind, _id + "-confirm", ready) || (_submit && ready);
            ConsoleStyle.EndFooter();

            _submit = false;
            if (!cancel && confirm)
            {
                string? error = _confirm!();
                cancel = error == null;
                _error = error ?? "";
            }
            if (cancel)
            {
                ImGui.CloseCurrentPopup();
                _body = null;
                _confirm = null;
                _ready = null;
                _close = false;
            }
        }
        finally
        {
            ConsoleStyle.EndModal();
        }
    }
}
