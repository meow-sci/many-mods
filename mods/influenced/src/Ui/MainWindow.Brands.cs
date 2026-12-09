using System;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using MeowSci.Influenced.Core;
using KSA;
using MeowSci.KsaAbstractions;

namespace MeowSci.Influenced.Ui;

/// <summary>The Brands tab: brand picker, Create / Rename / Delete dialogs, and the brand's logos.</summary>
internal sealed partial class MainWindow
{
    /// <summary>The preview box's side: the Thumb Size setting, in text heights, so it follows the interface scale.</summary>
    private float ThumbnailSize => MathF.Round(ImGui.GetFontSize() * (float)_runtime.Settings.ThumbnailScale);

    /// <summary>The dialog showing over the window, if any.</summary>
    private enum Dialog
    {
        None,
        Create,
        Rename,
        Delete,
    }

    private Dialog _dialog;

    private static readonly string[] OrientationNames = ["Auto", "Horizontal", "Vertical", "Square"];

    private readonly ImInputString _dialogName = new(64);
    private string _dialogError = "";
    private bool _focusDialogName;
    private LibraryFileBrowser? _browser;
    private string? _browserBrand;

    private void DrawBrandsTab()
    {
        var store = _runtime.Brands;
        BrandRow("##influenced_brand_row");
        var brand = SelectedBrand();

        switch (ButtonRow("influenced_brand_buttons", [" Create Brand ", " Rename ", " Delete "], dangerIndex: 2,
                    enabled: brand != null, alwaysEnabledIndex: 0))
        {
            case 0:
                OpenNameDialog(Dialog.Create, "");
                break;
            case 1:
                OpenNameDialog(Dialog.Rename, brand!.Name);
                break;
            case 2:
                _dialog = Dialog.Delete;
                break;
        }

        SectionGap();
        CountedHeader("Logos", brand?.Logos.Count ?? 0);
        switch (ButtonRow("influenced_logo_buttons", [" Import Image... ", " Rescan ", " Open Folder "],
                    enabled: brand != null, alwaysEnabledIndex: 1))
        {
            case 0:
                _browser = new LibraryFileBrowser(store.Library(brand!), "influenced", $"IMPORT INTO {brand!.Name.ToUpperInvariant()}")
                {
                    ConsoleSignature = Signature,
                };
                _browserBrand = brand.Name;
                _browser.Open();
                break;
            case 1:
                store.Refresh();
                _runtime.Layer.RefreshImages();
                break;
            case 2:
                if (!OsFolder.TryOpen(brand!.Directory, out var error))
                    SetStatus(error, true);
                break;
        }

        SectionGap();
        DrawThumbnailSize();
        DrawLogoPane(brand);
    }

    // ---- logo previews ---------------------------------------------------------------------------

    /// <summary>
    /// Thumb Size: a slider only (no typing in a value), in pixels at the current interface scale, stored in text
    /// heights; saved when the drag ends rather than every frame of it.
    /// </summary>
    private void DrawThumbnailSize()
    {
        ConsoleWidgets.BeginRow("Thumb Size");
        var em = ImGui.GetFontSize();
        var pixels = ThumbnailSize;
        Span<char> value = stackalloc char[16];
        var length = ValueText(value, pixels, "F0", " px");
        if (ConsoleWidgets.SliderFloat("influenced_thumb_size", ref pixels,
                MathF.Round(em * (float)InfluencedSettings.MinThumbnailScale),
                MathF.Round(em * (float)InfluencedSettings.MaxThumbnailScale), value[..length], WidestValue,
                pending: false))
            _runtime.Settings.ThumbnailScale = pixels / em;
        if (ImGui.IsItemDeactivated())
            _runtime.SaveSettings();
        ConsoleWidgets.EndRow();
        // A double section gap sets the two hints apart from the Thumb Size row.
        ImGui.Dummy(new float2(0f, ConsoleStyle.ContentPaddingPx * 2f));
        ImGui.TextDisabled("Click icon to place manually");
        ImGui.TextDisabled("Right click icon to change settings");
    }

