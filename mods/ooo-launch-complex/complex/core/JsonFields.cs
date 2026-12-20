using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Text.Json;

namespace MeowSci.OutOfOptions.LaunchComplex.Complex.Core;

/// <summary>
/// Reads one JSON object of a site file and throws <see cref="SiteDataException"/> with the path of the first bad
/// value. Load time only; allocates freely.
/// </summary>
internal readonly struct JsonFields
{
    private readonly JsonElement _element;
    private readonly string _file;

    private JsonFields(string file, string path, JsonElement element)
    {
        _file = file;
        Path = path;
        _element = element;
    }

    public string Path { get; }

    /// <summary>Parses a whole file; its root must be an object.</summary>
    public static JsonFields Root(string file, string json, out JsonDocument document)
    {
        try
        {
            document = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
        }
        catch (JsonException ex)
        {
            throw new SiteDataException(file, "", "not valid JSON: " + ex.Message);
        }
        if (document.RootElement.ValueKind != JsonValueKind.Object)
            throw new SiteDataException(file, "", "the file must hold one JSON object");
        return new JsonFields(file, "", document.RootElement);
    }

    public SiteDataException Bad(string name, string problem) => new(_file, Child(name), problem);

    public SiteDataException Bad(string problem) => new(_file, Path, problem);

    public bool Has(string name) => _element.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null;

    public JsonFields Object(string name)
    {
        var value = Get(name);
        if (value.ValueKind != JsonValueKind.Object) throw Bad(name, "expected an object, got " + Describe(value));
        return new JsonFields(_file, Child(name), value);
    }

    /// <summary>Each property of an object: (name, its fields).</summary>
    public IEnumerable<(string Name, JsonFields Fields)> Properties(string name)
    {
        var parent = Object(name);
        var list = new List<(string, JsonFields)>();
        foreach (var property in parent._element.EnumerateObject())
        {
            if (property.Value.ValueKind != JsonValueKind.Object)
                throw parent.Bad(property.Name, "expected an object, got " + Describe(property.Value));
            list.Add((property.Name, new JsonFields(_file, parent.Child(property.Name), property.Value)));
        }
        return list;
    }

    /// <summary>The objects of an array; an absent array is empty when <paramref name="optional"/>.</summary>
    public List<JsonFields> Objects(string name, bool optional = false)
    {
        var list = new List<JsonFields>();
        if (optional && !Has(name)) return list;
        var array = Array(name);
        int i = 0;
        foreach (var item in array.EnumerateArray())
        {
            string path = $"{Child(name)}[{i++}]";
            if (item.ValueKind != JsonValueKind.Object) throw new SiteDataException(_file, path, "expected an object, got " + Describe(item));
            list.Add(new JsonFields(_file, path, item));
        }
        return list;
    }

    public double Number(string name) => Number(name, Get(name), Child(name));

    public double Number(string name, double fallback) => Has(name) ? Number(name) : fallback;

    public double Positive(string name)
    {
        double value = Number(name);
        if (!(value > 0)) throw Bad(name, $"must be above 0, got {Format(value)}");
        return value;
    }

    public double Positive(string name, double fallback) => Has(name) ? Positive(name) : fallback;

    public double NotNegative(string name)
    {
        double value = Number(name);
        if (value < 0) throw Bad(name, $"must be 0 or more, got {Format(value)}");
        return value;
    }

    public double Between(string name, double low, double high)
    {
        double value = Number(name);
        if (value < low || value > high) throw Bad(name, $"must be from {Format(low)} to {Format(high)}, got {Format(value)}");
        return value;
    }

    public int Integer(string name, int low, int high)
    {
        double value = Number(name);
        if (value != Math.Floor(value) || value < low || value > high)
            throw Bad(name, $"must be a whole number from {low} to {high}, got {Format(value)}");
        return (int)value;
    }

    public string Text(string name)
    {
        var value = Get(name);
        if (value.ValueKind != JsonValueKind.String || string.IsNullOrWhiteSpace(value.GetString()))
            throw Bad(name, "expected a text, got " + Describe(value));
        return value.GetString()!;
    }

    public string? OptionalText(string name) => Has(name) ? Text(name) : null;

    public bool Flag(string name, bool fallback)
    {
        if (!Has(name)) return fallback;
        var value = Get(name);
        return value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => throw Bad(name, "expected true or false, got " + Describe(value)),
        };
    }

    /// <summary>Exactly <paramref name="count"/> finite numbers.</summary>
    public double[] Numbers(string name, int count)
    {
        double[] values = Numbers(name);
        if (values.Length != count) throw Bad(name, $"expected {count} numbers, got {values.Length}");
        return values;
    }

    /// <summary>Any number of finite numbers.</summary>
    public double[] Numbers(string name)
    {
        var array = Array(name);
        var values = new double[array.GetArrayLength()];
        int i = 0;
        foreach (var item in array.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Number || !double.IsFinite(item.GetDouble()))
                throw Bad(name, $"item {i} is {Describe(item)}, expected a number");
            values[i++] = item.GetDouble();
        }
        return values;
    }

    public SitePoint Point(string name)
    {
        double[] xy = Numbers(name, 2);
        return new SitePoint(xy[0], xy[1]);
    }

    public Vector3 Vector(string name)
    {
        double[] xyz = Numbers(name, 3);
        return new Vector3((float)xyz[0], (float)xyz[1], (float)xyz[2]);
    }

    /// <summary>An array of points [[x, y], ...]; the path of a bad one is the point's.</summary>
    public SitePoint[] Points(string name)
    {
        var array = Array(name);
        var points = new SitePoint[array.GetArrayLength()];
        int i = 0;
        foreach (var item in array.EnumerateArray())
        {
            string path = $"{Child(name)}[{i}]";
            if (item.ValueKind != JsonValueKind.Array || item.GetArrayLength() != 2)
                throw new SiteDataException(_file, path, "expected a point [x, y], got " + Describe(item));
            var x = item[0];
            var y = item[1];
            if (x.ValueKind != JsonValueKind.Number || y.ValueKind != JsonValueKind.Number || !double.IsFinite(x.GetDouble()) || !double.IsFinite(y.GetDouble()))
                throw new SiteDataException(_file, path, "expected a point of two numbers, got " + Describe(item));
            points[i++] = new SitePoint(x.GetDouble(), y.GetDouble());
        }
        return points;
    }

    public JsonElement Array(string name)
    {
        var value = Get(name);
        if (value.ValueKind != JsonValueKind.Array) throw Bad(name, "expected an array, got " + Describe(value));
        return value;
    }

    /// <summary>The raw value, for fields that take more than one form.</summary>
    public JsonElement Get(string name)
    {
        if (!_element.TryGetProperty(name, out var value) || value.ValueKind == JsonValueKind.Null) throw Bad(name, "missing");
        return value;
    }

    private double Number(string name, JsonElement value, string path)
    {
        if (value.ValueKind != JsonValueKind.Number) throw new SiteDataException(_file, path, "expected a number, got " + Describe(value));
        double number = value.GetDouble();
        if (!double.IsFinite(number)) throw new SiteDataException(_file, path, "expected a finite number");
        return number;
    }

    private string Child(string name) => Path.Length == 0 ? name : Path + "." + name;

    public static string Format(double value) => value.ToString("0.###", CultureInfo.InvariantCulture);

    public static string Describe(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => $"\"{value.GetString()}\"",
        JsonValueKind.Array => $"an array of {value.GetArrayLength()}",
        JsonValueKind.Object => "an object",
        JsonValueKind.True or JsonValueKind.False => value.GetRawText(),
        JsonValueKind.Number => value.GetRawText(),
        _ => "nothing",
    };
}
