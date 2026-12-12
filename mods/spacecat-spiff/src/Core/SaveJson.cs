using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;

namespace MeowSci.SpacecatSpiff;

/// <summary>JSON for the mode record stored with a kitten's anchors (this mod's own copy; mods share no code).
/// Only use with explicit DTOs. Brutal numeric vectors keep only their scalar axes; non-finite numbers are refused.</summary>
internal static class SaveJson
{
    public static readonly JsonSerializerOptions Options = CreateOptions();

    private static JsonSerializerOptions CreateOptions()
    {
        var resolver = new DefaultJsonTypeInfoResolver();
        resolver.Modifiers.Add(info =>
        {
            if (info.Type.Namespace != "Brutal.Numerics" || info.Kind != JsonTypeInfoKind.Object) return;
            // Brutal vectors expose writable swizzles (XY/XYZ/etc.) that recurse; allow only scalar axes.
            for (int i = info.Properties.Count - 1; i >= 0; i--)
            {
                var property = info.Properties[i];
                if (property.Name is not ("X" or "Y" or "Z" or "W") || !property.PropertyType.IsPrimitive)
                    info.Properties.RemoveAt(i);
            }
            if (info.Properties.Count == 0)
                throw new NotSupportedException($"Numeric type {info.Type.Name} needs an explicit save representation.");
        });
        return new()
        {
            IncludeFields = true,
            IgnoreReadOnlyProperties = true,
            MaxDepth = 64,
            NumberHandling = JsonNumberHandling.Strict,
            PropertyNameCaseInsensitive = false,
            TypeInfoResolver = resolver,
            Converters = { new FiniteSingleConverter(), new FiniteDoubleConverter() }
        };
    }

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, Options);
    public static T Deserialize<T>(string json) => JsonSerializer.Deserialize<T>(json, Options)
        ?? throw new InvalidOperationException($"Missing {typeof(T).Name} state.");
    public static JsonElement ToElement<T>(T value) => JsonSerializer.SerializeToElement(value, Options);
    public static T FromElement<T>(JsonElement value) => value.Deserialize<T>(Options)
        ?? throw new InvalidOperationException($"Missing {typeof(T).Name} state.");

    // Strict JSON syntax still permits exponents larger than IEEE-754 can represent.
    private sealed class FiniteSingleConverter : JsonConverter<float>
    {
        public override float Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            float value = reader.GetSingle();
            if (!float.IsFinite(value)) throw new JsonException("Saved number exceeds the finite float range.");
            return value;
        }
        public override void Write(Utf8JsonWriter writer, float value, JsonSerializerOptions options) => writer.WriteNumberValue(value);
    }

    private sealed class FiniteDoubleConverter : JsonConverter<double>
    {
        public override double Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            double value = reader.GetDouble();
            if (!double.IsFinite(value)) throw new JsonException("Saved number exceeds the finite double range.");
            return value;
        }
        public override void Write(Utf8JsonWriter writer, double value, JsonSerializerOptions options) => writer.WriteNumberValue(value);
    }
}