    /// <summary>
    /// A scrolling grid of the brand's logos. Only the rows in view are laid out (a list clipper over rows), so
    /// only those ask the thumbnail cache for an image: a brand of hundreds costs what a screenful does.
    /// </summary>
    private void DrawLogoPane(Brand? brand)
    {
        // Fills the window down to the footer whatever the preview size (the grid scrolls inside it), never less than
        // eight lines (128 px at the default font): a minimum tied to the preview size made big previews push the
        // pane past the window's bottom edge.
        var height = RemainingHeight(ImGui.GetFontSize() * 8f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new float2(10f, 10f));
        var shown = ImGui.BeginChild("##influenced_logo_pane", new float2(-1f, height),
            ImGuiChildFlags.Borders | ImGuiChildFlags.AlwaysUseWindowPadding);
        ImGui.PopStyleVar();
        if (shown && brand != null && brand.Logos.Count > 0)
            DrawLogoGrid(brand);
        ImGui.EndChild();
        LogoPaneOverflow = MathF.Max(0f, ImGui.GetItemRectMax().Y - _contentBottomY);
    }

    private void DrawLogoGrid(Brand brand)
    {
        var style = ImGui.GetStyle();
        // Wide enough for the preview and for its longest label, so small previews keep readable names.
        var cellWidth = MathF.Max(ThumbnailSize + style.FramePadding.X * 2f, ImGui.CalcTextSize("Horizontal").X) + 12f;
        var columns = Math.Max(1, (int)(ImGui.GetContentRegionAvail().X / cellWidth));
        var rows = (brand.Logos.Count + columns - 1) / columns;
        var rowHeight = ThumbnailSize + style.FramePadding.Y * 2f + ImGui.GetTextLineHeightWithSpacing() + 10f;

        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new float2(4f, 4f));
        if (!ImGui.BeginTable("##influenced_logo_grid", columns, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoPadOuterX))
        {
            ImGui.PopStyleVar();
            return;
        }
        BrandLogo? remove = null;
        ImGuiListClipper clipper = default;
        clipper.Begin(rows, rowHeight);
        while (clipper.Step())
        {
            for (var row = clipper.DisplayStart; row < clipper.DisplayEnd; row++)
            {
                ImGui.TableNextRow(ImGuiTableRowFlags.None, rowHeight);
                for (var column = 0; column < columns; column++)
                {
                    var index = row * columns + column;
                    ImGui.TableNextColumn();
                    if (index < brand.Logos.Count && DrawLogoCell(brand.Logos[index], index))
                        remove = brand.Logos[index];
                }
            }
        }
        clipper.End();
        ImGui.EndTable();
        ImGui.PopStyleVar();

