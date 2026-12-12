using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using Brutal.Numerics;
using KSA;

namespace MeowSci.SpacecatSpiff;

/// <summary>Bounded v1 anchor payload, carried in <see cref="SpiffAnchorModule.SaveData.Payload"/>.</summary>
internal sealed class SpiffConnectorData
{
    internal const string Marker = "spacecat-spiff:v1:";
    public string OriginalId { get; set; } = "";
    public int StockConnectorCount { get; set; }
    public List<AnchorData> Anchors { get; set; } = new();

    /// <summary>The saved mode record next to the payload (not part of the payload JSON).</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string Mode { get; set; } = "";

    public sealed class AnchorData
    {
        public string Name { get; set; } = "";
        public double[] Position { get; set; } = Array.Empty<double>();
        public double[] Direction { get; set; } = Array.Empty<double>();
        public double Radius { get; set; }
    }

    internal static string Capture(Part part)
    {
        var owned = SpiffConnectors.GetOwned(part);
        int stockCount = part.Connectors.Length - owned.Count;
        // Connector references serialize by index. Preserve the stock prefix and owned suffix exactly.
        if (stockCount != part.Template.Connectors.Count ||
            part.Connectors.Take(stockCount).Any(SpiffConnectors.IsOwned) ||
            part.Connectors.Skip(stockCount).Any(c => !SpiffConnectors.IsOwned(c)))
            throw new InvalidOperationException("Spacecat Spiff connector ordering changed; saving this kitten would lose attachment references.");
        var data = new SpiffConnectorData { OriginalId = part.Id, StockConnectorCount = stockCount };
        foreach (var connector in owned)
        {
            double3 direction = double3.UnitX.Transform(connector.Asmb2ParentAsmb);
            SpiffConnectors.Validate(connector.PositionParentAsmb, direction, connector.Scale.Y);
            data.Anchors.Add(new AnchorData
            {
                Name = connector.Id,
                Position = ToArray(connector.PositionParentAsmb),
                Direction = ToArray(direction),
                Radius = connector.Scale.Y,
            });
        }
        string marker = Marker + Convert.ToBase64String(JsonSerializer.SerializeToUtf8Bytes(data));
        _ = Decode(marker, part.Template); // Refuse to write anything the loader would reject.
        return marker;
    }

    internal static SpiffConnectorData Decode(string? id, PartTemplate template)
    {
        try
        {
            if (id == null || !id.StartsWith(Marker, StringComparison.Ordinal))
                throw new InvalidDataException("Unknown Spacecat Spiff anchor format.");
            if (id.Length > 32000 || template.Id != SpiffConnectors.BackpackTemplateId)
                throw new InvalidDataException("Spacecat Spiff anchor data is invalid for this part.");
            var data = JsonSerializer.Deserialize<SpiffConnectorData>(Convert.FromBase64String(id[Marker.Length..]))
                ?? throw new InvalidDataException("Empty Spacecat Spiff anchor data.");
            if (data.OriginalId == null || data.OriginalId.Length > 1024 ||
                data.StockConnectorCount != template.Connectors.Count || data.Anchors == null ||
                data.Anchors.Count == 0 || data.Anchors.Count > SpiffConnectors.MaximumAnchors)
                throw new InvalidDataException("Spacecat Spiff anchor data or the stock connector layout has changed.");
            foreach (var anchor in data.Anchors)
            {
                if (anchor == null || string.IsNullOrWhiteSpace(anchor.Name) || anchor.Name.Length > 80)
                    throw new InvalidDataException("Invalid Spacecat Spiff anchor name.");
                SpiffConnectors.Validate(ToVector(anchor.Position), ToVector(anchor.Direction), anchor.Radius);
            }
            return data;
        }
        catch (Exception ex) when (ex is ArgumentException or JsonException or FormatException or InvalidDataException)
        {
            // Never continue to stock connector-index regeneration after a damaged marked save.
            throw new InvalidDataException("Cannot load this Spacecat Spiff kitten: its saved anchors are invalid. " + ex.Message, ex);
        }
    }

    internal void Restore(Part part)
    {
        foreach (var anchor in Anchors)
            SpiffConnectors.Add(part, anchor.Name, ToVector(anchor.Position), ToVector(anchor.Direction), anchor.Radius);
    }

    private static double[] ToArray(double3 v) => new[] { v.X, v.Y, v.Z };

    private static double3 ToVector(double[]? values)
    {
        if (values == null || values.Length != 3) throw new InvalidDataException("An anchor vector must contain three coordinates.");
        return new double3(values[0], values[1], values[2]);
    }
}
