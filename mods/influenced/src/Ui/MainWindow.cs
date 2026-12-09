using System;
using System.Collections.Generic;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.Influenced.Core;
using MeowSci.Influenced.Game;
using MeowSci.KsaAbstractions;

namespace MeowSci.Influenced.Ui;

/// <summary>Which tab of the window is showing.</summary>
internal enum WindowTab
{
    Brands,
    Vessel,
    Settings,
}

/// <summary>
/// The Influenced window: Brands (pick and manage brands, import logos, click a logo to place it), Vessel (brand
/// a vessel now, list and remove its logos) and Settings (auto apply, placing by hand). One brand selection is
/// shared by every tab and remembered as <see cref="InfluencedSettings.CurrentBrand"/>. Hidden while place mode
/// is on. Game thread only.
/// </summary>
internal sealed partial class MainWindow
{
    private static readonly string[] LevelNames = ["Tasteful", "Not Tasteful", "Influencer"];
    private static readonly float4 ErrorColor = new(1f, 0.3f, 0.3f, 1f);

    private readonly InfluencedRuntime _runtime;
    private readonly ImInputString _brandFilter = new(64);
    private bool _visible;
    private WindowTab _tab = WindowTab.Brands;
    private WindowTab? _requestedTab;

    /// <summary>Screen y of the bottom of the window's content, for panes that fill the rest of the window.</summary>
    private float _contentBottomY;

    private string _status = "";
    private bool _statusIsError;

    public MainWindow(InfluencedRuntime runtime) => _runtime = runtime;

    public bool Visible
    {
        get => _visible;
        set
        {
            if (value && !_visible && _tab == WindowTab.Vessel)
                SelectControlledVessel(); // reopening on the Vessel tab activates it again
            _visible = value;
        }
    }

    /// <summary>The last result or error (shown in the window only when it is an error).</summary>
    public string Status => _status;

    public WindowTab Tab => _tab;

    /// <summary>
    /// Centre of each button-row button as last drawn, keyed by its label without spaces ("CreateNew", "Confirm"),
    /// in pixels from the game window's top-left corner (what the harness's <c>ui.pointer</c> takes), so a scenario
    /// can click them. ImGui itself counts from the desktop when multi-viewport is on, so the main viewport's
    /// position is taken off.
    /// </summary>
    public static Dictionary<string, float2> UiPoints { get; } = new();

    /// <summary>Where the window was last drawn (x, y, width, height in pixels; zero before the first draw).</summary>
    public float4 LastRect { get; private set; }

    public void Toggle() => Visible = !Visible;

    /// <summary>Switches to <paramref name="tab"/> on the next draw.</summary>
    public void RequestTab(WindowTab tab) => _requestedTab = tab;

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

