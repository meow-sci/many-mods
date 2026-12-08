using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Brutal.Numerics;

namespace MeowSci.Influenced.Game;

/// <summary>
/// placed-logos.json: every logo stuck on a vessel, keyed by vessel id and part address, so branding
/// survives restarts and reloads. A logo whose vessel is not in the loaded world simply stays dormant
/// until it is. Not per save slot: two saves with a vessel of the same id share its logos.
/// </summary>
internal static class PlacedLogoFile
{
    private sealed class Entry
    {
        public string Brand { get; set; } = "";
        public string LogoFile { get; set; } = "";
        public string ImagePath { get; set; } = "";
        public string VehicleId { get; set; } = "";
        public int[] TreePath { get; set; } = Array.Empty<int>();
        public int[] SubPartPath { get; set; } = Array.Empty<int>();
        public string PartTemplateId { get; set; } = "";
        public double[] Position { get; set; } = new double[3];
        public double[] Normal { get; set; } = new double[3];
        public double[] Up { get; set; } = new double[3];
        public double RollDeg { get; set; }
        public bool FlipX { get; set; }
        public bool FlipY { get; set; }
        public double Width { get; set; }
        public double Height { get; set; }
        public double Depth { get; set; }
        public double Alpha { get; set; } = 1;
        public bool Auto { get; set; }
    }

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static List<PlacedLogo> Load(string path)
    {
        var logos = new List<PlacedLogo>();
        try
        {
            if (!File.Exists(path))
                return logos;
            var entries = JsonSerializer.Deserialize<List<Entry>>(File.ReadAllText(path), Options);
            foreach (var e in entries ?? new List<Entry>())
            {
                if (e == null || string.IsNullOrEmpty(e.VehicleId) || string.IsNullOrEmpty(e.ImagePath)
                    || !(e.Width > 0) || !(e.Height > 0) || !(e.Depth > 0)
                    || !TryVector(e.Position, out var position) || !TryVector(e.Normal, out var normal)
                    || !TryVector(e.Up, out var up))
                    continue;
                logos.Add(new PlacedLogo
                {
                    Brand = e.Brand ?? "", LogoFile = e.LogoFile ?? "", ImagePath = e.ImagePath,
                    VehicleId = e.VehicleId, TreePath = e.TreePath ?? Array.Empty<int>(),
                    SubPartPath = e.SubPartPath ?? Array.Empty<int>(), PartTemplateId = e.PartTemplateId ?? "",
                    Position = position, Normal = normal, Up = up, RollDeg = e.RollDeg, FlipX = e.FlipX,
                    FlipY = e.FlipY, Width = e.Width, Height = e.Height, Depth = e.Depth,
                    Alpha = Math.Clamp(e.Alpha, 0, 1), Auto = e.Auto,
                });
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Console.WriteLine($"influenced: {path} unreadable, starting without placed logos: {ex.Message}");
        }
        return logos;
    }

    public static void Save(string path, IReadOnlyList<PlacedLogo> logos)
    {
        var entries = new List<Entry>(logos.Count);
        foreach (var l in logos)
            entries.Add(new Entry
            {
                Brand = l.Brand, LogoFile = l.LogoFile, ImagePath = l.ImagePath, VehicleId = l.VehicleId,
                TreePath = l.TreePath, SubPartPath = l.SubPartPath, PartTemplateId = l.PartTemplateId,
                Position = Vector(l.Position), Normal = Vector(l.Normal), Up = Vector(l.Up), RollDeg = l.RollDeg,
                FlipX = l.FlipX, FlipY = l.FlipY, Width = l.Width, Height = l.Height, Depth = l.Depth,
                Alpha = l.Alpha, Auto = l.Auto,
            });
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        File.WriteAllText(temp, JsonSerializer.Serialize(entries, Options));
        File.Move(temp, path, overwrite: true);
    }

    private static double[] Vector(double3 v) => new[] { v.X, v.Y, v.Z };

    private static bool TryVector(double[]? values, out double3 vector)
    {
        vector = default;
        if (values is not { Length: 3 } || !double.IsFinite(values[0]) || !double.IsFinite(values[1])
            || !double.IsFinite(values[2]))
            return false;
        vector = new double3(values[0], values[1], values[2]);
        return true;
    }
}
