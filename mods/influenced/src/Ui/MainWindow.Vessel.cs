using System;
using System.Collections.Generic;
using System.Linq;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.Influenced.Core;
using MeowSci.Influenced.Game;
using MeowSci.ProjectedDecals;

namespace MeowSci.Influenced.Ui;

/// <summary>
/// The Vessel tab: pick a vessel (the controlled one when the tab opens), brand it now, list its logos. In the vehicle
/// editor it does the same for the craft being built.
/// </summary>
internal sealed partial class MainWindow
{
    private readonly ImInputString _vesselFilter = new(64);
    private readonly List<PlacedLogo> _vesselLogos = new();
    private readonly List<Vehicle> _vesselChoices = new();
    private string _vesselId = "";
    private int _level = -1;

    // The animated logo whose row is open for editing, and the settings being tried (applied on Confirm only).
    private PlacedLogo? _editing;
    private bool _editAnimate;
    private float _editSpeed = 1f;

    // The row being dragged to a new place in the list, and whether this press has dragged at all (so letting go
    // does not also count as a click that places the logo again).
    private PlacedLogo? _dragging;
    private bool _rowDragged;
    // Held past the top or bottom of the list, a dragged row moves on at a steady pace with the list scrolling under
    // it: the part of a row it has earned so far, and the height of a row (measured from the rows drawn).
    private float _dragCarry;
    private float _rowPitch;

    private void SelectControlledVessel()
    {
        if (Program.ControlledVehicle is { } vehicle && !Program.EditorFlag)
            _vesselId = vehicle.Id;
    }

    private static Vehicle? FindVessel(string id)
        => id.Length == 0 ? null : Universe.CurrentSystem?.Get(id) as Vehicle is { IsDisposed: false } v ? v : null;

    private void DrawVesselTab()
    {
        if (_level < 0)
            _level = (int)_runtime.Settings.AutoApplyLevel;

        // In the vehicle editor the tab brands the craft being built (saved with its design) instead of a vessel.
        var target = InfluencedRuntime.EditorTarget();
        var inEditor = target != null;
        if (target is { } editorTarget)
        {
            ConsoleWidgets.BeginRow("Craft");
            ImGui.AlignTextToFramePadding();
            ImGui.Text(editorTarget.Parts == null ? "No craft"
                : _runtime.Layer.EditorDesignName(editorTarget.Editor!) ?? "Unsaved craft");
            ConsoleWidgets.EndRow();
            if (editorTarget.Parts == null)
                target = null;
        }
        else
        {
            ConsoleWidgets.BeginRow("Vessel");
            VesselCombo(FindVessel(_vesselId));
            ConsoleWidgets.EndRow();
            if (FindVessel(_vesselId) is { } vehicle)
                target = BrandTarget.Of(vehicle);
        }
        BrandRow("influenced_vessel_brand");
        ConsoleWidgets.BeginRow("Amount");
        LevelCombo("influenced_vessel_amount", ref _level);
        ConsoleWidgets.EndRow();

        ImGui.Spacing();
        var brand = SelectedBrand();
        switch (ButtonRow("influenced_vessel_buttons", [" Apply ", " Remove Auto ", " Remove All "], dangerIndex: 2,
                    enabled: target != null, primaryIndex: 0))
        {
            case 0 when brand == null || brand.Logos.Count == 0:
                SetStatus(brand == null ? "Create a brand first." : $"Brand '{brand.Name}' has no logos.", true);
                break;
            case 0:
                var count = _runtime.AutoBrand(target!.Value, brand, (BrandingLevel)_level);
                SetStatus(_runtime.LastAutoBrand, count == 0);
                break;
            case 1:
                SetStatus($"Removed {_runtime.Layer.RemoveFrom(target!.Value, autoOnly: true)} auto logo(s).", false);
                break;
            case 2:
                SetStatus($"Removed {_runtime.Layer.RemoveFrom(target!.Value, autoOnly: false)} logo(s).", false);
                break;
        }

        if (target is { } shown)
            _runtime.Layer.LogosOn(shown, _vesselLogos);
        else
            _vesselLogos.Clear();
        SectionGap();
        CountedHeader(inEditor ? "Logos on Craft" : "Logos on Vessel", _vesselLogos.Count);
        SectionGap();
        DrawVesselLogos();
    }

