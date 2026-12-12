using System;
using System.Collections.Generic;
using Brutal.ImGuiApi;
using KSA;
using MeowSci.Ui;

namespace MeowSci.KsaAbstractions;

/// <summary>
/// Picks the part something is attached to: a vessel, one of its parts, and (when asked for) one of that part's
/// sub-parts, as filterable rows. The choice is kept by object, and dropped when the vessel or part is gone.
/// </summary>
internal sealed class AnchorPicker
{
    private readonly ConsoleFilterCombo _vehicles, _parts;
    private readonly ConsoleFilterCombo? _subParts;
    private readonly List<Part> _partList = new(), _subPartList = new();

    public AnchorPicker(string id, bool subParts)
    {
        _vehicles = new ConsoleFilterCombo(id + "-vessel");
        _parts = new ConsoleFilterCombo(id + "-part");
        if (subParts) _subParts = new ConsoleFilterCombo(id + "-subpart");
    }

    public Vehicle? Vehicle { get; private set; }
    public Part? TopPart { get; private set; }
    public Part? SubPart { get; private set; }

    /// <summary>The picked sub-part, else the picked part.</summary>
    public Part? Anchor => SubPart ?? TopPart;

    public static string LabelOf(Part part) => part.Id == part.Template.Id ? part.Id : $"{part.Template.Id}  [{part.Id}]";

    public void Clear() => (Vehicle, TopPart, SubPart) = (null, null, null);

    public void Render(string vehicleLabel = "Vessel", string partLabel = "Part", string? vehicleTip = null, string? partTip = null)
    {
        Refresh();
        if (_vehicles.VehicleRow(vehicleLabel, Vehicle?.Id, out var vehicle, tip: vehicleTip) && !ReferenceEquals(vehicle, Vehicle))
        {
            (Vehicle, TopPart, SubPart) = (vehicle, null, null);
            Refresh();
        }

        ImGui.BeginDisabled(_partList.Count == 0);
        if (_parts.Row(partLabel, _partList, LabelOf, TopPart == null ? -1 : _partList.IndexOf(TopPart), out int part,
                Vehicle == null ? "Select a vessel first" : "Select a part...", tip: partTip) && !ReferenceEquals(_partList[part], TopPart))
        {
            (TopPart, SubPart) = (_partList[part], null);
            Refresh();
        }
        ImGui.EndDisabled();

        if (_subParts == null) return;
        ImGui.BeginDisabled(_subPartList.Count == 0);
        if (_subParts.Row("Sub-part", _subPartList, LabelOf, SubPart == null ? -1 : _subPartList.IndexOf(SubPart), out int sub,
                none: "The part itself"))
            SubPart = sub < 0 ? null : _subPartList[sub];
        ImGui.EndDisabled();
    }

    private void Refresh()
    {
        _partList.Clear();
        _subPartList.Clear();
        if (Vehicle != null && !VehicleProvider.GetAllVehicles().Contains(Vehicle)) Clear();
        if (Vehicle == null) return;
        foreach (var part in Vehicle.Parts.Parts) _partList.Add(part);
        if (TopPart != null && !_partList.Contains(TopPart)) (TopPart, SubPart) = (null, null);
        if (TopPart == null) return;
        foreach (var part in TopPart.SubParts) _subPartList.Add(part);
        if (SubPart != null && !_subPartList.Contains(SubPart)) SubPart = null;
    }
}