        if (remove == null)
            return;
        if (_runtime.Brands.DeleteLogo(remove, out var error))
            SetStatus($"Moved '{remove.FileName}' to brands/.trash.", false);
        else
            SetStatus(error ?? "Could not remove the logo.", true);
    }

    /// <summary>One logo: click to place it, right-click to set its orientation or remove it. True = remove it.</summary>
    private bool DrawLogoCell(BrandLogo logo, int index)
    {
        ImGui.PushID(index);
        var cellX = ImGui.GetCursorPosX();
        var cellWidth = ImGui.GetContentRegionAvail().X;
        var framePadding = ImGui.GetStyle().FramePadding;
        var size = Fit(logo.Aspect);
        var texture = _runtime.Thumbnails.Get(logo.Path);

        // Centre the image in a square box so every row lines up whatever the logos' shapes.
        ImGui.SetCursorPosX(cellX + (cellWidth - size.X) * 0.5f - framePadding.X);
        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + (ThumbnailSize - size.Y) * 0.5f);
        bool clicked;
        if (texture is { } tex)
            clicked = ImGui.ImageButton("##thumb", tex, size);
        else
            clicked = ImGui.Button("...##thumb", size + framePadding * 2f);
        if (ImGui.IsItemHovered())
            ImGui.SetTooltip($"{logo.FileName}\n{logo.Width} x {logo.Height}");
        if (clicked)
        {
            _runtime.Placement.Begin(logo);
            SetStatus($"Placing '{logo.FileName}'...", false);
        }

        var remove = false;
        if (ImGui.BeginPopupContextItem("##logo_menu"))
        {
            ImGui.TextDisabled(logo.FileName);
            ImGui.Separator();
            for (var o = 0; o < OrientationNames.Length; o++)
            {
                var label = o == 0 ? $"Auto ({ShapeName(LogoShape.Classify(logo.Width, logo.Height))})" : OrientationNames[o];
                if (ImGui.MenuItem(label, default, (int)logo.Chosen == o))
                    _runtime.Brands.SetOrientation(logo, (LogoOrientation)o);
            }
            ImGui.Separator();
            if (ImGui.MenuItem("Remove"))
                remove = true;
            ImGui.EndPopup();
        }

        ImGui.SetCursorPosY(ImGui.GetCursorPosY() + (ThumbnailSize - size.Y) * 0.5f);
        var name = ShapeName(logo.Orientation);
        ImGui.SetCursorPosX(cellX + (cellWidth - ImGui.CalcTextSize(name).X) * 0.5f);
        ImGui.Text(name);
        ImGui.PopID();
        return remove;
    }

    private static string ShapeName(LogoOrientation orientation) => orientation switch
    {
        LogoOrientation.Horizontal => "Horizontal",
        LogoOrientation.Vertical => "Vertical",
        _ => "Square",
    };

    private float2 Fit(double aspect)
        => aspect >= 1
            ? new float2(ThumbnailSize, (float)(ThumbnailSize / aspect))
            : new float2((float)(ThumbnailSize * aspect), ThumbnailSize);

    private void OnImported(string fileName)
    {
        _runtime.Brands.Refresh();
        if (_browserBrand != null)
            SelectBrand(_browserBrand);
        SetStatus($"Imported '{fileName}' into {_browserBrand}.", false);
    }

    // ---- dialogs ---------------------------------------------------------------------------------

    private void OpenNameDialog(Dialog dialog, string name)
    {
        _dialogName.SetValue(name.AsSpan());
        _dialogError = "";
        _focusDialogName = true;
        _dialog = dialog;
    }

    /// <summary>The open dialog, as a console modal; drawn after the window has ended (see <see cref="Draw"/>).</summary>
    private void DrawDialog(Brand? brand)
    {
        if (_dialog == Dialog.None)
            return;
        if (_dialog != Dialog.Create && brand == null)
        {
            _dialog = Dialog.None;
            return;
        }
        var title = _dialog switch
        {
            Dialog.Create => "CREATE BRAND",
            Dialog.Rename => "RENAME BRAND",
            _ => "DELETE BRAND",
        };
        // Fixed size: one row, plus room for a wrapped error.
        var em = ImGui.GetFontSize();
        var body = ConsoleStyle.FrameHeightPx + (_dialogError.Length > 0 ? ImGui.GetTextLineHeightWithSpacing() * 2f : 0f);
        var size = new float2(24f * em,
            ConsoleStyle.TitlebarHeight + ConsoleStyle.FooterHeight + ConsoleStyle.ContentPaddingPx * 2f + body + em);
        var id = _dialog switch
        {
            Dialog.Create => "influenced-dialog-create",
            Dialog.Rename => "influenced-dialog-rename",
            _ => "influenced-dialog-delete",
        };
        if (!ConsoleStyle.BeginModal(id, title, Signature, size))
            return;
        var enter = false;
        ConsoleStyle.BeginBody();
        ConsoleStyle.PushWidgetStyle();
        try
        {
            if (_dialog == Dialog.Delete)
                ImGui.TextWrapped($"Delete '{brand!.Name}' and move its logos to brands/.trash?");
            else
                enter = NameRow();
            if (_dialogError.Length > 0)
            {
                ImGui.PushTextWrapPos(0f);
                ImGui.TextColored(ConsoleStyle.Danger, _dialogError);
                ImGui.PopTextWrapPos();
            }
        }
        finally
        {
            ConsoleStyle.PopWidgetStyle();
            ConsoleStyle.EndBody();
        }

        ConsoleStyle.BeginFooter();
        var confirmLabel = _dialog == Dialog.Delete ? "Delete" : "Confirm";
        var spacing = ImGui.GetStyle().ItemSpacing.X;
        ConsoleStyle.FooterRightAlign(ConsoleWidgets.ButtonWidth("CANCEL") + ConsoleWidgets.ButtonWidth(ButtonText(confirmLabel).Text) + spacing);
        var cancel = Button("Cancel", "Cancel", ButtonKind.Plain, float2.Zero) || ImGui.IsKeyPressed(ImGuiKey.Escape, false);
        ImGui.SameLine(0f, spacing);
        var confirm = Button("Confirm", confirmLabel, _dialog == Dialog.Delete ? ButtonKind.Danger : ButtonKind.Primary,
            float2.Zero) || enter;
        ConsoleStyle.EndFooter();

        if (cancel)
            CloseDialog();
        else if (confirm)
            ConfirmDialog(brand);
        ConsoleStyle.EndModal();
    }

    private void CloseDialog()
    {
        _dialog = Dialog.None;
        ImGui.CloseCurrentPopup();
    }

    private void ConfirmDialog(Brand? brand)
    {
        switch (_dialog)
        {
            case Dialog.Create:
            {
                var created = _runtime.Brands.Create(_dialogName.ToString(), out var error);
                if (created == null)
                {
                    RefuseName(error ?? "Could not create the brand.");
                    return;
                }
                SelectBrand(created);
                SetStatus($"Created brand '{created}'.", false);
                break;
            }
            case Dialog.Rename:
            {
                var oldName = brand!.Name;
                var renamed = _runtime.Brands.Rename(brand, _dialogName.ToString(), out var error);
                if (renamed == null)
                {
                    RefuseName(error ?? "Could not rename the brand.");
                    return;
                }
                SelectBrand(renamed);
                SetStatus($"Renamed '{oldName}' to '{renamed}'.", false);
                break;
            }
            case Dialog.Delete:
                if (_runtime.Brands.Delete(brand!, out var deleteError))
                {
                    var next = _runtime.Brands.Brands.Count > 0 ? _runtime.Brands.Brands[0].Name : "";
                    _runtime.Settings.CurrentBrand = next;
                    _runtime.SaveSettings();
                    SetStatus($"Deleted brand '{brand!.Name}'.", false);
                }
                else
                    SetStatus(deleteError ?? "Could not delete the brand.", true);
                break;
        }
        CloseDialog();
    }

    /// <summary>Shows why a name was refused and puts the cursor back in the field (Enter took it out).</summary>
    private void RefuseName(string error)
    {
        _dialogError = error;
        _focusDialogName = true;
    }

    /// <summary>The Name row: a text field in a console input well; true when Enter was pressed in it.</summary>
    private bool NameRow()
    {
        ConsoleWidgets.BeginRow("Name");
        if (_focusDialogName)
        {
            ImGui.SetKeyboardFocusHere();
            _focusDialogName = false;
        }
        var min = ImGui.GetCursorScreenPos();
        var width = ConsoleWidgets.RowControlWidth;
        ConsoleWidgets.InputWell(min, new float2(width, ConsoleStyle.FrameHeightPx));
        ImGui.PushStyleColor(ImGuiCol.FrameBg, ConsoleStyle.Transparent);
        ImGui.PushStyleColor(ImGuiCol.FrameBgHovered, ConsoleStyle.Transparent);
        ImGui.PushStyleColor(ImGuiCol.FrameBgActive, ConsoleStyle.Transparent);
        ImGui.PushStyleColor(ImGuiCol.Border, ConsoleStyle.Transparent);
        ImGui.PushStyleVar(ImGuiStyleVar.FramePadding,
            new float2(ConsoleWidgets.ComboTextPaddingPx, (ConsoleStyle.FrameHeightPx - ImGui.GetFontSize()) * 0.5f));
        ImGui.SetNextItemWidth(width);
        var enter = ImGui.InputText("##influenced_dialog_name", _dialogName, ImGuiInputTextFlags.EnterReturnsTrue);
        // BRUTAL refreshes ImInputString.Length only when InputText returns true, which with EnterReturnsTrue
        // is Enter alone: without this, Confirm clicked with the mouse reads an empty name.
        _dialogName.EvaluateLength();
        ImGui.PopStyleVar();
        ImGui.PopStyleColor(4);
        ConsoleWidgets.EndRow();
        return enter;
    }
}