    private void VesselCombo(Vehicle? selected)
    {
        if (!ConsoleWidgets.BeginComboControl("influenced_vessel", selected?.Id ?? "Select a vessel", pending: false))
            return;
        if (ImGui.IsWindowAppearing())
        {
            ImGui.SetKeyboardFocusHere();
            _vesselFilter.Clear();
        }
        ImGui.SetNextItemWidth(-1f);
        ImGui.InputTextWithHint("##influenced_vessel_filter", "filter..."u8, _vesselFilter);
        var text = _vesselFilter.ToString().Trim();
        var vessels = _vesselChoices;
        vessels.Clear();
        if (Universe.CurrentSystem?.All.UnsafeAsList() is { } all)
            foreach (var astronomical in all)
                if (astronomical is Vehicle { IsDisposed: false } vessel)
                    vessels.Add(vessel);
        vessels.Sort(static (a, b) => StringComparer.OrdinalIgnoreCase.Compare(a.Id, b.Id));
        for (var i = 0; i < vessels.Count; i++)
        {
            var id = vessels[i].Id;
            if (text.Length > 0 && !id.Contains(text, StringComparison.OrdinalIgnoreCase))
                continue;
            var isSelected = ReferenceEquals(vessels[i], selected);
            ImGui.PushID(i);
            if (ImGui.Selectable(id, isSelected))
                _vesselId = id;
            ImGui.PopID();
            if (isSelected) ImGui.SetItemDefaultFocus();
        }
        ConsoleWidgets.EndComboControl();
    }

    private const string PlaceAgainHint =
        ". Click to place it again (Esc keeps it where it is). Drag to reorder: a lower row draws over the rows above it.";

    /// <summary>"1.0 x 0.2 m" and how to place it again; formatted on the stack (it shows every frame).</summary>
    private static void LogoTooltip(PlacedLogo logo)
    {
        Span<char> text = stackalloc char[192];
        var length = ValueText(text, logo.Width, "F1", " x ");
        length += ValueText(text[length..], logo.Height, "F1", " m");
        if (length + PlaceAgainHint.Length <= text.Length)
        {
            PlaceAgainHint.CopyTo(text[length..]);
            length += PlaceAgainHint.Length;
        }
        ImGui.SetTooltip(text[..length]);
    }

    /// <summary>"  paused" or "  2.0x" after an animated logo's name ("" for a still one or one at 1x).</summary>
    private static string AnimationNote(PlacedLogo logo)
        => !logo.IsAnimated ? ""
            : !logo.Animate ? "  paused"
            : Math.Abs(logo.AnimationSpeed - 1.0) < 0.05 ? ""
            : SpeedNotes[Math.Clamp((int)Math.Round(logo.AnimationSpeed * 10), 1, SpeedNotes.Length - 1)];

    // "  0.1x" .. "  4.0x", made once: the row allocates nothing a frame.
    private static readonly string[] SpeedNotes =
        Enumerable.Range(0, 41).Select(i => $"  {i / 10.0:F1}x").ToArray();

    // UiPoints keys of the first rows (the harness points at them), made once: the window allocates nothing a frame.
    private static readonly string[] RowKeys = Enumerable.Range(0, 16).Select(i => $"vesselRow{i}").ToArray();
    private static readonly string[] RemoveKeys = Enumerable.Range(0, 16).Select(i => $"vesselRemove{i}").ToArray();
    private static readonly string[] EditKeys = Enumerable.Range(0, 16).Select(i => $"vesselEdit{i}").ToArray();

    private const string EditLabel = "EDIT";

    private const string MovedStatus = "Logo order changed: lower rows draw on top.";

    // Rows a second a dragged row moves on while held past the top or bottom of the list.
    private const float DragRowsPerSecond = 10f;

