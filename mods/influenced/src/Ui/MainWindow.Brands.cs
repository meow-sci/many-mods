using System;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using MeowSci.Influenced.Core;
using MeowSci.KsaAbstractions;

namespace MeowSci.Influenced.Ui;

/// <summary>The Brands tab: brand picker, Create / Rename / Delete dialogs, and the brand's logos.</summary>
internal sealed partial class MainWindow
{
    /// <summary>The preview box's side: the Thumb Size setting, in text heights, so it follows the interface scale.</summary>
    private float ThumbnailSize => MathF.Round(ImGui.GetFontSize() * (float)_runtime.Settings.ThumbnailScale);
    private const string CreatePopup = "Create New Brand###influenced_create_brand";
    private const string RenamePopup = "Rename Brand###influenced_rename_brand";
    private const string DeletePopup = "Delete Brand###influenced_delete_brand";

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

        switch (ButtonRow("##influenced_brand_buttons", [" Create New ", " Rename ", " Delete "], dangerIndex: 2,
                    enabled: brand != null, alwaysEnabledIndex: 0))
        {
            case 0:
                OpenNameDialog(CreatePopup, "");
                break;
            case 1:
                OpenNameDialog(RenamePopup, brand!.Name);
                break;
            case 2:
                ImGui.OpenPopup(DeletePopup);
                break;
        }

        ImGui.Spacing();
        ImGui.SeparatorText($"Logos ({brand?.Logos.Count ?? 0})");
        switch (ButtonRow("##influenced_logo_buttons", [" Import PNG... ", " Rescan ", " Open Folder "],
                    enabled: brand != null, alwaysEnabledIndex: 1))
        {
            case 0:
                _browser = new LibraryFileBrowser(store.Library(brand!), "influenced", $"Import a logo into {brand!.Name}");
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

        DrawThumbnailSize();
        DrawLogoPane(brand);
        DrawCreateDialog();
        DrawRenameDialog(brand);
        DrawDeleteDialog(brand);
    }

    // ---- logo previews ---------------------------------------------------------------------------

    /// <summary>
    /// Thumb Size: a slider only (no typing in a value), in pixels at the current interface scale, stored in text
    /// heights; saved when the drag ends rather than every frame of it.
    /// </summary>
    private void DrawThumbnailSize()
    {
        if (!BeginFormTable("##influenced_thumb_row"))
            return;
        FormLabel("Thumb Size");
        var em = ImGui.GetFontSize();
        var pixels = ThumbnailSize;
        ImGui.SetNextItemWidth(-1f);
        if (ImGui.SliderFloat("##influenced_thumb_size", ref pixels,
                MathF.Round(em * (float)InfluencedSettings.MinThumbnailScale),
                MathF.Round(em * (float)InfluencedSettings.MaxThumbnailScale), "%.0f px",
                ImGuiSliderFlags.NoInput | ImGuiSliderFlags.AlwaysClamp))
            _runtime.Settings.ThumbnailScale = pixels / em;
        if (ImGui.IsItemDeactivatedAfterEdit())
            _runtime.SaveSettings();
        EndFormTable();
        ImGui.TextDisabled("Right click icon to change settings");
    }

