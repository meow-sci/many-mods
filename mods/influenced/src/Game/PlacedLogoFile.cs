using System;
using System.Buffers;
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

    // Saving reuses one buffer and one writer: a save (after every change, debounced) writes the JSON straight
    // into them and then to disk, without building entry objects or a string first. Game thread only.
    private static readonly ArrayBufferWriter<byte> SaveBuffer = new(16 * 1024);
    private static Utf8JsonWriter? _saveWriter;

    /// <summary>Writes every logo (the same JSON <see cref="Load"/> reads) to a temporary file, then moves it over <paramref name="path"/>.</summary>
    public static void Save(string path, IReadOnlyList<PlacedLogo> logos)
    {
        SaveBuffer.ResetWrittenCount();
        var json = _saveWriter ??= new Utf8JsonWriter(SaveBuffer, new JsonWriterOptions { Indented = true });
        json.Reset(SaveBuffer);
        json.WriteStartArray();
        for (var i = 0; i < logos.Count; i++)
        {
            var l = logos[i];
            json.WriteStartObject();
            json.WriteString(nameof(Entry.Brand), l.Brand);
            json.WriteString(nameof(Entry.LogoFile), l.LogoFile);
            json.WriteString(nameof(Entry.ImagePath), l.ImagePath);
            json.WriteString(nameof(Entry.VehicleId), l.VehicleId);
            WriteInts(json, nameof(Entry.TreePath), l.TreePath);
            WriteInts(json, nameof(Entry.SubPartPath), l.SubPartPath);
            json.WriteString(nameof(Entry.PartTemplateId), l.PartTemplateId);
            WriteVector(json, nameof(Entry.Position), l.Position);
            WriteVector(json, nameof(Entry.Normal), l.Normal);
            WriteVector(json, nameof(Entry.Up), l.Up);
            json.WriteNumber(nameof(Entry.RollDeg), l.RollDeg);
            json.WriteBoolean(nameof(Entry.FlipX), l.FlipX);
            json.WriteBoolean(nameof(Entry.FlipY), l.FlipY);
            json.WriteNumber(nameof(Entry.Width), l.Width);
            json.WriteNumber(nameof(Entry.Height), l.Height);
            json.WriteNumber(nameof(Entry.Depth), l.Depth);
            json.WriteNumber(nameof(Entry.Alpha), l.Alpha);
            json.WriteBoolean(nameof(Entry.Auto), l.Auto);
            json.WriteEndObject();
        }
        json.WriteEndArray();
        json.Flush();

        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var temp = path + ".tmp";
        using (var file = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None, bufferSize: 1))
            file.Write(SaveBuffer.WrittenSpan);
        File.Move(temp, path, overwrite: true);
    }

    private static void WriteInts(Utf8JsonWriter json, string name, int[] values)
    {
        json.WriteStartArray(name);
        foreach (var value in values)
            json.WriteNumberValue(value);
        json.WriteEndArray();
    }

    private static void WriteVector(Utf8JsonWriter json, string name, double3 v)
    {
        json.WriteStartArray(name);
        json.WriteNumberValue(v.X);
        json.WriteNumberValue(v.Y);
        json.WriteNumberValue(v.Z);
        json.WriteEndArray();
    }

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
