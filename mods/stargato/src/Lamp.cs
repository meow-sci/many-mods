using Brutal.ImGuiApi;
using Brutal.Numerics;

namespace Stargato;

internal readonly struct Lamp
{
    internal readonly string Name;
    private readonly int Rgb;
    internal readonly float3 Linear;
    internal readonly ImColor8 Label;

    internal static Lamp For(int channel) => ChannelColors.Palette[channel];
    internal static string Rim(bool first) => first ? "Solid" : "Dashed";

    internal ImColor8 Tint(byte alpha = 255) => new((byte)(Rgb >> 16), (byte)(Rgb >> 8), (byte)Rgb, alpha);

    // Decode the fixed palette once for both the HDR passes and HUD.
    internal Lamp(string name, int rgb)
    {
        Name = name;
        Rgb = rgb;
        Linear = new(Decode(rgb >> 16), Decode(rgb >> 8), Decode(rgb));
        float y = .2126f * Linear.X + .7152f * Linear.Y + .0722f * Linear.Z;
        float lift = Math.Clamp((.42f - y) * 1.3f, 0, .48f);
        byte Brighten(byte channel) => (byte)(channel + (255 - channel) * lift);
        Label = new(Brighten((byte)(rgb >> 16)), Brighten((byte)(rgb >> 8)), Brighten((byte)rgb), 255);
    }

    private static float Decode(int component)
    {
        float s = (component & 255) / 255f;
        return s <= .04045f ? s / 12.92f : MathF.Pow((s + .055f) / 1.055f, 2.4f);
    }
}