    /// <summary>
    /// An animated logo's row while it is edited: Animate (on/off), Speed (drawn but disabled while off), Confirm
    /// and Cancel. The logo plays the settings being tried; nothing changes until Confirm.
    /// </summary>
    private void DrawAnimationEditor(PlacedLogo logo, bool keyed, int row)
    {
        var confirm = ConsoleWidgets.ButtonWidth("CONFIRM");
        var cancel = ConsoleWidgets.ButtonWidth("CANCEL");
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new float2(4f, 0f));
        if (ImGui.BeginTable("##anim", 4, ImGuiTableFlags.SizingFixedFit | ImGuiTableFlags.NoPadOuterX))
        {
            ImGui.TableSetupColumn("##on", ImGuiTableColumnFlags.WidthFixed, ImGui.GetFrameHeight() * 2.4f);
            ImGui.TableSetupColumn("##speed", ImGuiTableColumnFlags.WidthStretch);
            ImGui.TableSetupColumn("##confirm", ImGuiTableColumnFlags.WidthFixed, confirm);
            ImGui.TableSetupColumn("##cancel", ImGuiTableColumnFlags.WidthFixed, cancel);
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ConsoleWidgets.Checkbox("influenced_animate", ref _editAnimate, pending: false);
            ConsoleWidgets.ItemTooltip("Play the animation; off shows its first frame.");
            if (keyed)
                UiPoints["vesselAnimate"] = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f
                                            - ImGui.GetMainViewport().Pos;
            ImGui.TableNextColumn();
            if (!_editAnimate) ImGui.BeginDisabled();
            Span<char> value = stackalloc char[16];
            var length = ValueText(value, _editSpeed, "F1", "x");
            var logSpeed = MathF.Log10(_editSpeed);
            if (ConsoleWidgets.SliderFloat("influenced_speed", ref logSpeed, (float)Math.Log10(PlacedLogo.MinAnimationSpeed),
                    (float)Math.Log10(PlacedLogo.MaxAnimationSpeed), value[..length], "10.0x", pending: false))
                _editSpeed = (float)PlacedLogo.ClampSpeed(Math.Round(Math.Pow(10, logSpeed), 1));
            ConsoleWidgets.ItemTooltip("How fast it plays: 1.0x is the speed the file gives.");
            if (!_editAnimate) ImGui.EndDisabled();
            ImGui.TableNextColumn();
            if (ConsoleWidgets.PositiveButton("CONFIRM", "anim-confirm", new float2(confirm, ImGui.GetFrameHeight())))
            {
                logo.Animate = _editAnimate;
                logo.AnimationSpeed = _editSpeed;
                logo.PreviewUntilFrame = -1;
                _editing = null;
                SetStatus($"'{logo.LogoFile}' {(logo.Animate ? $"plays at {logo.AnimationSpeed:F1}x" : "is paused")} (saved with the game).", false);
            }
            if (keyed)
                UiPoints["vesselConfirm"] = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f
                                            - ImGui.GetMainViewport().Pos;
            ImGui.TableNextColumn();
            if (ConsoleWidgets.Button("CANCEL", "anim-cancel", new float2(cancel, ImGui.GetFrameHeight())))
            {
                logo.PreviewUntilFrame = -1;
                _editing = null;
            }
            if (keyed)
                UiPoints["vesselCancel"] = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f
                                           - ImGui.GetMainViewport().Pos;
            ImGui.EndTable();
        }
        ImGui.PopStyleVar();
    }

    /// <summary>
    /// A scrolling table of the vessel's logos in draw order, clipped to the rows in view. Pointing at a row highlights
    /// its logo in red; clicking the row places that logo again; dragging it moves it up or down the list (a lower
    /// row draws over the rows above it where logos overlap); X removes it.
    /// </summary>
    private void DrawVesselLogos()
    {
        var height = RemainingHeight(ImGui.GetFrameHeightWithSpacing() * 3f);
        var flags = ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY
                    | ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.NoPadOuterX;
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new float2(8f, 4f));
        if (_editing != null && !_vesselLogos.Contains(_editing))
            _editing = null;
        if (!ImGui.BeginTable("##influenced_vessel_logos", 3, flags, new float2(-1f, height)))
        {
            ImGui.PopStyleVar();
            return;
        }
        var buttonWidth = ImGui.GetFrameHeight();
        var editWidth = ConsoleWidgets.ButtonWidth(EditLabel);
        ImGui.TableSetupColumn("##logo", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("##edit", ImGuiTableColumnFlags.WidthFixed, editWidth);
        ImGui.TableSetupColumn("##remove", ImGuiTableColumnFlags.WidthFixed, buttonWidth);
        ImGui.PushStyleVar(ImGuiStyleVar.SelectableTextAlign, new float2(0f, 0.5f));
        PlacedLogo? remove = null;
        PlacedLogo? replace = null;
        PlacedLogo? move = null, moveNextTo = null;
        var moveAfter = false;
        var outside = 0;
        var previousTop = float.NaN;
        var previousRow = -2;
        float dragTop = 0f, dragBottom = 0f, listTop = 0f, listBottom = 0f;
        var hoveredRow = ImGui.Internal.TableGetHoveredRow();
        var dragIndex = _dragging == null ? -1 : _vesselLogos.IndexOf(_dragging);
        if (dragIndex < 0)
            _dragging = null;
        ImGuiListClipper clipper = default;
        clipper.Begin(_vesselLogos.Count);
        // The dragged row is drawn even when it is scrolled out of view, or ImGui would end the drag.
        if (dragIndex >= 0)
            clipper.IncludeItemByIndex(dragIndex);
        while (clipper.Step())
        {
            for (var i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
            {
                var logo = _vesselLogos[i];
                ImGui.TableNextRow();
                if (_dragging != null ? ReferenceEquals(logo, _dragging) : ImGui.TableGetRowIndex() == hoveredRow)
                    _runtime.Layer.HighlightNext = logo.Id;
                var keyed = i < RowKeys.Length;
                ImGui.TableNextColumn();
                ImGui.PushID(logo.Id);
                var state = logo.Live ? ""
                    : logo.ImageState == DecalImageState.Loading ? "  (loading)"
                    : logo.TextureHandle < 0 ? "  (image missing)" : "  (part gone)";
                var editing = ReferenceEquals(logo, _editing);
                if (editing)
                    DrawAnimationEditor(logo, keyed, i);
                else
                {
                    // "###row" keeps the row's ID (under the logo's) apart from its number, so a dragged row
                    // stays the active item as it moves. The whole row is the click target (its highlight spans the row wherever the text starts);
                    // AllowOverlap keeps the row's own buttons clickable. The text is set in from the table's edge.
                    ImGui.SetCursorPosX(ImGui.GetCursorPosX() + ImGui.GetFontSize() * 0.6f);
                    // A dragged row is drawn selected, so it stays marked with the mouse past the list's edge, in the
                    // hover colour (the pressed one is too pale to read its text on).
                    var lifted = ReferenceEquals(logo, _dragging);
                    if (lifted)
                        ImGui.PushStyleColor(ImGuiCol.HeaderActive, ImGui.GetColorU32(ImGuiCol.HeaderHovered));
                    if (ImGui.Selectable($"{i + 1}.  {logo.Brand} / {logo.LogoFile}{(logo.Auto ? "  auto" : "")}{AnimationNote(logo)}{state}###row", lifted,
                            ImGuiSelectableFlags.SpanAllColumns | ImGuiSelectableFlags.AllowOverlap,
                            new float2(0f, buttonWidth)) && !_rowDragged)
                        replace = logo;
                    if (lifted)
                        ImGui.PopStyleColor();
                    var rowTop = ImGui.GetItemRectMin().Y;
                    if (previousRow == i - 1 && rowTop > previousTop)
                        _rowPitch = rowTop - previousTop;
                    (previousTop, previousRow) = (rowTop, i);
                    if (ImGui.IsItemActive() && ImGui.IsMouseDragging(ImGuiMouseButton.Left))
                    {
                        // The dragged row steps one row a frame toward the row under the mouse (the table's rows
                        // tile without gaps, so it settles there), or toward the end the mouse is past.
                        _dragging = logo;
                        _rowDragged = true;
                        (dragTop, dragBottom) = (rowTop, ImGui.GetItemRectMax().Y);
                        // The part of the list on screen: the cell's clip rectangle spans the table's visible height.
                        var drawList = ImGui.GetWindowDrawList();
                        (listTop, listBottom) = (drawList.GetClipRectMin().Y, drawList.GetClipRectMax().Y);
                        var mouseY = ImGui.GetMousePos().Y;
                        outside = hoveredRow >= 0 ? 0 : mouseY > listBottom ? 1 : mouseY < listTop ? -1 : 0;
                        var step = hoveredRow >= 0 ? Math.Sign(hoveredRow - ImGui.TableGetRowIndex()) : 0;
                        if (step > 0 && i + 1 < _vesselLogos.Count)
                            (move, moveNextTo, moveAfter) = (logo, _vesselLogos[i + 1], true);
                        else if (step < 0 && i > 0)
                            (move, moveNextTo, moveAfter) = (logo, _vesselLogos[i - 1], false);
                    }
                    if (keyed)
                        UiPoints[RowKeys[i]] = ImGui.GetItemRectMin() + new float2(ImGui.GetFontSize() * 4f,
                            ImGui.GetItemRectSize().Y * 0.5f) - ImGui.GetMainViewport().Pos;
                    if (ImGui.IsItemHovered() && !_rowDragged)
                        LogoTooltip(logo);
                }
                ImGui.TableNextColumn();
                if (logo.IsAnimated && !editing)
                {
                    if (ConsoleWidgets.Button(EditLabel, "edit", new float2(editWidth, buttonWidth)))
                    {
                        _editing = logo;
                        _editAnimate = logo.Animate;
                        _editSpeed = (float)logo.AnimationSpeed;
                    }
                    ConsoleWidgets.ItemTooltip("Animation: play or pause it, and how fast.");
                    if (keyed)
                        UiPoints[EditKeys[i]] = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f
                                                - ImGui.GetMainViewport().Pos;
                }
                ImGui.TableNextColumn();
                if (ConsoleWidgets.PrimaryButton("X", "remove", new float2(buttonWidth, buttonWidth)))
                    remove = logo;
                if (keyed)
                    UiPoints[RemoveKeys[i]] = (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f
                                              - ImGui.GetMainViewport().Pos;
                ImGui.PopID();
            }
        }
        clipper.End();
        // Held past the top or bottom of the list, the dragged row runs to that edge of the list, then moves on a row
        // at a time with the list scrolling a row under it, so it stays in view at the edge.
        if (_dragging != null && outside != 0 && dragIndex >= 0)
        {
            var next = dragIndex + outside;
            var pitch = _rowPitch > 0f ? _rowPitch : buttonWidth;
            if (next < 0 || next >= _vesselLogos.Count)
                _dragCarry = 0f;
            else if (outside > 0 ? dragBottom + pitch <= listBottom : dragTop - pitch >= listTop)
                (move, moveNextTo, moveAfter) = (_dragging, _vesselLogos[next], outside > 0);
            else if ((_dragCarry += DragRowsPerSecond * ImGui.GetIO().DeltaTime) >= 1f)
            {
                _dragCarry -= 1f;
                (move, moveNextTo, moveAfter) = (_dragging, _vesselLogos[next], outside > 0);
                ImGui.SetScrollY(Math.Clamp(ImGui.GetScrollY() + outside * pitch, 0f, ImGui.GetScrollMaxY()));
            }
        }
        else
            _dragCarry = 0f;
        ImGui.PopStyleVar();
        ImGui.EndTable();
        ImGui.PopStyleVar();
        // The logo plays what is being tried for as long as the tab shows it (scrolled out of view included).
        if (_editing != null)
        {
            _editing.PreviewAnimate = _editAnimate;
            _editing.PreviewSpeed = _editSpeed;
            _editing.PreviewUntilFrame = _runtime.Layer.Frame + 1;
        }
        if (move != null && _runtime.Layer.MoveNextTo(move, moveNextTo!, moveAfter))
            SetStatus(MovedStatus, false);
        if (!ImGui.IsMouseDown(ImGuiMouseButton.Left))
        {
            _dragging = null;
            _rowDragged = false;
        }
        if (remove != null)
        {
            if (ReferenceEquals(remove, _editing))
                _editing = null;
            _runtime.Layer.Remove([remove]);
        }
        else if (replace != null)
        {
            if (_runtime.Placement.BeginReplace(replace))
                SetStatus($"Placing '{replace.LogoFile}' again: click a hull, Esc keeps it where it was.", false);
        }
    }
}
