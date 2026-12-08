using System;
using System.Collections.Generic;
using System.Linq;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.Influenced.Core;
using MeowSci.Influenced.Game;
using MeowSci.KsaAbstractions;

namespace MeowSci.Influenced.Ui;

/// <summary>
/// The Influenced window: a Brands tab (pick a brand, manage it and its logos, click a logo to place it),
/// a Vessel tab (brand the controlled vessel now, list and remove its logos) and a Settings tab (current
/// brand, auto apply at launch, placement defaults). Hidden while place mode is on.
/// </summary>
internal sealed class MainWindow
{
    private const float ThumbnailSize = 96f;

    private static readonly string[] OrientationNames = ["Auto", "Horizontal", "Vertical", "Square"];
    private static readonly string[] LevelNames = ["Tasteful", "Not tasteful", "Influencer"];

    private readonly InfluencedRuntime _runtime;
    private readonly ImInputString _newBrandName = new(64);
    private readonly ImInputString _renameBrand = new(64);
    private readonly ImInputString _brandFilter = new(64);
    private readonly ImInputString _settingsBrandFilter = new(64);
    private LibraryFileBrowser? _browser;
    private string? _browserBrand;
    private bool _visible;

    /// <summary>The brand the Brands tab shows: starts at the current brand, changeable just for this window.</summary>
    private string _workingBrand = "";

    private string _status = "";
    private bool _statusIsError;
    private bool _confirmDeleteBrand;
    private int _levelForNow = -1;
    private readonly HashSet<int> _selectedLogos = new();

    public MainWindow(InfluencedRuntime runtime) => _runtime = runtime;

    public bool Visible
    {
        get => _visible;
        set
        {
            if (value && !_visible)
                _workingBrand = _runtime.Settings.CurrentBrand; // each opening starts from the current brand
            _visible = value;
        }
    }

    public string Status => _status;

    public void Toggle() => Visible = !Visible;

    public void OnPlacementEnded(string status) => SetStatus(status, false);

    private void SetStatus(string status, bool isError)
    {
        _status = status;
        _statusIsError = isError;
    }

    public void Draw()
    {
        _browser?.Render(OnImported);
        // Place mode hides the window so the vessel is in full view; it comes back when placing ends.
        if (!_visible || _runtime.Placement.Active)
            return;

        ImGui.SetNextWindowSize(new float2(560, 620), ImGuiCond.FirstUseEver);
        var open = ImGui.Begin("Influenced###influenced-main", ref _visible);
        try
        {
            if (!open)
                return;
            SubmodUI.BeginContentArea("##influenced_content");
            if (ImGui.BeginTabBar("##influenced_tabs"))
            {
                if (ImGui.BeginTabItem(" Brands ##influenced_tab_brands"))
                {
                    DrawBrandsTab();
                    ImGui.EndTabItem();
                }
                if (ImGui.BeginTabItem(" Vessel ##influenced_tab_vessel"))
                {
                    DrawVesselTab();
                    ImGui.EndTabItem();
                }
                if (ImGui.BeginTabItem(" Settings ##influenced_tab_settings"))
                {
                    DrawSettingsTab();
                    ImGui.EndTabItem();
                }
                ImGui.EndTabBar();
            }
            DrawStatus();
            SubmodUI.EndContentArea();
        }
        finally
        {
            ImGui.End();
        }
    }

    // ---- Brands tab ------------------------------------------------------------------------------

