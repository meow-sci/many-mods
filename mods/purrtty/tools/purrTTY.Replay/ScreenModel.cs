using System.Text.Json;
using PurrTTY.Terminal.Ghostty;
using TerminalKit.Model;
using TerminalKit.Text;
using TerminalKit.Text.Fonts;
using TerminalKit.Text.Grid;

namespace PurrTTY.Replay;

/// <summary>
/// One terminal as purrTTY runs it, minus the GPU: a <see cref="GhosttyTerminalSurface"/>, a screen
/// <see cref="GridBuilder"/> and the decoded kitty images it has been handed (the CPU stand-in for
/// <c>GridGpuHandle.UpdateImages</c>). Tick once per frame, snapshot whenever.
/// </summary>
internal sealed class ScreenModel : IDisposable
{
    private readonly TextEngine _engine;
    private readonly GridBuilder _builder;
    private readonly FontSetOptions _fonts;
    private readonly Dictionary<int, TerminalImage> _images = new();
    private TerminalFrame? _frame;

    public ScreenModel(int cols, int rows, string fontPath, float fontPixels)
    {
        _engine = new TextEngine(new TextEngineOptions { SystemFallback = false });
        _engine.Library.RegisterFamily("Replay", fontPath);
        _fonts = new FontSetOptions { Family = "Replay", PixelSize = fontPixels };
        var metrics = _engine.GetFontSet(_fonts).Metrics;
        CellWidth = metrics.CellWidth;
        CellHeight = metrics.CellHeight;
        _builder = new GridBuilder(_engine, GridSurface.Screen);
        Surface = new GhosttyTerminalSurface(cols, rows);
        Resize(cols, rows);
    }

    public GhosttyTerminalSurface Surface { get; }

    /// <summary>The font's cell size in pixels: what the grid draws with.</summary>
    public int CellWidth { get; }

    public int CellHeight { get; }

    public TerminalFrame? Frame => _frame;

    public void Resize(int cols, int rows)
    {
        Surface.Resize(cols, rows, CellWidth, CellHeight);
        Surface.SetMouseGeometry(cols * CellWidth, rows * CellHeight, CellWidth, CellHeight);
    }

    /// <summary>One frame: drain the inbox into the engine, take the new images, rebuild the grid.</summary>
    public void Tick()
    {
        _frame = Surface.BuildFrame();
        foreach (int id in _frame.DroppedImageIds)
        {
            _images.Remove(id);
        }

        foreach (var image in _frame.NewImages)
        {
            _images[image.ImageId] = image;
        }

        _builder.Build(_frame, _fonts, new GridStyle());
    }

    /// <summary>Writes <c>name.png</c> (the grid as drawn) and <c>name.json</c> (placements and image quads).</summary>
    public void Snapshot(string directory, string name)
    {
        Directory.CreateDirectory(directory);
        if (_frame == null)
        {
            Tick();
        }

        var geometry = _builder.Geometry;
        byte[] rgba = CpuGridRasterizer.Render(geometry, _engine, _images, _frame!.Colors.DefaultBackground, out int w, out int h);
        string png = Path.Combine(directory, name + ".png");
        PngWriter.Write(png, w, h, rgba);

        var quads = new List<object>();
        foreach (ref readonly var q in geometry.AsSpan())
        {
            if ((GridInstanceKind)(q.Flags & 0xF) == GridInstanceKind.Image)
            {
                quads.Add(new { image = q.Data, x0 = q.X0, y0 = q.Y0, x1 = q.X1, y1 = q.Y1, u0 = q.U0, v0 = q.V0, u1 = q.U1, v1 = q.V1 });
            }
        }

        var dump = new
        {
            cols = _frame.Cols,
            rows = _frame.Rows,
            cellWidth = CellWidth,
            cellHeight = CellHeight,
            gridWidth = geometry.Width,
            gridHeight = geometry.Height,
            images = _images.Values.OrderBy(i => i.ImageId).Select(i => new { id = i.ImageId, w = i.Width, h = i.Height }),
            placements = _frame.ImagePlacements,
            imageQuads = quads,
            text = ScreenText(),
        };
        File.WriteAllText(Path.Combine(directory, name + ".json"),
            JsonSerializer.Serialize(dump, new JsonSerializerOptions { WriteIndented = true, IncludeFields = true }));
        Console.WriteLine($"snapshot {png} ({w}x{h}, {_frame.ImagePlacements.Length} placements, {_images.Count} images)");
    }

    private string[] ScreenText()
    {
        var lines = new string[_frame!.Rows];
        var sb = new System.Text.StringBuilder();
        for (int r = 0; r < _frame.Rows; r++)
        {
            sb.Clear();
            for (int c = 0; c < _frame.Cols; c++)
            {
                string? g = _frame.RowData[r].Cells[c].Grapheme;
                sb.Append(string.IsNullOrEmpty(g) ? " " : g);
            }

            lines[r] = sb.ToString().TrimEnd();
        }

        return lines;
    }

    public void Dispose()
    {
        Surface.Dispose();
        _engine.Dispose();
    }
}