    /// <summary>
    /// A scrolling grid of the brand's logos. Only the rows in view are laid out (a list clipper over rows), so
    /// only those ask the thumbnail cache for an image: a brand of hundreds costs what a screenful does.
    /// </summary>
    private void DrawLogoPane(Brand? brand)
    {
        var height = RemainingHeight(ThumbnailSize * 2f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new float2(10f, 10f));
        var shown = ImGui.BeginChild("##influenced_logo_pane", new float2(-1f, height),
            ImGuiChildFlags.Borders | ImGuiChildFlags.AlwaysUseWindowPadding);
        ImGui.PopStyleVar();
        if (shown && brand != null && brand.Logos.Count > 0)
            DrawLogoGrid(brand);
        ImGui.EndChild();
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

    private void OpenNameDialog(string popup, string name)
    {
        _dialogName.SetValue(name.AsSpan());
        _dialogError = "";
        _focusDialogName = true;
        ImGui.OpenPopup(popup);
    }

    private void DrawCreateDialog()
    {
        if (!BeginDialog(CreatePopup))
            return;
        if (NameDialogBody(out var confirmed) && confirmed)
        {
            var created = _runtime.Brands.Create(_dialogName.ToString(), out var error);
            if (created != null)
            {
                SelectBrand(created);
                SetStatus($"Created brand '{created}'.", false);
                ImGui.CloseCurrentPopup();
            }
            else
                RefuseName(error ?? "Could not create the brand.");
        }
        ImGui.EndPopup();
    }

    private void DrawRenameDialog(Brand? brand)
    {
        if (!BeginDialog(RenamePopup))
            return;
        if (brand == null)
            ImGui.CloseCurrentPopup();
        else if (NameDialogBody(out var confirmed) && confirmed)
        {
            var oldName = brand.Name;
            var renamed = _runtime.Brands.Rename(brand, _dialogName.ToString(), out var error);
            if (renamed != null)
            {
                SelectBrand(renamed);
                SetStatus($"Renamed '{oldName}' to '{renamed}'.", false);
                ImGui.CloseCurrentPopup();
            }
            else
                RefuseName(error ?? "Could not rename the brand.");
        }
        ImGui.EndPopup();
    }

    private void DrawDeleteDialog(Brand? brand)
    {
        if (!BeginDialog(DeletePopup))
            return;
        if (brand == null)
        {
            ImGui.CloseCurrentPopup();
            ImGui.EndPopup();
            return;
        }
        ImGui.Text($"Delete '{brand.Name}'?");
        ImGui.Spacing();
        if (DialogButtons(out var confirmed) && confirmed)
        {
            if (_runtime.Brands.Delete(brand, out var error))
            {
                var next = _runtime.Brands.Brands.Count > 0 ? _runtime.Brands.Brands[0].Name : "";
                _runtime.Settings.CurrentBrand = next;
                _runtime.SaveSettings();
                SetStatus($"Deleted brand '{brand.Name}'.", false);
            }
            else
                SetStatus(error ?? "Could not delete the brand.", true);
            ImGui.CloseCurrentPopup();
        }
        ImGui.EndPopup();
    }

    /// <summary>Shows why a name was refused and puts the cursor back in the field (Enter took it out).</summary>
    private void RefuseName(string error)
    {
        _dialogError = error;
        _focusDialogName = true;
    }

    private static bool BeginDialog(string popup)
    {
        // Fixed width, height fitted to the contents every frame (so an error line has room).
        ImGui.SetNextWindowSize(new float2(ImGui.GetFontSize() * 24f, 0f), ImGuiCond.Always);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new float2(SubmodUI.ContentPaddingX, 16f));
        var open = ImGui.BeginPopupModal(popup, ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoSavedSettings);
        ImGui.PopStyleVar();
        return open;
    }

    /// <summary>Name field, error line and Confirm / Cancel; true when a button (or Enter / Esc) ended it.</summary>
    private bool NameDialogBody(out bool confirmed)
    {
        var enter = false;
        if (BeginFormTable("##influenced_dialog_form"))
        {
            FormLabel("Name");
            if (_focusDialogName)
            {
                ImGui.SetKeyboardFocusHere();
                _focusDialogName = false;
            }
            ImGui.SetNextItemWidth(-1f);
            enter = ImGui.InputText("##influenced_dialog_name", _dialogName, ImGuiInputTextFlags.EnterReturnsTrue);
            // BRUTAL refreshes ImInputString.Length only when InputText returns true, which with EnterReturnsTrue
            // is Enter alone: without this, Confirm clicked with the mouse reads an empty name.
            _dialogName.EvaluateLength();
            EndFormTable();
        }
        if (_dialogError.Length > 0)
        {
            ImGui.PushTextWrapPos(0f);
            ImGui.TextColored(ErrorColor, _dialogError);
            ImGui.PopTextWrapPos();
        }
        ImGui.Spacing();
        var ended = DialogButtons(out confirmed);
        if (enter)
        {
            confirmed = true;
            ended = true;
        }
        return ended;
    }

    /// <summary>Confirm / Cancel (Esc cancels); Cancel closes the popup itself.</summary>
    private static bool DialogButtons(out bool confirmed)
    {
        confirmed = false;
        var clicked = ButtonRow("##influenced_dialog_buttons", [" Confirm ", " Cancel "], dangerIndex: 1);
        if (clicked == 0)
        {
            confirmed = true;
            return true;
        }
        if (clicked == 1 || ImGui.IsKeyPressed(ImGuiKey.Escape, false))
        {
            ImGui.CloseCurrentPopup();
            return true;
        }
        return false;
    }
}