    private void DrawBrandsTab()
    {
        var store = _runtime.Brands;
        var brand = store.Find(_workingBrand) ?? store.Find(_runtime.Settings.CurrentBrand)
                    ?? store.Brands.FirstOrDefault();
        _workingBrand = brand?.Name ?? "";

        if (LabelledRow("Brand", "##influenced_brand_row"))
        {
            if (BrandCombo("##influenced_working_brand", ref _workingBrand, _brandFilter))
                _confirmDeleteBrand = false;
            ImGui.EndTable();
        }
        ImGui.PopStyleVar();

        if (brand != null && !string.Equals(brand.Name, _runtime.Settings.CurrentBrand, StringComparison.Ordinal))
        {
            ImGui.TextDisabled($"Using '{brand.Name}' for now; the current brand is '{_runtime.Settings.CurrentBrand}'.");
            ImGui.SameLine(0, 12);
            if (ImGui.SmallButton(" Make current ##influenced_make_current"))
            {
                _runtime.Settings.CurrentBrand = brand.Name;
                _runtime.SaveSettings();
            }
        }

        ImGui.Spacing();
        if (ImGui.CollapsingHeader("Manage brands (?)##influenced_manage", brand == null ? ImGuiTreeNodeFlags.DefaultOpen : 0))
        {
            ImGui.SetItemTooltip("A brand is a folder of PNG logos in the mod's data folder.");
            DrawManageBrands(brand);
        }

        ImGui.Spacing();
        if (brand == null)
        {
            ImGui.TextDisabled("Create a brand to start.");
            return;
        }

        ImGui.SeparatorText($"Logos of {brand.Name} ( {brand.Logos.Count} )");
        if (ImGui.Button(" Import PNG... ##influenced_import"))
        {
            _browser = new LibraryFileBrowser(store.Library(brand), "influenced", $"Import a logo into {brand.Name}");
            _browserBrand = brand.Name;
            _browser.Open();
        }
        ImGui.SameLine(0, 8);
        if (ImGui.Button(" Rescan ##influenced_rescan"))
        {
            store.Refresh();
            _runtime.Layer.RefreshImages();
        }
        ImGui.SameLine(0, 12);
        ImGui.AlignTextToFramePadding();
        ImGui.TextDisabled("Click a logo to place it on a vessel.");

        if (brand.Logos.Count == 0)
        {
            ImGui.Spacing();
            ImGui.TextDisabled("No logos yet: import PNGs, or drop them into");
            ImGui.TextDisabled(brand.Directory);
            return;
        }
        DrawLogoGrid(brand);
    }

    private void DrawManageBrands(Brand? brand)
    {
        var store = _runtime.Brands;
        ImGui.SetNextItemWidth(220f);
        ImGui.InputTextWithHint("##influenced_new_brand", "new brand name"u8, _newBrandName);
        ImGui.SameLine(0, 8);
        if (ImGui.Button(" Create ##influenced_create_brand"))
        {
            var created = store.Create(_newBrandName.ToString(), out var error);
            if (created != null)
            {
                _newBrandName.Clear();
                _workingBrand = created;
                if (store.Find(_runtime.Settings.CurrentBrand) == null)
                {
                    _runtime.Settings.CurrentBrand = created;
                    _runtime.SaveSettings();
                }
                SetStatus($"Created brand '{created}'.", false);
            }
            else
                SetStatus(error ?? "Could not create the brand.", true);
        }

        if (brand == null)
            return;
        ImGui.SetNextItemWidth(220f);
        ImGui.InputTextWithHint("##influenced_rename_brand", "rename to"u8, _renameBrand);
        ImGui.SameLine(0, 8);
        if (ImGui.Button($" Rename '{brand.Name}' ##influenced_rename"))
        {
            var oldName = brand.Name;
            var renamed = store.Rename(brand, _renameBrand.ToString(), out var error);
            if (renamed != null)
            {
                _renameBrand.Clear();
                _workingBrand = renamed;
                if (string.Equals(_runtime.Settings.CurrentBrand, oldName, StringComparison.OrdinalIgnoreCase))
                {
                    _runtime.Settings.CurrentBrand = renamed;
                    _runtime.SaveSettings();
                }
                SetStatus($"Renamed '{oldName}' to '{renamed}'. Logos already on vessels keep their old image paths.", false);
            }
            else
                SetStatus(error ?? "Could not rename the brand.", true);
        }

        if (!_confirmDeleteBrand)
        {
            if (DangerButton($" Remove '{brand.Name}'... ##influenced_delete_brand"))
                _confirmDeleteBrand = true;
            return;
        }
        ImGui.TextColored(new float4(1f, 0.85f, 0.2f, 1f),
            $"Remove '{brand.Name}'? Its folder moves to brands/.trash (recoverable by hand).");
        if (DangerButton(" Yes, remove ##influenced_delete_brand_yes"))
        {
            _confirmDeleteBrand = false;
            if (store.Delete(brand, out var error))
            {
                if (string.Equals(_runtime.Settings.CurrentBrand, brand.Name, StringComparison.OrdinalIgnoreCase))
                {
                    _runtime.Settings.CurrentBrand = store.Brands.FirstOrDefault()?.Name ?? "";
                    _runtime.SaveSettings();
                }
                _workingBrand = _runtime.Settings.CurrentBrand;
                SetStatus($"Removed brand '{brand.Name}'.", false);
            }
            else
                SetStatus(error ?? "Could not remove the brand.", true);
        }
        ImGui.SameLine(0, 8);
        if (ImGui.Button(" Keep it ##influenced_delete_brand_no"))
            _confirmDeleteBrand = false;
    }

