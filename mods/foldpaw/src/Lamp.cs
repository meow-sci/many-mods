using Brutal.ImGuiApi;
using Brutal.Numerics;

namespace Foldpaw;

internal readonly record struct Lamp(string Name, int Rgb)
{
    internal static Lamp For(int channel, bool first)
    {
        var colors = ChannelColors.Pairs[channel];
        return first ? colors.First : colors.Second;
    }

    internal ImColor8 Tint(byte alpha = 255) => new((byte)(Rgb >> 16), (byte)(Rgb >> 8), (byte)Rgb, alpha);

    // Lift dark lettering against the translucent HUD. Swatches retain the original hue.
    internal ImColor8 Label
    {
        get
        {
            var v = Linear;
            float y = .2126f * v.X + .7152f * v.Y + .0722f * v.Z;
            float lift = Math.Clamp((.42f - y) * 1.3f, 0, .48f);
            byte Brighten(byte channel) => (byte)(channel + (255 - channel) * lift);
            return new(Brighten((byte)(Rgb >> 16)), Brighten((byte)(Rgb >> 8)), Brighten((byte)Rgb), 255);
        }
    }

    // The mist pass writes to KSA's linear HDR target.
    internal float3 Linear => new(Decode(Rgb >> 16), Decode(Rgb >> 8), Decode(Rgb));

    private static float Decode(int component)
    {
        float s = (component & 255) / 255f;
        return s <= .04045f ? s / 12.92f : MathF.Pow((s + .055f) / 1.055f, 2.4f);
    }
}
