using System;
using System.Collections.Generic;
using System.Linq;
using Brutal.ImGuiApi;
using Brutal.Numerics;
using KSA;
using MeowSci.Influenced.Core;
using MeowSci.Influenced.Game;

namespace MeowSci.Influenced.Ui;

/// <summary>The Vessel tab: pick a vessel (the controlled one when the tab opens), brand it now, list its logos.</summary>
internal sealed partial class MainWindow
{
    private readonly ImInputString _vesselFilter = new(64);
    private readonly List<PlacedLogo> _vesselLogos = new();
    private string _vesselId = "";
    private int _level = -1;

    private void SelectControlledVessel()
    {
        if (Program.ControlledVehicle is { } vehicle && !Program.EditorFlag)
            _vesselId = vehicle.Id;
    }

    private static Vehicle? FindVessel(string id)
        => id.Length == 0 ? null : Universe.CurrentSystem?.Get(id) as Vehicle is { IsDisposed: false } v ? v : null;

    private void DrawVesselTab()
    {
        var vehicle = FindVessel(_vesselId);
        if (_level < 0)
            _level = (int)_runtime.Settings.AutoApplyLevel;

        if (BeginFormTable("##influenced_vessel_row"))
        {
            FormLabel("Vessel");
            VesselCombo(vehicle);
            EndFormTable();
        }
        BrandRow("##influenced_vessel_brand_row");
        if (BeginFormTable("##influenced_vessel_amount_row"))
        {
            FormLabel("Amount");
            LevelCombo("##influenced_vessel_amount", ref _level);
            EndFormTable();
        }
        vehicle = FindVessel(_vesselId);

        ImGui.Spacing();
        var brand = SelectedBrand();
        switch (ButtonRow("##influenced_vessel_buttons", [" Apply ", " Remove Auto ", " Remove All "], dangerIndex: 2,
                    enabled: vehicle != null))
        {
            case 0 when brand == null || brand.Logos.Count == 0:
                SetStatus(brand == null ? "Create a brand first." : $"Brand '{brand.Name}' has no logos.", true);
                break;
            case 0:
                var count = _runtime.AutoBrand(vehicle!, brand, (BrandingLevel)_level);
                SetStatus(_runtime.LastAutoBrand, count == 0);
                break;
            case 1:
                SetStatus($"Removed {_runtime.Layer.RemoveFromVehicle(vehicle!.Id, autoOnly: true)} auto logo(s).", false);
                break;
            case 2:
                SetStatus($"Removed {_runtime.Layer.RemoveFromVehicle(vehicle!.Id, autoOnly: false)} logo(s).", false);
                break;
        }

        _vesselLogos.Clear();
        if (vehicle != null)
            foreach (var logo in _runtime.Layer.Logos)
                if (logo.VehicleId == vehicle.Id)
                    _vesselLogos.Add(logo);
        ImGui.Spacing();
        ImGui.SeparatorText($"Logos on Vessel ({_vesselLogos.Count})");
        DrawVesselLogos();
    }

    private void VesselCombo(Vehicle? selected)
    {
        ImGui.SetNextItemWidth(-1f);
        if (!ImGui.BeginCombo("##influenced_vessel", selected?.Id ?? "<Select Vessel>"))
            return;
        if (ImGui.IsWindowAppearing())
        {
            ImGui.SetKeyboardFocusHere();
            _vesselFilter.Clear();
        }
        ImGui.SetNextItemWidth(-1f);
        ImGui.InputTextWithHint("##influenced_vessel_filter", "filter..."u8, _vesselFilter);
        var text = _vesselFilter.ToString().Trim();
        var vessels = Universe.CurrentSystem?.All.UnsafeAsList().OfType<Vehicle>()
            .Where(v => !v.IsDisposed)
            .OrderBy(v => v.Id, StringComparer.OrdinalIgnoreCase)
            .ToList() ?? [];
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
        ImGui.EndCombo();
    }

    private static bool LevelCombo(string id, ref int level)
    {
        var changed = false;
        ImGui.SetNextItemWidth(-1f);
        if (!ImGui.BeginCombo(id, LevelNames[Math.Clamp(level, 0, LevelNames.Length - 1)]))
            return false;
        for (var i = 0; i < LevelNames.Length; i++)
        {
            if (ImGui.Selectable(LevelNames[i], i == level))
            {
                level = i;
                changed = true;
            }
            if (i == level) ImGui.SetItemDefaultFocus();
        }
        ImGui.EndCombo();
        return changed;
    }

    /// <summary>A scrolling table of the vessel's logos, each with a remove button; clipped to the rows in view.</summary>
    private void DrawVesselLogos()
    {
        var height = RemainingHeight(ImGui.GetFrameHeightWithSpacing() * 3f);
        var flags = ImGuiTableFlags.Borders | ImGuiTableFlags.RowBg | ImGuiTableFlags.ScrollY
                    | ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.NoPadOuterX;
        ImGui.PushStyleVar(ImGuiStyleVar.CellPadding, new float2(8f, 4f));
        if (!ImGui.BeginTable("##influenced_vessel_logos", 2, flags, new float2(-1f, height)))
        {
            ImGui.PopStyleVar();
            return;
        }
        var buttonWidth = ImGui.GetFrameHeight();
        ImGui.TableSetupColumn("##logo", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("##remove", ImGuiTableColumnFlags.WidthFixed, buttonWidth);
        PlacedLogo? remove = null;
        ImGuiListClipper clipper = default;
        clipper.Begin(_vesselLogos.Count);
        while (clipper.Step())
        {
            for (var i = clipper.DisplayStart; i < clipper.DisplayEnd; i++)
            {
                var logo = _vesselLogos[i];
                ImGui.TableNextRow();
                ImGui.TableNextColumn();
                ImGui.AlignTextToFramePadding();
                var state = logo.Live ? "" : logo.TextureHandle < 0 ? "  (image missing)" : "  (part gone)";
                ImGui.Text($"{logo.Brand} / {logo.LogoFile}{(logo.Auto ? "  auto" : "")}{state}");
                if (ImGui.IsItemHovered())
                    ImGui.SetTooltip($"{logo.Width:0.0} x {logo.Height:0.0} m");
                ImGui.TableNextColumn();
                ImGui.PushID(logo.Id);
                if (DangerButton("x##remove", new float2(buttonWidth, 0f)))
                    remove = logo;
                ImGui.PopID();
            }
        }
        clipper.End();
        ImGui.EndTable();
        ImGui.PopStyleVar();
        if (remove != null)
            _runtime.Layer.Remove([remove]);
    }
}
