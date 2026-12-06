using KSA;
using purrTTY.Display.Rendering;
using purrTTY.Logging;
using Render;
using TerminalKit.Brutal;

namespace purrTTY.GameMod.InWorld.Display;

/// <summary>
///     Keeps TerminalKit's scene output LUT matched to KSA's current tone mapping, so in-world panels
///     show their theme's colours as the 2D terminal window does: the panel writes, per channel, the
///     scene value that KSA's exposure and tone mapper (or its HDR path) turn back into the authored
///     colour. Read from <c>Program.TonemapData</c> and <c>HdrOutput</c> each frame before the panels
///     draw; the LUT is rebuilt only when a setting changed. Render thread only.
///     <para>
///         One LUT serves every viewport. In HDR, secondary viewports composite in SDR, so a panel seen
///         there is slightly off; the main view is exact.
///     </para>
/// </summary>
internal static class KsaSceneOutput
{
    private static readonly float[] s_lut = new float[SceneToneCurve.DefaultLutSize];
    private static SceneToneSettings? s_applied;
    private static TerminalGpuResources? s_appliedTo;
    private static bool s_failed;

    /// <summary>Brings the renderer's scene output LUT up to date with KSA's tone mapping.</summary>
    public static void Update(TerminalGridRenderer renderer)
    {
        if (s_failed)
        {
            return;
        }

        try
        {
            var settings = Read();
            if (s_applied is { } applied && applied == settings && ReferenceEquals(s_appliedTo, renderer.Resources))
            {
                return;
            }

            SceneToneCurve.BuildInverseLut(in settings, s_lut);
            renderer.Resources.SetSceneOutputLut(s_lut);
            s_applied = settings;
            s_appliedTo = renderer.Resources;
        }
        catch (Exception ex)
        {
            // Never break the panels over this: without a LUT they fall back to a linear brightness.
            s_failed = true;
            ModLog.Log.Error($"purrTTY in-world: could not follow KSA's tone mapping, panel colours will be off ({ex.Message})");
        }
    }

    /// <summary>Forgets the applied settings (mod reload).</summary>
    public static void Reset()
    {
        s_applied = null;
        s_appliedTo = null;
        s_failed = false;
    }

    private static SceneToneSettings Read()
    {
        CompositeData data = Program.TonemapData;
        var hable = data.HableToneMapUniforms;
        var segments = hable.Segments;
        return new SceneToneSettings
        {
            Tonemapper = (int)data.TonemapperIndex,
            Exposure = data.TonemapExposure,
            Gamma = data.TonemapGamma,
            Hdr = HdrOutput.Active,
            ScenePaperWhiteNits = HdrOutput.ScenePaperWhiteNits,
            UiBrightnessNits = HdrOutput.UiBrightnessNits,
            PeakNits = HdrOutput.PeakNits,
            Hable0 = Segment(segments[0]),
            Hable1 = Segment(segments[1]),
            Hable2 = Segment(segments[2]),
            HableInvW = hable.InvW,
            HableX0 = hable.X0,
            HableX1 = hable.X1,
        };
    }

    private static HableSegment Segment(in KSA.Rendering.PostProcessing.HableFilmicToneCurve.HableSegmentUniform s)
        => new(s.OffsetX, s.OffsetY, s.ScaleX, s.ScaleY, s.LnA, s.B);
}