    private void DrawLogoGrid(Brand brand)
    {
        var style = ImGui.GetStyle();
        var cell = ThumbnailSize + style.FramePadding.X * 2 + 16f;
        var columns = Math.Max(1, (int)(ImGui.GetContentRegionAvail().X / cell));
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new float2(6f, 6f));
        if (!ImGui.BeginTable("##influenced_logos", columns, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoPadOuterX))
        {
            ImGui.PopStyleVar();
            return;
        }
        BrandLogo? remove = null;
        for (var i = 0; i < brand.Logos.Count; i++)
        {
            var logo = brand.Logos[i];
            ImGui.TableNextColumn();
            ImGui.PushID(i);
            var size = Fit(logo.Aspect);
            var texture = _runtime.Thumbnails.Get(logo.Path);
            bool clicked;
            if (texture is { } tex)
            {
                // Centre the image in its square cell.
                ImGui.SetCursorPosX(ImGui.GetCursorPosX() + (ThumbnailSize - size.X) * 0.5f);
                clicked = ImGui.ImageButton("##thumb", tex, size);
            }
            else
                clicked = ImGui.Button("loading...##thumb", new float2(ThumbnailSize, ThumbnailSize));
            if (ImGui.IsItemHovered())
                ImGui.SetTooltip($"{logo.FileName}\n{logo.Width} x {logo.Height}, {logo.Orientation.ToString().ToLowerInvariant()}\nClick to place it on a vessel.");
            if (clicked)
            {
                _runtime.Placement.Begin(logo);
                SetStatus($"Placing '{logo.FileName}'...", false);
            }

            ImGui.Text(Ellipsize(logo.FileName, 16));
            var chosen = (int)logo.Chosen;
            ImGui.SetNextItemWidth(ThumbnailSize);
            var preview = logo.Chosen == LogoOrientation.Auto
                ? $"Auto ({logo.Orientation})"
                : OrientationNames[chosen];
            if (ImGui.BeginCombo("##orientation", preview))
            {
                for (var o = 0; o < OrientationNames.Length; o++)
                    if (ImGui.Selectable(OrientationNames[o], o == chosen))
                        _runtime.Brands.SetOrientation(logo, (LogoOrientation)o);
                ImGui.EndCombo();
            }
            if (ImGui.SmallButton(" remove ##remove_logo"))
                remove = logo;
            ImGui.PopID();
        }
        ImGui.EndTable();
        ImGui.PopStyleVar();

