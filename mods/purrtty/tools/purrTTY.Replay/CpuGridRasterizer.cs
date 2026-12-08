using TerminalKit.Model;
using TerminalKit.Text;
using TerminalKit.Text.Grid;

namespace PurrTTY.Replay;

/// <summary>
/// Draws a screen-surface <see cref="GridGeometry"/> on the CPU, quad by quad in the order the GPU draws
/// them: solids, R8 mask glyphs and RGBA colour glyphs from the engine's atlases, and kitty images from
/// their decoded pixels (straight RGBA, bilinear). Blending is straight alpha in sRGB, as the screen
/// pipeline (ImGui's scope) blends. hb-gpu outline kinds are world-only and are skipped.
/// </summary>
internal static class CpuGridRasterizer
{
    public static byte[] Render(GridGeometry geometry, TextEngine engine, IReadOnlyDictionary<int, TerminalImage> images,
        RgbaColor clear, out int width, out int height)
    {
        width = Math.Max(1, (int)MathF.Ceiling(geometry.Width));
        height = Math.Max(1, (int)MathF.Ceiling(geometry.Height));
        var px = new float[width * height * 4];
        for (int i = 0; i < width * height; i++)
        {
            px[i * 4] = clear.R / 255f;
            px[i * 4 + 1] = clear.G / 255f;
            px[i * 4 + 2] = clear.B / 255f;
            px[i * 4 + 3] = 1f;
        }

        var mask = engine.MaskAtlas;
        var color = engine.ColorAtlas;
        foreach (ref readonly var q in geometry.AsSpan())
        {
            var kind = (GridInstanceKind)(q.Flags & 0xF);
            int x0 = Math.Max(0, (int)MathF.Floor(q.X0));
            int y0 = Math.Max(0, (int)MathF.Floor(q.Y0));
            int x1 = Math.Min(width, (int)MathF.Ceiling(q.X1));
            int y1 = Math.Min(height, (int)MathF.Ceiling(q.Y1));
            if (x1 <= x0 || y1 <= y0)
            {
                continue;
            }

            float qw = q.X1 - q.X0;
            float qh = q.Y1 - q.Y0;
            Unpack(q.Color, out float cr, out float cg, out float cb, out float ca);
            TerminalImage? image = null;
            if (kind == GridInstanceKind.Image && !images.TryGetValue((int)q.Data, out image))
            {
                continue; // no pixels: the GPU skips an image without a texture too
            }

            for (int y = y0; y < y1; y++)
            {
                float fy = (y + 0.5f - q.Y0) / qh;
                for (int x = x0; x < x1; x++)
                {
                    // Partial coverage of a quad edge that is not pixel-aligned.
                    float cov = Overlap(x, q.X0, q.X1) * Overlap(y, q.Y0, q.Y1);
                    if (cov <= 0f)
                    {
                        continue;
                    }

                    float fx = (x + 0.5f - q.X0) / qw;
                    float r, g, b, a;
                    switch (kind)
                    {
                        case GridInstanceKind.Solid:
                            r = cr; g = cg; b = cb; a = ca;
                            break;
                        case GridInstanceKind.Curly:
                        {
                            // A sine stroke through the quad's middle, U0 thick.
                            float mid = q.Y0 + qh * 0.5f + MathF.Sin((x + 0.5f - q.X0) / MathF.Max(1f, qh) * MathF.PI) * (qh * 0.25f);
                            float d = MathF.Abs(y + 0.5f - mid);
                            a = ca * Math.Clamp(q.U0 * 0.5f + 0.5f - d, 0f, 1f);
                            r = cr; g = cg; b = cb;
                            break;
                        }
                        case GridInstanceKind.Mask:
                        {
                            int tx = (int)(q.U0 + fx * (q.U1 - q.U0));
                            int ty = (int)(q.V0 + fy * (q.V1 - q.V0));
                            if ((uint)tx >= (uint)mask.Width || (uint)ty >= (uint)mask.Height)
                            {
                                continue;
                            }

                            r = cr; g = cg; b = cb;
                            a = ca * mask.Data[ty * mask.Pitch + tx] / 255f;
                            break;
                        }
                        case GridInstanceKind.Color:
                        {
                            int tx = (int)(q.U0 + fx * (q.U1 - q.U0));
                            int ty = (int)(q.V0 + fy * (q.V1 - q.V0));
                            if ((uint)tx >= (uint)color.Width || (uint)ty >= (uint)color.Height)
                            {
                                continue;
                            }

                            int o = ty * color.Pitch + tx * 4;
                            a = color.Data[o + 3] / 255f;
                            // Premultiplied in the atlas: un-premultiply for the straight-alpha blend below.
                            float inv = a > 0f ? 1f / (a * 255f) : 0f;
                            r = color.Data[o] * inv; g = color.Data[o + 1] * inv; b = color.Data[o + 2] * inv;
                            a *= ca;
                            break;
                        }
                        case GridInstanceKind.Image:
                            SampleBilinear(image!, q.U0 + fx * (q.U1 - q.U0), q.V0 + fy * (q.V1 - q.V0), out r, out g, out b, out a);
                            a *= ca;
                            break;
                        default:
                            continue;
                    }

                    a *= cov;
                    if (a <= 0f)
                    {
                        continue;
                    }

                    int p = (y * width + x) * 4;
                    px[p] = r * a + px[p] * (1f - a);
                    px[p + 1] = g * a + px[p + 1] * (1f - a);
                    px[p + 2] = b * a + px[p + 2] * (1f - a);
                    px[p + 3] = a + px[p + 3] * (1f - a);
                }
            }
        }

        var bytes = new byte[px.Length];
        for (int i = 0; i < px.Length; i++)
        {
            bytes[i] = (byte)Math.Clamp(MathF.Round(px[i] * 255f), 0f, 255f);
        }

        return bytes;
    }

