using System.Globalization;
using System.Text;

namespace MeowSci.OutOfOptions.Rovers.Lab;

/// <summary>A plain line chart as SVG: enough to look at curves, no dependencies.</summary>
public static class Svg
{
    private const int Width = 720, Height = 440, Left = 60, Right = 170, Top = 40, Bottom = 50;
    private static readonly string[] Colours = ["#1f77b4", "#d62728", "#2ca02c", "#9467bd", "#ff7f0e"];

    public static string LineChart(string title, string xLabel, double[] x, IReadOnlyList<(string Name, double[] Y)> series,
        double yMin, double yMax)
    {
        var inv = CultureInfo.InvariantCulture;
        double xMin = x.Min(), xMax = x.Max();
        double PlotX(double v) => Left + (v - xMin) / (xMax - xMin) * (Width - Left - Right);
        double PlotY(double v) => Height - Bottom - (Math.Clamp(v, yMin, yMax) - yMin) / (yMax - yMin) * (Height - Top - Bottom);

        var svg = new StringBuilder();
        svg.Append(inv, $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{Width}\" height=\"{Height}\" font-family=\"sans-serif\" font-size=\"12\">\n");
        svg.Append("<rect width=\"100%\" height=\"100%\" fill=\"white\"/>\n");
        svg.Append(inv, $"<text x=\"{Left}\" y=\"22\" font-size=\"15\">{Escape(title)}</text>\n");
        for (double v = Math.Ceiling(yMin * 10) / 10; v <= yMax + 1e-9; v += 0.1)
        {
            double y = PlotY(v);
            string stroke = Math.Abs(v) < 1e-9 ? "#444" : "#ddd";
            svg.Append(inv, $"<line x1=\"{Left}\" y1=\"{y:F1}\" x2=\"{Width - Right}\" y2=\"{y:F1}\" stroke=\"{stroke}\"/>\n");
            svg.Append(inv, $"<text x=\"{Left - 6}\" y=\"{y + 4:F1}\" text-anchor=\"end\">{v:F1}</text>\n");
        }
        for (double v = Math.Ceiling(xMin * 10) / 10; v <= xMax + 1e-9; v += 0.1)
        {
            double px = PlotX(v);
            svg.Append(inv, $"<line x1=\"{px:F1}\" y1=\"{Top}\" x2=\"{px:F1}\" y2=\"{Height - Bottom}\" stroke=\"{(Math.Abs(v) < 1e-9 ? "#444" : "#eee")}\"/>\n");
            svg.Append(inv, $"<text x=\"{px:F1}\" y=\"{Height - Bottom + 16}\" text-anchor=\"middle\">{v:F1}</text>\n");
        }
        svg.Append(inv, $"<text x=\"{(Left + Width - Right) / 2}\" y=\"{Height - 12}\" text-anchor=\"middle\">{Escape(xLabel)}</text>\n");
        for (int s = 0; s < series.Count; s++)
        {
            string colour = Colours[s % Colours.Length];
            var points = string.Join(" ", x.Select((v, i) => string.Create(inv, $"{PlotX(v):F1},{PlotY(series[s].Y[i]):F1}")));
            svg.Append(inv, $"<polyline fill=\"none\" stroke=\"{colour}\" stroke-width=\"2\" points=\"{points}\"/>\n");
            double ly = Top + 10 + s * 20;
            svg.Append(inv, $"<line x1=\"{Width - Right + 12}\" y1=\"{ly}\" x2=\"{Width - Right + 32}\" y2=\"{ly}\" stroke=\"{colour}\" stroke-width=\"2\"/>\n");
            svg.Append(inv, $"<text x=\"{Width - Right + 38}\" y=\"{ly + 4}\">{Escape(series[s].Name)}</text>\n");
        }
        svg.Append("</svg>\n");
        return svg.ToString();
    }

    /// <summary>
    /// A drive seen from above (east to the right, north up) and from the side (east to the right, height up), on the
    /// same east scale: the centre of mass, each wheel's hub, the rocks, and the ground along the middle.
    /// </summary>
    public static string Drive(DriveResult run)
    {
        var inv = CultureInfo.InvariantCulture;
        const int W = 900, Margin = 50, Panel = 260, Gap = 50;
        var rows = run.Trace;
        float e0 = run.Start - 1, e1 = MathF.Max(run.FinishAt, rows.Count > 0 ? rows.Max(r => r.Position.Z) : 0) + 1;
        float scale = (W - 2 * Margin) / (e1 - e0);
        float nHalf = MathF.Max(3, rows.Count > 0 ? rows.Max(r => MathF.Abs(r.Position.Y)) + 2 : 3);
        float topScale = MathF.Min(scale, Panel / (2 * nHalf));
        float hMin = float.MaxValue, hMax = float.MinValue;
        for (float e = e0; e <= e1; e += 0.25f)
        {
            float h = run.Height(e, 0);
            hMin = MathF.Min(hMin, h);
            hMax = MathF.Max(hMax, h);
        }
        foreach (var r in rows)
        {
            hMin = MathF.Min(hMin, r.Position.X - 1);
            hMax = MathF.Max(hMax, r.Position.X + 1);
        }
        float sideScale = MathF.Min(scale, Panel / MathF.Max(hMax - hMin, 1));
        int topY = 40, sideY = topY + Panel + Gap;
        double X(float e) => Margin + (e - e0) * scale;
        double TopY(float n) => topY + Panel / 2.0 - n * topScale;
        double SideY(float h) => sideY + Panel - (h - hMin) * sideScale;

        var svg = new StringBuilder();
        svg.Append(inv, $"<svg xmlns=\"http://www.w3.org/2000/svg\" width=\"{W}\" height=\"{sideY + Panel + 30}\" font-family=\"sans-serif\" font-size=\"12\">\n");
        svg.Append("<rect width=\"100%\" height=\"100%\" fill=\"white\"/>\n");
        svg.Append(inv, $"<text x=\"{Margin}\" y=\"22\" font-size=\"14\">{Escape(run.Line())}</text>\n");
        svg.Append(inv, $"<text x=\"{Margin}\" y=\"{topY + 12}\" fill=\"#666\">from above</text>\n");
        svg.Append(inv, $"<text x=\"{Margin}\" y=\"{sideY + 12}\" fill=\"#666\">from the side</text>\n");
        foreach (float e in new[] { 0f, run.FinishAt })
        {
            svg.Append(inv, $"<line x1=\"{X(e):F1}\" y1=\"{topY}\" x2=\"{X(e):F1}\" y2=\"{topY + Panel}\" stroke=\"#bbb\" stroke-dasharray=\"4 4\"/>\n");
            svg.Append(inv, $"<line x1=\"{X(e):F1}\" y1=\"{sideY}\" x2=\"{X(e):F1}\" y2=\"{sideY + Panel}\" stroke=\"#bbb\" stroke-dasharray=\"4 4\"/>\n");
        }
        foreach (var rock in run.Rocks)
        {
            if (rock.Position.Z < e0 || rock.Position.Z > e1) continue;
            svg.Append(inv, $"<circle cx=\"{X(rock.Position.Z):F1}\" cy=\"{TopY(rock.Position.Y):F1}\" r=\"{rock.Radius * topScale:F1}\" fill=\"#c8b89a\"/>\n");
            if (MathF.Abs(rock.Position.Y) < 1.5f)
                svg.Append(inv, $"<circle cx=\"{X(rock.Position.Z):F1}\" cy=\"{SideY(rock.Position.X):F1}\" r=\"{rock.Radius * sideScale:F1}\" fill=\"#c8b89a\"/>\n");
        }
        var ground = new StringBuilder();
        for (float e = e0; e <= e1; e += 0.1f) ground.Append(inv, $"{X(e):F1},{SideY(run.Height(e, 0)):F1} ");
        svg.Append(inv, $"<polyline fill=\"none\" stroke=\"#8a6d3b\" stroke-width=\"2\" points=\"{ground}\"/>\n");
        int wheels = rows.Count > 0 ? rows[0].Hubs.Length : 0;
        for (int i = 0; i < wheels; i++)
        {
            string top = string.Join(" ", rows.Select(r => string.Create(inv, $"{X(r.Hubs[i].Z):F1},{TopY(r.Hubs[i].Y):F1}")));
            string side = string.Join(" ", rows.Select(r => string.Create(inv, $"{X(r.Hubs[i].Z):F1},{SideY(r.Hubs[i].X):F1}")));
            svg.Append(inv, $"<polyline fill=\"none\" stroke=\"#1f77b4\" stroke-opacity=\"0.5\" points=\"{top}\"/>\n");
            svg.Append(inv, $"<polyline fill=\"none\" stroke=\"#1f77b4\" stroke-opacity=\"0.5\" points=\"{side}\"/>\n");
        }
        string centreTop = string.Join(" ", rows.Select(r => string.Create(inv, $"{X(r.Position.Z):F1},{TopY(r.Position.Y):F1}")));
        string centreSide = string.Join(" ", rows.Select(r => string.Create(inv, $"{X(r.Position.Z):F1},{SideY(r.Position.X):F1}")));
        svg.Append(inv, $"<polyline fill=\"none\" stroke=\"#d62728\" stroke-width=\"2\" points=\"{centreTop}\"/>\n");
        svg.Append(inv, $"<polyline fill=\"none\" stroke=\"#d62728\" stroke-width=\"2\" points=\"{centreSide}\"/>\n");
        // A tick each second on the side view, so speed reads as spacing.
        foreach (var r in rows.Where((_, k) => k % 10 == 0))
            svg.Append(inv, $"<circle cx=\"{X(r.Position.Z):F1}\" cy=\"{SideY(r.Position.X):F1}\" r=\"2.5\" fill=\"#d62728\"/>\n");
        svg.Append(inv, $"<text x=\"{Margin}\" y=\"{sideY + Panel + 22}\" fill=\"#666\">east {e0:F0} to {e1:F0} m; red: centre of mass (dot each second), blue: hubs; dashed: feature and finish</text>\n");
        svg.Append("</svg>\n");
        return svg.ToString();
    }

    private static string Escape(string text) => text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
}