        // Sized in font heights (the game scales its interface) and kept on screen: a remembered spot from a
        // larger display must not leave the window hanging off the edge.
        var viewport = ImGui.GetMainViewport();
        var workPos = viewport.WorkPos;
        var workSize = viewport.WorkSize;
        var em = ImGui.GetFontSize();
        var minimum = new float2(MathF.Min(24f * em, workSize.X), MathF.Min(26f * em, workSize.Y));
        ImGui.SetNextWindowSizeConstraints(minimum, workSize);
        ImGui.SetNextWindowSize(new float2(MathF.Min(30f * em, workSize.X), MathF.Min(40f * em, workSize.Y * 0.85f)),
            ImGuiCond.FirstUseEver);
        ImGui.SetNextWindowPos(workPos + workSize * 0.5f, ImGuiCond.FirstUseEver, new float2(0.5f, 0.5f));
        var open = ImGui.Begin("Influenced###influenced-main", ref _visible);
        try
        {
            if (!open)
                return;
            var position = ImGui.GetWindowPos();
            var size = ImGui.GetWindowSize();
            var inView = new float2(
                Math.Clamp(position.X, workPos.X, MathF.Max(workPos.X, workPos.X + workSize.X - size.X)),
                Math.Clamp(position.Y, workPos.Y, MathF.Max(workPos.Y, workPos.Y + workSize.Y - size.Y)));
            if (inView.X != position.X || inView.Y != position.Y)
            {
                ImGui.SetWindowPos(inView);
                position = inView;
            }
            LastRect = new float4(position.X, position.Y, size.X, size.Y);
            _contentBottomY = ImGui.GetCursorScreenPos().Y + ImGui.GetContentRegionAvail().Y;
            SubmodUI.BeginContentArea("##influenced_content");
            if (ImGui.BeginTabBar("##influenced_tabs"))
            {
                DrawTab(WindowTab.Brands, " Brands ##influenced_tab_brands", DrawBrandsTab);
                DrawTab(WindowTab.Vessel, " Vessel ##influenced_tab_vessel", DrawVesselTab);
                DrawTab(WindowTab.Settings, " Settings ##influenced_tab_settings", DrawSettingsTab);
                ImGui.EndTabBar();
            }
            _requestedTab = null;
            SubmodUI.EndContentArea();
        }
        finally
        {
            ImGui.End();
        }
    }

    private void DrawTab(WindowTab tab, string label, Action draw)
    {
        var flags = _requestedTab == tab ? ImGuiTabItemFlags.SetSelected : ImGuiTabItemFlags.None;
        if (!ImGui.BeginTabItem(label, flags))
            return;
        if (_tab != tab)
        {
            _tab = tab;
            OnTabActivated(tab);
        }
        draw();
        DrawError();
        ImGui.EndTabItem();
    }

    private void OnTabActivated(WindowTab tab)
    {
        if (tab == WindowTab.Vessel)
            SelectControlledVessel();
    }

    // ---- shared bits -----------------------------------------------------------------------------

    /// <summary>The selected brand: the remembered one, else the first brand there is (null when there are none).</summary>
    private Brand? SelectedBrand()
    {
        var store = _runtime.Brands;
        return store.Find(_runtime.Settings.CurrentBrand) ?? (store.Brands.Count > 0 ? store.Brands[0] : null);
    }

    /// <summary>Selects <paramref name="name"/> in every tab and remembers it.</summary>
    private void SelectBrand(string name)
    {
        if (string.Equals(_runtime.Settings.CurrentBrand, name, StringComparison.Ordinal))
            return;
        _runtime.Settings.CurrentBrand = name;
        _runtime.SaveSettings();
    }

    /// <summary>The "Brand" row every tab shows: one selection, shared and remembered.</summary>
    private void BrandRow(string id)
    {
        if (!BeginFormTable(id))
            return;
        FormLabel("Brand");
        var brands = _runtime.Brands.Brands;
        var selected = SelectedBrand();
        ImGui.SetNextItemWidth(-1f);
        if (ImGui.BeginCombo($"{id}_combo", selected?.Name ?? "<Select Brand>"))
        {
            if (ImGui.IsWindowAppearing())
            {
                ImGui.SetKeyboardFocusHere();
                _brandFilter.Clear();
            }
            ImGui.SetNextItemWidth(-1f);
            ImGui.InputTextWithHint($"{id}_filter", "filter..."u8, _brandFilter);
            var text = _brandFilter.ToString().Trim();
            for (var i = 0; i < brands.Count; i++)
            {
                var name = brands[i].Name;
                if (text.Length > 0 && !name.Contains(text, StringComparison.OrdinalIgnoreCase))
                    continue;
                var isSelected = ReferenceEquals(brands[i], selected);
                ImGui.PushID(i);
                if (ImGui.Selectable(name, isSelected))
                    SelectBrand(name);
                ImGui.PopID();
                if (isSelected) ImGui.SetItemDefaultFocus();
            }
            ImGui.EndCombo();
        }
        EndFormTable();
    }

    /// <summary>Begins a label + widget table (¼ : ¾); rows start with <see cref="FormLabel"/>.</summary>
    private static bool BeginFormTable(string id)
    {
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new float2(6f, 6f));
        if (ImGui.BeginTable(id, 2, ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.NoPadOuterX))
        {
            ImGui.TableSetupColumn("##lbl", ImGuiTableColumnFlags.WidthStretch, 1f);
            ImGui.TableSetupColumn("##widget", ImGuiTableColumnFlags.WidthStretch, 3f);
            return true;
        }
        ImGui.PopStyleVar();
        return false;
    }

    private static void FormLabel(string label)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.Text(label);
        ImGui.TableNextColumn();
    }

    private static void EndFormTable()
    {
        ImGui.EndTable();
        ImGui.PopStyleVar();
    }

    /// <summary>A row of equal-width buttons filling the line; returns the index clicked, or -1.</summary>
    private static int ButtonRow(string id, ReadOnlySpan<string> labels, int dangerIndex = -1, bool enabled = true,
        int alwaysEnabledIndex = -1)
    {
        var clicked = -1;
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new float2(4f, 4f));
        if (ImGui.BeginTable(id, labels.Length, ImGuiTableFlags.SizingStretchSame | ImGuiTableFlags.NoPadOuterX))
        {
            ImGui.TableNextRow();
            for (var i = 0; i < labels.Length; i++)
            {
                ImGui.TableNextColumn();
                var disabled = !enabled && i != alwaysEnabledIndex;
                if (disabled) ImGui.BeginDisabled();
                var pressed = i == dangerIndex
                    ? DangerButton(labels[i], new float2(-1f, 0f))
                    : ImGui.Button(labels[i], new float2(-1f, 0f));
                if (disabled) ImGui.EndDisabled();
                UiPoints[labels[i].Replace(" ", "").Replace(".", "")] =
                    (ImGui.GetItemRectMin() + ImGui.GetItemRectMax()) * 0.5f - ImGui.GetMainViewport().Pos;
                if (pressed)
                    clicked = i;
            }
            ImGui.EndTable();
        }
        ImGui.PopStyleVar();
        return clicked;
    }

    private static bool DangerButton(string label, float2 size)
    {
        ImGui.PushStyleColor(ImGuiCol.Button, ImGui.GetColorU32(KSAColor.Xkcd.Scarlet));
        ImGui.PushStyleColor(ImGuiCol.Text, ImGui.GetColorU32(KSAColor.Xkcd.PaleGrey));
        var clicked = ImGui.Button(label, size);
        ImGui.PopStyleColor();
        ImGui.PopStyleColor();
        return clicked;
    }

    /// <summary>Height left for a pane that fills the window, keeping room for an error line under it.</summary>
    private float RemainingHeight(float minimum)
    {
        var reserve = SubmodUI.ContentPaddingY + SubmodUI.ContentExtraBottomPaddingY + ImGui.GetStyle().ItemSpacing.Y * 2
                      + (HasError ? ImGui.GetTextLineHeightWithSpacing() * 2 : 0f);
        return Math.Max(minimum, _contentBottomY - ImGui.GetCursorScreenPos().Y - reserve);
    }

    private bool HasError => (_statusIsError && _status.Length > 0) || _runtime.Layer.LastError.Length > 0;

    private void DrawError()
    {
        var message = _statusIsError && _status.Length > 0 ? _status : _runtime.Layer.LastError;
        if (string.IsNullOrEmpty(message))
            return;
        ImGui.Spacing();
        ImGui.PushTextWrapPos(0f);
        ImGui.TextColored(ErrorColor, message);
        ImGui.PopTextWrapPos();
    }
}