    private static float Overlap(int pixel, float lo, float hi)
        => Math.Clamp(MathF.Min(pixel + 1f, hi) - MathF.Max(pixel, lo), 0f, 1f);

    private static void Unpack(uint c, out float r, out float g, out float b, out float a)
    {
        r = (c & 0xFF) / 255f;
        g = ((c >> 8) & 0xFF) / 255f;
        b = ((c >> 16) & 0xFF) / 255f;
        a = ((c >> 24) & 0xFF) / 255f;
    }

    private static void SampleBilinear(TerminalImage img, float u, float v, out float r, out float g, out float b, out float a)
    {
        var rgba = img.Rgba;
        int w = img.Width, h = img.Height;
        if (w <= 0 || h <= 0 || rgba.Length < w * h * 4)
        {
            r = g = b = a = 0f;
            return;
        }

        float sx = Math.Clamp(u * w - 0.5f, 0f, w - 1f);
        float sy = Math.Clamp(v * h - 0.5f, 0f, h - 1f);
        int ix = (int)sx, iy = (int)sy;
        int jx = Math.Min(ix + 1, w - 1), jy = Math.Min(iy + 1, h - 1);
        float tx = sx - ix, ty = sy - iy;
        // Premultiplied interpolation, then back to straight alpha.
        float pr = 0, pg = 0, pb = 0, pa = 0;
        Accumulate(rgba, (iy * w + ix) * 4, (1 - tx) * (1 - ty), ref pr, ref pg, ref pb, ref pa);
        Accumulate(rgba, (iy * w + jx) * 4, tx * (1 - ty), ref pr, ref pg, ref pb, ref pa);
        Accumulate(rgba, (jy * w + ix) * 4, (1 - tx) * ty, ref pr, ref pg, ref pb, ref pa);
        Accumulate(rgba, (jy * w + jx) * 4, tx * ty, ref pr, ref pg, ref pb, ref pa);
        a = pa;
        float inv = pa > 0f ? 1f / pa : 0f;
        r = pr * inv; g = pg * inv; b = pb * inv;
    }

    private static void Accumulate(byte[] p, int o, float wgt, ref float r, ref float g, ref float b, ref float a)
    {
        float al = p[o + 3] / 255f * wgt;
        r += p[o] / 255f * al;
        g += p[o + 1] / 255f * al;
        b += p[o + 2] / 255f * al;
        a += al;
    }
}
