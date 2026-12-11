using System;
using System.Buffers;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Brutal.Numerics;

namespace MeowSci.Influenced.Game;

/// <summary>
/// <c>influenced.json</c>: the logos stored with a game save (every logo on its vessels, by vessel id and part
/// address) or with a saved design (the craft's logos, addressed from its root). Images are stored by brand and
/// file name, never by path, so a save or a shared craft folder works on another machine that has the brand.
/// </summary>
internal static class PlacedLogoFile
{
    /// <summary>The file's name, in a game save's folder and in a design's.</summary>
    public const string FileName = "influenced.json";

    /// <summary>The file's layout; a file of another version is ignored.</summary>
    public const int Version = 1;

    private sealed class Document
    {
        public int Version { get; set; }
        public List<Entry>? Logos { get; set; }
    }

    private sealed class Entry
    {
        public string Brand { get; set; } = "";
        public string LogoFile { get; set; } = "";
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

        /// <summary>Present only on a logo laid round the hull: a point on the cylinder's axis and its direction.</summary>
        public double[]? WrapCentre { get; set; }
        public double[]? WrapAxis { get; set; }
        public double Alpha { get; set; } = 1;
        public bool Auto { get; set; }
        public bool Animate { get; set; } = true;
        public double AnimationSpeed { get; set; } = 1;
    }

    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    /// <summary>
    /// The logos in <c>influenced.json</c> in <paramref name="folder"/>; none when the file is missing, unreadable or
    /// of another version. <paramref name="imagePath"/> turns a brand and file name into the image's path.
    /// </summary>
    public static List<PlacedLogo> Load(string folder, Func<string, string, string> imagePath)
    {
        var logos = new List<PlacedLogo>();
        var path = Path.Combine(folder, FileName);
        try
        {
            if (!File.Exists(path))
                return logos;
            var document = JsonSerializer.Deserialize<Document>(File.ReadAllText(path), Options);
            if (document?.Version != Version)
            {
                Console.WriteLine($"influenced: {path} has version {document?.Version}, not {Version}; ignored");
                return logos;
            }
            foreach (var e in document.Logos ?? new List<Entry>())
            {
                if (e == null || string.IsNullOrEmpty(e.VehicleId) || string.IsNullOrEmpty(e.Brand)
                    || string.IsNullOrEmpty(e.LogoFile)
                    || !(e.Width > 0) || !(e.Height > 0) || !(e.Depth > 0)
                    || !TryVector(e.Position, out var position) || !TryVector(e.Normal, out var normal)
                    || !TryVector(e.Up, out var up))
                    continue;
                logos.Add(new PlacedLogo
                {
                    Brand = e.Brand, LogoFile = e.LogoFile, ImagePath = imagePath(e.Brand, e.LogoFile),
                    VehicleId = e.VehicleId, TreePath = e.TreePath ?? Array.Empty<int>(),
                    SubPartPath = e.SubPartPath ?? Array.Empty<int>(), PartTemplateId = e.PartTemplateId ?? "",
                    Position = position, Normal = normal, Up = up, RollDeg = e.RollDeg, FlipX = e.FlipX,
                    FlipY = e.FlipY, Width = e.Width, Height = e.Height, Depth = e.Depth,
                    Alpha = Math.Clamp(e.Alpha, 0, 1), Auto = e.Auto, Animate = e.Animate,
                    AnimationSpeed = PlacedLogo.ClampSpeed(e.AnimationSpeed),
                    Wrapped = TryVector(e.WrapCentre, out var wrapCentre) & TryVector(e.WrapAxis, out var wrapAxis),
                    WrapCentre = wrapCentre, WrapAxis = wrapAxis,
                });
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            Console.WriteLine($"influenced: {path} unreadable, no logos read from it: {ex.Message}");
        }
        return logos;
    }

    // Saving reuses one buffer and one writer: a save (after every change, debounced) writes the JSON straight
    // into them and then to disk, without building entry objects or a string first. Game thread only.
    private static readonly ArrayBufferWriter<byte> SaveBuffer = new(16 * 1024);
    private static Utf8JsonWriter? _saveWriter;

    /// <summary>
    /// Writes <paramref name="logos"/> (the JSON <see cref="Load"/> reads) as <c>influenced.json</c> in
    /// <paramref name="folder"/>: to a temporary file first, then moved over the old one.
    /// </summary>
    public static void Save(string folder, IReadOnlyList<PlacedLogo> logos)
    {
        SaveBuffer.ResetWrittenCount();
        var json = _saveWriter ??= new Utf8JsonWriter(SaveBuffer, new JsonWriterOptions { Indented = true });
        json.Reset(SaveBuffer);
        json.WriteStartObject();
        json.WriteNumber(nameof(Document.Version), Version);
        json.WriteStartArray(nameof(Document.Logos));
        for (var i = 0; i < logos.Count; i++)
        {
            var l = logos[i];
            json.WriteStartObject();
            json.WriteString(nameof(Entry.Brand), l.Brand);
            json.WriteString(nameof(Entry.LogoFile), l.LogoFile);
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
            if (l.Wrapped)
            {
                WriteVector(json, nameof(Entry.WrapCentre), l.WrapCentre);
                WriteVector(json, nameof(Entry.WrapAxis), l.WrapAxis);
            }
            json.WriteNumber(nameof(Entry.Alpha), l.Alpha);
            json.WriteBoolean(nameof(Entry.Auto), l.Auto);
            json.WriteBoolean(nameof(Entry.Animate), l.Animate);
            json.WriteNumber(nameof(Entry.AnimationSpeed), l.AnimationSpeed);
            json.WriteEndObject();
        }
        json.WriteEndArray();
        json.WriteEndObject();
        json.Flush();

        Directory.CreateDirectory(folder);
        var path = Path.Combine(folder, FileName);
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
