using System.Globalization;
using System.Text;

namespace MeowSci.PreGame.Rovers.Lab;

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

    private static string Escape(string text) => text.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");
}