        if (remove != null)
        {
            if (_runtime.Brands.DeleteLogo(remove, out var error))
                SetStatus($"Moved '{remove.FileName}' to brands/.trash.", false);
            else
                SetStatus(error ?? "Could not remove the logo.", true);
        }
    }

    private void OnImported(string fileName)
    {
        _runtime.Brands.Refresh();
        if (_browserBrand != null)
            _workingBrand = _browserBrand;
        SetStatus($"Imported '{fileName}' into {_browserBrand}.", false);
    }

    // ---- Vessel tab ------------------------------------------------------------------------------

    private void DrawVesselTab()
    {
        var vehicle = Program.ControlledVehicle;
        if (vehicle == null || Program.EditorFlag)
        {
            ImGui.TextDisabled("Fly a vessel to brand it.");
            return;
        }
        ImGui.Text($"Vessel: {vehicle.Id}");
        ImGui.Spacing();

        var store = _runtime.Brands;
        var brand = store.Find(_workingBrand) ?? store.Find(_runtime.Settings.CurrentBrand);
        if (_levelForNow < 0)
            _levelForNow = (int)_runtime.Settings.AutoApplyLevel;
        if (LabelledRow("Brand", "##influenced_vessel_row"))
        {
            BrandCombo("##influenced_vessel_brand", ref _workingBrand, _brandFilter);
            ImGui.TableNextRow();
            ImGui.TableNextColumn(); ImGui.AlignTextToFramePadding(); ImGui.Text("Amount");
            ImGui.TableNextColumn(); ImGui.SetNextItemWidth(-1f);
            if (ImGui.BeginCombo("##influenced_level_now", LevelNames[Math.Clamp(_levelForNow, 0, 2)]))
            {
                for (var i = 0; i < LevelNames.Length; i++)
                    if (ImGui.Selectable(LevelNames[i], i == _levelForNow))
                        _levelForNow = i;
                ImGui.EndCombo();
            }
            ImGui.EndTable();
        }
        ImGui.PopStyleVar();

        var canBrand = brand != null && brand.Logos.Count > 0;
        if (!canBrand) ImGui.BeginDisabled();
        if (ImGui.Button(" Brand this vessel ##influenced_brand_now") && brand != null)
        {
            var count = _runtime.AutoBrand(vehicle, brand, (BrandingLevel)_levelForNow);
            SetStatus(_runtime.LastAutoBrand, count == 0);
        }
        if (!canBrand) ImGui.EndDisabled();
        ImGui.SameLine(0, 8);
        if (ImGui.Button(" Remove auto logos ##influenced_unbrand_auto"))
            SetStatus($"Removed {_runtime.Layer.RemoveFromVehicle(vehicle.Id, autoOnly: true)} auto-placed logo(s).", false);
        ImGui.SameLine(0, 8);
        if (DangerButton(" Remove all ##influenced_unbrand_all"))
            SetStatus($"Removed {_runtime.Layer.RemoveFromVehicle(vehicle.Id, autoOnly: false)} logo(s).", false);

        var logos = _runtime.Layer.Logos.Where(l => l.VehicleId == vehicle.Id).ToList();
        ImGui.Spacing();
        ImGui.SeparatorText($"Logos on this vessel ( {logos.Count} )");
        _selectedLogos.RemoveWhere(id => logos.All(l => l.Id != id));
        var rowHeight = ImGui.GetTextLineHeightWithSpacing();
        if (ImGui.BeginListBox("##influenced_placed", new float2(-1f, rowHeight * Math.Clamp(logos.Count, 3, 12) + 8f)))
        {
            foreach (var logo in logos)
            {
                var state = logo.Live ? "" : logo.TextureHandle < 0 ? "  [image missing]" : "  [part gone]";
                var label = $"#{logo.Id}  {logo.Brand}/{logo.LogoFile}  {logo.Width:0.0}x{logo.Height:0.0} m"
                            + $"{(logo.Auto ? "  auto" : "")}{state}##influenced_placed_{logo.Id}";
                var selected = _selectedLogos.Contains(logo.Id);
                if (ImGui.Selectable(label, selected))
                {
                    if (!ImGui.GetIO().KeyCtrl)
                        _selectedLogos.Clear();
                    if (!selected || !ImGui.GetIO().KeyCtrl)
                        _selectedLogos.Add(logo.Id);
                    else
                        _selectedLogos.Remove(logo.Id);
                }
            }
            ImGui.EndListBox();
        }
        var any = _selectedLogos.Count > 0;
        if (!any) ImGui.BeginDisabled();
        if (DangerButton($" Remove selected ( {_selectedLogos.Count} ) ##influenced_remove_selected"))
        {
            _runtime.Layer.Remove(logos.Where(l => _selectedLogos.Contains(l.Id)).ToList());
            _selectedLogos.Clear();
        }
        if (!any) ImGui.EndDisabled();
        ImGui.SameLine(0, 12);
        ImGui.AlignTextToFramePadding();
        ImGui.TextDisabled("Ctrl+click selects several.");
    }

    // ---- Settings tab ----------------------------------------------------------------------------

    private void DrawSettingsTab()
    {
        var settings = _runtime.Settings;
        var changed = false;

        ImGui.SeparatorText("Current brand");
        var current = settings.CurrentBrand;
        if (LabelledRow("Brand", "##influenced_settings_brand_row"))
        {
            if (BrandCombo("##influenced_current_brand", ref current, _settingsBrandFilter))
            {
                settings.CurrentBrand = current;
                _workingBrand = current;
                changed = true;
            }
            ImGui.EndTable();
        }
        ImGui.PopStyleVar();
        ImGui.TextDisabled("Every screen starts with this brand; each can switch to another for a while.");

        ImGui.Spacing();
        ImGui.SeparatorText("Auto apply brand");
        var enabled = settings.AutoApplyEnabled;
        if (ImGui.Checkbox("Brand every vessel when it is launched##influenced_auto", ref enabled))
        {
            settings.AutoApplyEnabled = enabled;
            changed = true;
        }
        if (!enabled) ImGui.BeginDisabled();
        var level = (int)settings.AutoApplyLevel;
        changed |= LevelRadio("Tasteful", "One logo on a small vessel, two on a large one.", 0, ref level);
        changed |= LevelRadio("Not tasteful", "Rings of big logos, every logo of the brand, on every side.", 1, ref level);
        changed |= LevelRadio("Influencer", "Plastered everywhere: overlapping, oversized, crooked, mirrored.", 2, ref level);
        settings.AutoApplyLevel = (BrandingLevel)level;
        if (!enabled) ImGui.EndDisabled();
        ImGui.TextDisabled("Horizontal logos run along the vessel's long axis, vertical ones stand along it,\nsquare ones stand upright. Set a logo's shape on the Brands tab.");

        ImGui.Spacing();
        ImGui.SeparatorText("Placing by hand");
        var size = (float)settings.PlaceSizeMetres;
        var alpha = (float)settings.PreviewAlpha;
        var stay = settings.StayInPlaceMode;
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new float2(6f, 6f));
        if (ImGui.BeginTable("##influenced_place_grid", 4, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoPadOuterX))
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn(); ImGui.AlignTextToFramePadding(); ImGui.Text("Size (m)");
            ImGui.TableNextColumn(); ImGui.SetNextItemWidth(-1f);
            if (ImGui.DragFloat("##influenced_size", ref size, 0.05f, 0.05f, 100f, "%.2f"))
            {
                settings.PlaceSizeMetres = size;
                changed = true;
            }
            ImGui.TableNextColumn(); ImGui.AlignTextToFramePadding(); ImGui.Text("Preview");
            ImGui.TableNextColumn(); ImGui.SetNextItemWidth(-1f);
            if (ImGui.SliderFloat("##influenced_preview_alpha", ref alpha, 0.1f, 1f, "%.2f"))
            {
                settings.PreviewAlpha = alpha;
                changed = true;
            }
            ImGui.EndTable();
        }
        ImGui.PopStyleVar();
        if (ImGui.Checkbox("Keep placing after a click (Esc to stop)##influenced_stay", ref stay))
        {
            settings.StayInPlaceMode = stay;
            changed = true;
        }
        ImGui.Checkbox("Debug: draw logo boxes as a magenta checker##influenced_debug", ref _runtime.Layer.DebugBoxes);
        ImGui.TextDisabled("Place mode: A/D rotate 15 degrees, W flips top to bottom, S flips left to right,\nQ/E resize, Shift+click keeps placing, Esc stops.");

        ImGui.Spacing();
        ImGui.TextDisabled($"Data folder: {_runtime.DataDirectory}");
        if (!string.IsNullOrEmpty(_runtime.Layer.LastError))
            ImGui.TextColored(new float4(1f, 0.3f, 0.3f, 1f), $"Renderer: {_runtime.Layer.LastError}");
        if (changed)
            _runtime.SaveSettings();
    }

    private static bool LevelRadio(string label, string description, int value, ref int level)
    {
        var changed = ImGui.RadioButton($"{label}##influenced_level_{value}", ref level, value);
        ImGui.SameLine(0, 12);
        ImGui.AlignTextToFramePadding();
        ImGui.TextDisabled(description);
        return changed;
    }

    // ---- shared bits -----------------------------------------------------------------------------

    private bool BrandCombo(string id, ref string selected, ImInputString filter)
    {
        var brands = _runtime.Brands.Brands;
        var changed = false;
        ImGui.SetNextItemWidth(-1f);
        if (!ImGui.BeginCombo(id, brands.Count == 0 ? "(no brands yet)" : selected))
            return false;
        if (ImGui.IsWindowAppearing())
        {
            ImGui.SetKeyboardFocusHere();
            filter.Clear();
        }
        ImGui.SetNextItemWidth(-1f);
        ImGui.InputTextWithHint($"{id}_filter", "filter..."u8, filter);
        var text = filter.ToString().Trim();
        for (var i = 0; i < brands.Count; i++)
        {
            var name = brands[i].Name;
            if (text.Length > 0 && !name.Contains(text, StringComparison.OrdinalIgnoreCase))
                continue;
            var isSelected = string.Equals(name, selected, StringComparison.OrdinalIgnoreCase);
            ImGui.PushID(i);
            if (ImGui.Selectable($"{name}  ({brands[i].Logos.Count} logos)", isSelected))
            {
                selected = name;
                changed = true;
            }
            ImGui.PopID();
            if (isSelected) ImGui.SetItemDefaultFocus();
        }
        ImGui.EndCombo();
        return changed;
    }

    /// <summary>Begins a label + widget table (¼ : ¾) with the first row's label drawn; pop CellPadding after.</summary>
    private static bool LabelledRow(string label, string id)
    {
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new float2(6f, 6f));
        if (!ImGui.BeginTable(id, 2, ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.NoPadOuterX))
            return false;
        ImGui.TableSetupColumn("##lbl", ImGuiTableColumnFlags.WidthStretch, 1f);
        ImGui.TableSetupColumn("##widget", ImGuiTableColumnFlags.WidthStretch, 3f);
        ImGui.TableNextRow();
        ImGui.TableNextColumn(); ImGui.AlignTextToFramePadding(); ImGui.Text(label);
        ImGui.TableNextColumn();
        return true;
    }

    private static bool DangerButton(string label)
    {
        ImGui.PushStyleColor(ImGuiCol.Button, ImGui.GetColorU32(KSAColor.Xkcd.Scarlet));
        ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetColorU32(KSAColor.Xkcd.PaleGrey));
        var clicked = ImGui.Button(label);
        ImGui.PopStyleColor();
        ImGui.PopStyleColor();
        return clicked;
    }

    private void DrawStatus()
    {
        if (string.IsNullOrEmpty(_status))
            return;
        ImGui.Spacing();
        if (_statusIsError)
            ImGui.TextColored(new float4(1f, 0.3f, 0.3f, 1f), _status);
        else
            ImGui.TextColored(new float4(0.4f, 1f, 0.4f, 1f), _status);
    }

    private static float2 Fit(double aspect)
        => aspect >= 1
            ? new float2(ThumbnailSize, (float)(ThumbnailSize / aspect))
            : new float2((float)(ThumbnailSize * aspect), ThumbnailSize);

    private static string Ellipsize(string text, int max)
        => text.Length <= max ? text : text[..(max - 1)] + "…";
}
