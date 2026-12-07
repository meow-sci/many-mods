using Brutal.ImGuiApi;
using Brutal.Numerics;
using TerminalKit.Brutal;
using TerminalKit.Model;
using TerminalKit.Text.Fonts;
using TerminalKit.Text.Grid;

namespace purrTTY.Display.Rendering;

/// <summary>
/// One terminal's TerminalKit grid: its <see cref="GridBuilder"/> (CPU instances, rebuilt per changed
/// row), its GPU instance buffers and its kitty graphics textures. A 2D window draws it into its ImGui
/// draw list (<see cref="AddToDrawList"/>); an in-world panel records it into the scene pass. Render
/// thread only.
/// </summary>
public sealed class TerminalGridView : IDisposable
{
    private readonly GridBuilder _builder;
    private GridGpuHandle? _gpu;
    private TerminalFrame? _status;
    private string? _statusText;

    private TerminalGridView(GridBuilder builder) => _builder = builder;

    /// <summary>A view for a surface, or null when the font engine is unavailable (logged by it).</summary>
    public static TerminalGridView? Create(GridSurface surface)
        => TerminalText.Engine is { } engine ? new TerminalGridView(new GridBuilder(engine, surface)) : null;

    /// <summary>The instances built by the last <see cref="Build"/>.</summary>
    public GridGeometry Geometry => _builder.Geometry;

    /// <summary>Rows re-shaped by the last <see cref="Build"/> (perf HUD).</summary>
    public int RowsRebuilt => _builder.RowsRebuilt;

    /// <summary>Bytes of this grid's GPU instance buffers.</summary>
    public long GpuBytes => _gpu?.GpuBytes ?? 0;

    /// <summary>This grid's kitty image textures and their GPU memory (walks the store: diagnostics).</summary>
    public (int Count, long Bytes) ImageStats => _gpu?.ImageStats ?? default;

    /// <summary>The cell size in pixels of a font at <paramref name="options"/> (rasterizes nothing).</summary>
    public static (int Width, int Height) CellSize(in FontSetOptions options)
    {
        var engine = TerminalText.Engine;
        if (engine == null)
        {
            float px = options.PixelSize;
            return (Math.Max(1, (int)MathF.Round(px * 0.6f)), Math.Max(1, (int)MathF.Round(px * 1.2f)));
        }

        var m = engine.GetFontSet(options).Metrics;
        return (m.CellWidth, m.CellHeight);
    }

    /// <summary>
    /// Builds the instances for a frame of <paramref name="surface"/> and takes its kitty images
    /// (uploads new ones, keeps placed ones alive; asks the surface to send them again if a texture
    /// went missing). True when the instances changed.
    /// </summary>
    public bool Build(PurrTTY.Terminal.ITerminalSurface surface, TerminalFrame frame, in FontSetOptions options, in GridStyle style)
    {
        if ((frame.NewImages.Length > 0 || frame.ImagePlacements.Length > 0 || frame.DroppedImageIds.Length > 0 || _gpu != null)
            && TerminalGpu.BeginFrame() is { } renderer)
        {
            _gpu ??= renderer.CreateGrid();
            if (_gpu.UpdateImages(frame))
            {
                surface.ResendImages();
            }
        }

        return _builder.Build(frame, options, style);
    }

    /// <summary>Frees this grid's image textures (its terminal was reset).</summary>
    public void ResetImages() => _gpu?.ResetImages();

    /// <summary>
    /// Builds a status message (session starting / failed) as a grid of <paramref name="cols"/> x
    /// <paramref name="rows"/> cells, word-wrapped, in the theme colours. Allocates only when the text
    /// or size changes. <paramref name="marginRows"/> blank rows go above and below the text (one
    /// column of margin is always kept left and right); 0 for a one-row label.
    /// </summary>
    public bool BuildStatus(string text, int cols, int rows, RgbaColor foreground, RgbaColor background,
        in FontSetOptions options, in GridStyle style, int marginRows = 1)
    {
        cols = Math.Max(1, cols);
        rows = Math.Max(1, rows);
        if (_status == null || _status.Cols != cols || _status.Rows != rows || !string.Equals(_statusText, text, StringComparison.Ordinal)
            || !_status.Colors.DefaultForeground.Equals(foreground) || !_status.Colors.DefaultBackground.Equals(background))
        {
            _status ??= new TerminalFrame(cols, rows);
            _status.Resize(cols, rows);
            _statusText = text;
            _status.Colors.DefaultForeground = foreground;
            _status.Colors.DefaultBackground = background;
            WriteStatus(_status, text, foreground, background, Math.Max(0, marginRows));
        }

        return _builder.Build(_status, options, style);
    }

    /// <summary>
    /// Queues the grid into an ImGui draw list (drawn in draw-list order: over what came before, under
    /// what comes after). <paramref name="origin"/> is in ImGui display coordinates; the geometry is
    /// in framebuffer pixels (built at the font size times the framebuffer scale).
    /// </summary>
    public bool AddToDrawList(ImDrawListPtr drawList, float2 origin)
    {
        if (TerminalGpu.BeginFrame() is not { } renderer)
        {
            return false;
        }

        _gpu ??= renderer.CreateGrid();
        return ImGuiGridBridge.AddGrid(drawList, _gpu, _builder.Geometry, origin);
    }

    /// <summary>
    /// Records the grid into a scene pass (inside its dynamic-rendering scope; the host has set the
    /// viewport and scissor). <paramref name="gridToClip"/> maps grid pixels to clip space.
    /// </summary>
    public bool RecordWorld(Brutal.VulkanApi.CommandBuffer commandBuffer, in GridDrawTarget target, in float4x4 gridToClip,
        float brightness = 1f)
    {
        if (_builder.Geometry.Count == 0 || TerminalGpu.BeginFrame() is not { } renderer)
        {
            return false;
        }

        _gpu ??= renderer.CreateGrid();
        var geometry = _builder.Geometry;
        renderer.Draw(commandBuffer, target, _gpu, geometry, gridToClip, new float4(0f, 0f, geometry.Width, geometry.Height), brightness);
        return true;
    }

    public void Dispose()
    {
        _gpu?.Dispose();
        _gpu = null;
    }

    private static void WriteStatus(TerminalFrame frame, string text, RgbaColor foreground, RgbaColor background, int marginRows)
    {
        int cols = frame.Cols;
        int rows = frame.Rows;
        for (int r = 0; r < rows; r++)
        {
            var row = frame.RowData[r];
            Array.Clear(row.Cells);
            for (int c = 0; c < row.Cells.Length; c++)
            {
                row.Cells[c].Fg = foreground;
                row.Cells[c].Bg = background;
            }

            row.SelectionStart = -1;
            row.SelectionEnd = -1;
            row.Version = FrameRow.NewVersion();
        }

        // A column of margin each side (and marginRows blank rows), then words wrapped at the right edge.
        int x = 1;
        int y = marginRows;
        int width = Math.Max(1, cols - 2);
        foreach (string paragraph in text.Split('\n'))
        {
            foreach (string word in paragraph.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (x > 1 && x - 1 + word.Length > width)
                {
                    x = 1;
                    y++;
                }

                foreach (char ch in word)
                {
                    if (y >= rows - marginRows)
                    {
                        return;
                    }

                    if (x - 1 >= width)
                    {
                        x = 1;
                        y++;
                        if (y >= rows - marginRows)
                        {
                            return;
                        }
                    }

                    frame.RowData[y].Cells[x].Grapheme = ch.ToString();
                    x++;
                }

                x++;
            }

            x = 1;
            y++;
        }

        frame.Cursor = default;
        frame.Generation++;
    }
}
