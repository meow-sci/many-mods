using System.Text.Json;

namespace MeowSci.OutOfOptions.Rovers;

/// <summary>One part's numbers as a JSON object, written on its own so a bad number refuses that part only. Game-free.</summary>
internal static class PartJson
{
    /// <summary>The object <paramref name="write"/> fills, or null when a number is not finite (INF, NaN: JSON has none).</summary>
    public static byte[]? One(Action<Utf8JsonWriter> write)
    {
        try
        {
            using var buffer = new MemoryStream();
            using (var w = new Utf8JsonWriter(buffer))
            {
                w.WriteStartObject();
                write(w);
                w.WriteEndObject();
            }
            return buffer.ToArray();
        }
        catch (ArgumentException) { return null; }
    }
}
