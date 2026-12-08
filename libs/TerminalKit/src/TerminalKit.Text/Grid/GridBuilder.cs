using TerminalKit.Model;
using TerminalKit.Text.Atlas;
using TerminalKit.Text.Fonts;
using TerminalKit.Text.Gpu;
using TerminalKit.Text.Shaping;

namespace TerminalKit.Text.Grid;

/// <summary>
/// Turns a <see cref="TerminalFrame"/> into <see cref="GridGeometry"/>: background runs, selection,
/// glyphs (atlas bitmaps on screen, hb-gpu outlines in the world), sprite glyphs, ligatures,
/// decorations, the cursor and kitty graphics image quads, in draw order (see <see cref="GridGeometry"/>).
/// <para>
/// Work is proportional to what changed: each row keeps its own instances, keyed by the row's
/// <see cref="FrameRow.Version"/>, its selection, the cursor column (ligatures break at the cursor)
/// and the global inputs (font set and its version, atlas generations, style). A frame where nothing
/// changed costs one comparison per row and leaves <see cref="GridGeometry.Version"/> alone. Steady
/// state allocates nothing. One builder per terminal and surface; render thread only.
/// </para>
/// </summary>
public sealed class GridBuilder
{
    private readonly TextEngine _engine;
    private readonly GridGeometry _geometry = new();
    private RowCache[] _rows = Array.Empty<RowCache>();
    private InstanceList _tail = new(16);
    private int[] _codepoints = new int[64];
    private FontSet? _fonts;
    private ScreenGlyphCache? _screen;
    private GlobalKey _global;
    private CursorKey _cursorKey;
    private int _rowCount;
    private int _cursorRow = -1;
    private int _cursorCol = -1;
    private long _stamp;

    // Kitty graphics placements: the last array seen (the surface hands out a new array only when it
    // rescans), a copy of its contents, and the image quads per layer (under backgrounds, under text,
    // over text). Rebuilt only when the placements, the cell size, the grid size or the opacity change.
    private ImagePlacement[]? _placementsSeen;
    private ImagePlacement[] _placements = new ImagePlacement[4];
    private int _placementCount;
    private long _placementStamp;
    private int[] _placementOrder = new int[4];
    private ImageKey _imageKey;
    private readonly InstanceList[] _imageLayers = [new(4), new(4), new(4)];

    /// <summary>Kitty z below which an image is drawn under the cell backgrounds (the spec's INT32_MIN / 2).</summary>
    public const int BelowBackgroundZ = -1073741824;

    public GridBuilder(TextEngine engine, GridSurface surface)
    {
        _engine = engine;
        Surface = surface;
        _geometry.Surface = surface;
    }

    public GridSurface Surface { get; }

    public GridGeometry Geometry => _geometry;

    /// <summary>The font set of the last build (cell metrics for layout and input mapping).</summary>
    public FontSet? Fonts => _fonts;

    /// <summary>Rows rebuilt by the last <see cref="Build"/> (diagnostics).</summary>
    public int RowsRebuilt { get; private set; }

    /// <summary>
    /// Brings <see cref="Geometry"/> up to date with <paramref name="frame"/>. Returns true when the
    /// instances changed (and <see cref="GridGeometry.Version"/> moved).
    /// </summary>
    public bool Build(TerminalFrame frame, FontSetOptions fontOptions, in GridStyle style)
    {
        var entry = _engine.GetEntry(fontOptions);
        if (!ReferenceEquals(entry.Set, _fonts))
        {
            _fonts = entry.Set;
            _screen = entry.Screen;
        }

        var fonts = _fonts!;
        fonts.Poll();
        _screen!.Sync();
        _engine.WorldGlyphs.Sync();

        int rows = Math.Min(frame.Rows, frame.RowData.Length);
        int cols = frame.Cols;
        var m = fonts.Metrics;

        // The cursor row is part of a row's key (ligatures break at the cursor).
        bool cursorInGrid = frame.Cursor.Visible && frame.Cursor.Y >= 0 && frame.Cursor.Y < rows && frame.Cursor.X >= 0 && frame.Cursor.X < cols;
        _cursorRow = cursorInGrid ? frame.Cursor.Y : -1;
        _cursorCol = cursorInGrid ? frame.Cursor.X : -1;

        bool changed = false;
        RowsRebuilt = 0;
        // Rows never read the cursor's blink phase or the focus (the cursor is built on its own, keyed
        // by CursorKey), so those are left out of the rows' key: a blink must not rebuild every row.
        var rowStyle = style with { CursorBlinkOn = true, Focused = true };
        for (int attempt = 0; attempt < 2; attempt++)
        {
            var global = new GlobalKey(fonts, fonts.Version, _engine.MaskAtlas.Generation, _engine.ColorAtlas.Generation,
                _engine.GpuStore.Generation, rowStyle, cols, frame.Colors.DefaultBackground, frame.Colors.DefaultForeground);
            bool allDirty = !global.Equals(_global);
            _global = global;
            if (allDirty)
            {
                changed = true;
            }

            EnsureRows(rows);
            for (int r = 0; r < rows; r++)
            {
                var row = frame.RowData[r];
                var cache = _rows[r];
                int cursorCol = r == _cursorRow ? _cursorCol : -1;
                if (!allDirty && cache.Valid && cache.Version == row.Version && cache.SelectionStart == row.SelectionStart
                    && cache.SelectionEnd == row.SelectionEnd && cache.CursorCol == cursorCol)
                {
                    continue;
                }

                BuildRow(frame, r, cache, in style);
                cache.Valid = true;
                cache.Version = row.Version;
                cache.SelectionStart = row.SelectionStart;
                cache.SelectionEnd = row.SelectionEnd;
                cache.CursorCol = cursorCol;
                RowsRebuilt++;
                changed = true;
            }

            // A full atlas restarts its generation mid-build: everything built so far may point at
            // stale positions, so build once more against the fresh atlas.
            if (_engine.MaskAtlas.Generation == global.MaskGeneration && _engine.ColorAtlas.Generation == global.ColorGeneration
                && _engine.GpuStore.Generation == global.GpuGeneration)
            {
                break;
            }

            _screen.Sync();
            _engine.WorldGlyphs.Sync();
        }

        if (rows != _rowCount)
        {
            _rowCount = rows;
            changed = true;
        }

        if (changed)
        {
            _stamp++;
        }

        var c0 = frame.Cursor;
        var cursorKey = new CursorKey(c0.X, c0.Y, c0.Visible, c0.Shape, c0.Blinking, style.CursorBlinkOn, style.Focused,
            cursorInGrid ? frame.RowData[c0.Y].Version : 0, frame.Colors.Cursor, _stamp);
        if (!cursorKey.Equals(_cursorKey))
        {
            _cursorKey = cursorKey;
            BuildCursor(frame, in style);
            changed = true;
        }

        UpdatePlacements(frame.ImagePlacements);
        var imageKey = new ImageKey(_placementStamp, m.CellWidth, m.CellHeight, cols, rows, style.ForegroundOpacity);
        if (!imageKey.Equals(_imageKey))
        {
            _imageKey = imageKey;
            BuildImages(cols * m.CellWidth, rows * m.CellHeight, in m, in style);
            changed = true;
        }

        if (!changed)
        {
            return false;
        }

        Assemble(frame, rows, cols, in m, in style);
        return true;
    }

    private void EnsureRows(int rows)
    {
        if (_rows.Length < rows)
        {
            int old = _rows.Length;
            Array.Resize(ref _rows, rows);
            for (int i = old; i < rows; i++)
            {
                _rows[i] = new RowCache();
            }
        }
    }

    private void Assemble(TerminalFrame frame, int rows, int cols, in CellMetrics m, in GridStyle style)
    {
        int bgCount = 0;
        int fgCount = 0;
        for (int r = 0; r < rows; r++)
        {
            bgCount += _rows[r].Bg.Count;
            fgCount += _rows[r].Fg.Count;
        }

        int images = _imageLayers[0].Count + _imageLayers[1].Count + _imageLayers[2].Count;
        bool fill = style.FillBackground;
        int total = (fill ? 1 : 0) + bgCount + fgCount + _tail.Count + images;
        var span = _geometry.Reserve(total);
        int at = 0;
        float width = cols * m.CellWidth;
        float height = rows * m.CellHeight;
        if (fill)
        {
            float px = Math.Max(0f, style.FillPaddingX);
            float py = Math.Max(0f, style.FillPaddingY);
            var fillQuad = GridInstance.Solid(-px, -py, width + px, height + py, Pack(frame.Colors.DefaultBackground, style.FillOpacity));
            if (px > 0f || py > 0f)
            {
                fillQuad.Flags |= (uint)GridInstanceFlags.NoClip;
            }

            span[at++] = fillQuad;
        }

        _imageLayers[0].CopyTo(span, ref at);
        for (int r = 0; r < rows; r++)
        {
            _rows[r].Bg.CopyTo(span, ref at);
        }

        int backgrounds = at;
        _imageLayers[1].CopyTo(span, ref at);
        for (int r = 0; r < rows; r++)
        {
            _rows[r].Fg.CopyTo(span, ref at);
        }

        _tail.CopyTo(span, ref at);
        _imageLayers[2].CopyTo(span, ref at);

        _geometry.Count = at;
        _geometry.BackgroundCount = backgrounds;
        _geometry.ImageCount = images;
        _geometry.BuildRuns();
        _geometry.Width = width;
        _geometry.Height = height;
        _geometry.CellWidth = m.CellWidth;
        _geometry.CellHeight = m.CellHeight;
        _geometry.DefaultBackground = Pack(frame.Colors.DefaultBackground, style.BackgroundOpacity);
        _geometry.Version++;
    }

    // ---------------------------------------------------------------------------------------------
    // Rows
    // ---------------------------------------------------------------------------------------------

    private void BuildRow(TerminalFrame frame, int r, RowCache cache, in GridStyle style)
    {
        cache.Bg.Clear();
        cache.Fg.Clear();
        var row = frame.RowData[r];
        var cells = row.Cells;
        int cols = Math.Min(frame.Cols, cells.Length);
        var m = _fonts!.Metrics;
        int cw = m.CellWidth;
        int ch = m.CellHeight;
        int y = r * ch;

        // Backgrounds: runs of equal non-default colour.
        uint defaultBg = Pack(frame.Colors.DefaultBackground, style.BackgroundOpacity);
        int runStart = -1;
        int runEnd = 0;
        uint runColor = 0;
        for (int c = 0; c < cols; c++)
        {
            ref readonly var cell = ref cells[c];
            if (cell.Width == CellWidth.Spacer)
            {
                continue;
            }

            int span = cell.Width == CellWidth.Wide ? 2 : 1;
            uint color = Pack(cell.Bg, style.BackgroundOpacity);
            bool draw = color != defaultBg;
            if (draw && runStart >= 0 && c == runEnd && color == runColor)
            {
                runEnd = c + span;
                continue;
            }

            if (runStart >= 0)
            {
                cache.Bg.Add(GridInstance.Solid(runStart * cw, y, Math.Min(runEnd, cols) * cw, y + ch, runColor));
            }

            runStart = draw ? c : -1;
            runEnd = c + span;
            runColor = color;
        }

        if (runStart >= 0)
        {
            cache.Bg.Add(GridInstance.Solid(runStart * cw, y, Math.Min(runEnd, cols) * cw, y + ch, runColor));
        }

        if (row.HasSelection && row.SelectionEnd >= row.SelectionStart && cols > 0)
        {
            int s0 = Math.Clamp(row.SelectionStart, 0, cols - 1);
            int s1 = Math.Clamp(row.SelectionEnd, s0, cols - 1);
            int end = s1 + (cells[s1].Width == CellWidth.Wide ? 2 : 1);
            cache.Bg.Add(GridInstance.Solid(s0 * cw, y, Math.Min(end, cols) * cw, y + ch, Pack(style.SelectionColor, 1f)));
        }

        // Foregrounds.
        int cursorCol = r == _cursorRow ? _cursorCol : -1;
        int col = 0;
        while (col < cols)
        {
            ref readonly var cell = ref cells[col];
            if (cell.Width == CellWidth.Spacer)
            {
                col++;
                continue;
            }

            if (style.Ligatures && IsWordCell(in cell))
            {
                int end = WordEnd(cells, col, cols, cursorCol);
                if (end - col >= 2 && TryEmitWord(ref cache.Fg, cells, col, end, y, in m, in style))
                {
                    col = end;
                    continue;
                }
            }

            int span = cell.Width == CellWidth.Wide ? 2 : 1;
            EmitDecorationsUnder(ref cache.Fg, in cell, col * cw, y, span, in m, in style);
            EmitCell(ref cache.Fg, in cell, col * cw, y, span, Pack(cell.Fg, style.ForegroundOpacity), Pack(cell.Bg, 1f), in style);
            EmitDecorationsOver(ref cache.Fg, in cell, col * cw, y, span, in m, in style);
            col += span;
        }
    }

    /// <summary>A cell that can be part of a ligature word: one printable, non-space ASCII character.</summary>
    private static bool IsWordCell(in FrameCell cell)
    {
        var g = cell.Grapheme;
        return g != null && g.Length == 1 && g[0] > ' ' && g[0] < (char)0x7F
            && cell.Width == CellWidth.Narrow && (cell.Flags & CellFlags.Invisible) == 0;
    }

    private static int WordEnd(FrameCell[] cells, int start, int cols, int cursorCol)
    {
        if (start == cursorCol)
        {
            return start + 1; // the cursor's cell never joins a ligature (Ghostty does the same)
        }

        var styleBits = cells[start].Flags & (CellFlags.Bold | CellFlags.Italic);
        int end = start + 1;
        while (end < cols && end != cursorCol && IsWordCell(in cells[end]) && (cells[end].Flags & (CellFlags.Bold | CellFlags.Italic)) == styleBits)
        {
            end++;
        }

        return end;
    }

    /// <summary>Shapes a word of ASCII cells when it can ligate; false to fall back to per-cell glyphs.</summary>
    private bool TryEmitWord(ref InstanceList list, FrameCell[] cells, int start, int end, int y, in CellMetrics m, in GridStyle style)
    {
        // Only words with punctuation can form programming ligatures; plain words skip shaping.
        bool symbol = false;
        for (int c = start; c < end; c++)
        {
            char ch = cells[c].Grapheme![0];
            if (!char.IsAsciiLetterOrDigit(ch) && ch != '_')
            {
                symbol = true;
                break;
            }
        }

        if (!symbol)
        {
            return false;
        }

        var fonts = _fonts!;
        var fontStyle = StyleOf(cells[start].Flags);
        var resolved = fonts.Resolve(cells[start].Grapheme![0], fontStyle, emoji: false);
        if (resolved.Kind != GlyphSourceKind.Face || resolved.Face == null || !resolved.Face.HasLigatures)
        {
            return false;
        }

        var face = resolved.Face;
        int count = end - start;
        EnsureCodepoints(count);
        for (int c = start; c < end; c++)
        {
            char ch = cells[c].Grapheme![0];
            var rc = fonts.Resolve(ch, fontStyle, emoji: false);
            if (rc.Kind != GlyphSourceKind.Face || !ReferenceEquals(rc.Face, face))
            {
                return false; // a sprite or fallback glyph inside: draw cell by cell
            }

            _codepoints[c - start] = ch;
        }

        var shaped = _engine.Shaper.Shape(face, m.PixelSize, _codepoints.AsSpan(0, count), ligatures: true);
        var glyphs = _engine.Shaper.Glyphs(in shaped);
        int cw = m.CellWidth;

        for (int c = start; c < end; c++)
        {
            EmitDecorationsUnder(ref list, in cells[c], c * cw, y, 1, in m, in style);
        }

        int lastCluster = -1;
        float pen = 0;
        for (int i = 0; i < glyphs.Length; i++)
        {
            ref readonly var g = ref glyphs[i];
            int cluster = Math.Clamp(g.Cluster, 0, count - 1);
            if (cluster != lastCluster)
            {
                pen = 0;
                lastCluster = cluster;
            }

            ref readonly var cell = ref cells[start + cluster];
            EmitGlyph(ref list, in resolved, g.Glyph, (start + cluster) * cw, y, pen + g.XOffset, g.YOffset, 1,
                Pack(cell.Fg, style.ForegroundOpacity), Pack(cell.Bg, 1f), in style);
            pen += g.XAdvance;
        }

        for (int c = start; c < end; c++)
        {
            EmitDecorationsOver(ref list, in cells[c], c * cw, y, 1, in m, in style);
        }

        return true;
    }

    /// <summary>Emits one cell's glyph(s) in <paramref name="color"/>.</summary>
    private void EmitCell(ref InstanceList list, in FrameCell cell, int x, int y, int span, uint color, uint bg, in GridStyle style)
    {
        var g = cell.Grapheme;
        if (g == null || (cell.Flags & CellFlags.Invisible) != 0 || (g.Length == 1 && g[0] == ' '))
        {
            return;
        }

        var fonts = _fonts!;
        var resolved = fonts.ResolveGrapheme(g, StyleOf(cell.Flags), out _);
        switch (resolved.Kind)
        {
            case GlyphSourceKind.Sprite:
                EmitSprite(ref list, FirstCodepoint(g), x, y, span, color, bg, in style);
                return;

            case GlyphSourceKind.Face:
                break;

            default:
                return; // blank, or waiting for a system font
        }

        var face = resolved.Face!;
        int n = Decode(g);
        int baseCount = CountBase(n);
        if (baseCount <= 1)
        {
            // One base codepoint (plus perhaps a variation selector): a direct cmap lookup.
            int cp = _codepoints[0];
            uint glyph = 0;
            if (n == 2 && _codepoints[1] is 0xFE0E or 0xFE0F)
            {
                glyph = Native.FontStack.fs_face_variation_glyph(face.Handle, (uint)cp, (uint)_codepoints[1]);
            }

            if (glyph == 0)
            {
                glyph = face.GlyphFor(cp);
            }

            EmitGlyph(ref list, in resolved, glyph, x, y, 0, 0, span, color, bg, in style);
            return;
        }

        // A real cluster (combining marks, ZWJ sequence, flag, keycap): shape it.
        var shaped = _engine.Shaper.Shape(face, fonts.Metrics.PixelSize, _codepoints.AsSpan(0, n), ligatures: true);
        var glyphs = _engine.Shaper.Glyphs(in shaped);
        float pen = 0;
        for (int i = 0; i < glyphs.Length; i++)
        {
            ref readonly var sg = ref glyphs[i];
            EmitGlyph(ref list, in resolved, sg.Glyph, x, y, pen + sg.XOffset, sg.YOffset, span, color, bg, in style);
            pen += sg.XAdvance;
        }
    }

    private void EmitGlyph(ref InstanceList list, in ResolvedFace resolved, uint glyph, int cellX, int rowY, float xOffset, float yOffset,
        int span, uint color, uint bg, in GridStyle style)
    {
        var m = _fonts!.Metrics;
        uint flags = style.LinearCorrect ? (uint)GridInstanceFlags.LinearCorrect : 0;

        if (Surface == GridSurface.World)
        {
            var face = resolved.Face!;
            if (resolved.Color)
            {
                var paint = _engine.WorldGlyphs.Get(face, glyph, 0, paint: true);
                if (paint.Valid)
                {
                    EmitWorldColor(ref list, in paint, face, cellX, rowY, span, color, bg, flags);
                    return;
                }
                // Bitmap-only colour font (sbix / CBDT): fall through to the colour atlas.
            }
            else
            {
                var outline = _engine.WorldGlyphs.Get(face, glyph, resolved.GpuStyle, paint: false);
                if (outline.Valid)
                {
                    float s = m.PixelSize / face.UnitsPerEm;
                    float penX = cellX + xOffset;
                    float baseline = rowY + m.Baseline - yOffset;
                    // Synthetic bold and italic are already in the encoded outline (GpuStyle).
                    EmitWorldQuad(ref list, in outline, s, penX, baseline, GridInstanceKind.Outline, color, bg, flags);
                }

                return;
            }
        }

        var a = _screen!.Get(in resolved, glyph, span);
        if (a.IsEmpty)
        {
            return;
        }

        int x0 = cellX + a.OffsetX + (int)MathF.Round(xOffset);
        int y0 = rowY + a.OffsetY - (int)MathF.Round(yOffset);
        bool isColor = a.Atlas == AtlasKind.Color;
        list.Add(new GridInstance
        {
            X0 = x0,
            Y0 = y0,
            X1 = x0 + a.Width,
            Y1 = y0 + a.Height,
            U0 = a.X,
            V0 = a.Y,
            U1 = a.X + a.Width,
            V1 = a.Y + a.Height,
            // Colour glyphs keep their own colours; only the opacity applies.
            Color = isColor ? 0x00FFFFFFu | (color & 0xFF000000u) : color,
            Bg = bg,
            Flags = (uint)(isColor ? GridInstanceKind.Color : GridInstanceKind.Mask) | flags,
        });
    }

    /// <summary>A colour paint glyph, fitted into the cell span and centred, like the screen path.</summary>
    private void EmitWorldColor(ref InstanceList list, in WorldGlyph g, FontFace face, int cellX, int rowY, int span, uint color, uint bg, uint flags)
    {
        var m = _fonts!.Metrics;
        float s = m.PixelSize / face.UnitsPerEm;
        float inkW = g.Width * s;
        float inkH = -g.Height * s;
        float spanW = m.CellWidth * span;
        if (inkW > 0 && inkH > 0)
        {
            s *= MathF.Min(1f, MathF.Min(spanW / inkW, m.CellHeight / inkH));
        }

        // Place the ink box centred in the span: pen and baseline follow from the bearings.
        float left = cellX + (spanW - g.Width * s) / 2f;
        float top = rowY + (m.CellHeight + g.Height * s) / 2f;
        float penX = left - g.XBearing * s;
        float baseline = top + g.YBearing * s;
        EmitWorldQuad(ref list, in g, s, penX, baseline, GridInstanceKind.Paint, color, bg, flags);
    }

    /// <summary>A quad around an hb-gpu glyph's ink box plus a one-pixel margin for anti-aliasing.</summary>
    private static void EmitWorldQuad(ref InstanceList list, in WorldGlyph g, float scale, float penX, float baseline,
        GridInstanceKind kind, uint color, uint bg, uint flags)
    {
        const float margin = 1f;
        float mu = margin / scale;
        float left = penX + g.XBearing * scale;
        float top = baseline - g.YBearing * scale;
        float right = left + g.Width * scale;
        float bottom = top - g.Height * scale;
        list.Add(new GridInstance
        {
            X0 = left - margin,
            Y0 = top - margin,
            X1 = right + margin,
            Y1 = bottom + margin,
            U0 = g.XBearing - mu,
            V0 = g.YBearing + mu,
            U1 = g.XBearing + g.Width + mu,
            V1 = g.YBearing + g.Height - mu,
            Color = color,
            Bg = bg,
            Data = g.Offset,
            Flags = (uint)kind | flags,
        });
    }

    private void EmitSprite(ref InstanceList list, int codepoint, int x, int y, int span, uint color, uint bg, in GridStyle style)
    {
        var m = _fonts!.Metrics;
        uint flags = style.LinearCorrect ? (uint)GridInstanceFlags.LinearCorrect : 0;
        if (Surface == GridSurface.World)
        {
            // Sprite units are pixels x 16, x from the cell's left edge and y up from its bottom edge:
            // the pen sits at the cell's bottom-left with a scale of 1/16, and the quad is the encoded
            // ink box (overhang included) plus the usual margin. Each layer is drawn with its own alpha
            // (shades are solid shapes at 25/50/75 %).
            int layers = Sprites.SpriteFont.LayerCount(codepoint);
            for (int layer = 0; layer < layers; layer++)
            {
                var g = _engine.WorldGlyphs.GetSprite(codepoint, layer, span, m.CellWidth, m.CellHeight, m.Baseline, m.BoxThickness, m.PixelSize);
                if (!g.Valid)
                {
                    continue;
                }

                float alpha = Sprites.SpriteFont.LayerAlpha(codepoint, layer);
                uint layerColor = alpha >= 1f ? color : (color & 0x00FFFFFFu) | ((uint)((color >> 24) * alpha) << 24);
                EmitWorldQuad(ref list, in g, 1f / 16f, x, y + m.CellHeight, GridInstanceKind.Outline, layerColor, bg, flags);
            }

            return;
        }

        var a = _screen!.GetSprite(codepoint, span);
        if (a.IsEmpty)
        {
            return;
        }

        list.Add(new GridInstance
        {
            X0 = x + a.OffsetX,
            Y0 = y + a.OffsetY,
            X1 = x + a.OffsetX + a.Width,
            Y1 = y + a.OffsetY + a.Height,
            U0 = a.X,
            V0 = a.Y,
            U1 = a.X + a.Width,
            V1 = a.Y + a.Height,
            Color = color,
            Bg = bg,
            Flags = (uint)GridInstanceKind.Mask | flags,
        });
    }

    // ---------------------------------------------------------------------------------------------
    // Decorations
    // ---------------------------------------------------------------------------------------------

    private static void EmitDecorationsUnder(ref InstanceList list, in FrameCell cell, int x, int y, int span, in CellMetrics m, in GridStyle style)
    {
        if (cell.Underline == UnderlineStyle.None || (cell.Flags & CellFlags.Invisible) != 0)
        {
            return;
        }

        uint color = Pack(cell.UnderlineColor ?? cell.Fg, style.ForegroundOpacity);
        int x2 = x + m.CellWidth * span;
        int t = m.UnderlineThickness;
        int uy = y + m.UnderlineY;
        int bottom = y + m.CellHeight;
        switch (cell.Underline)
        {
            case UnderlineStyle.Single:
                list.Add(GridInstance.Solid(x, uy, x2, uy + t, color));
                break;

            case UnderlineStyle.Double:
            {
                int top = Math.Min(uy, bottom - 3 * t);
                list.Add(GridInstance.Solid(x, top, x2, top + t, color));
                list.Add(GridInstance.Solid(x, top + 2 * t, x2, top + 3 * t, color));
                break;
            }

            case UnderlineStyle.Dotted:
            {
                // Square dots one thickness wide, one thickness apart, aligned to the grid so
                // neighbouring cells continue the pattern.
                int step = 2 * t;
                int first = x + ((step - (x % step)) % step);
                for (int dx = first; dx + t <= x2; dx += step)
                {
                    list.Add(GridInstance.Solid(dx, uy, dx + t, uy + t, color));
                }

                break;
            }

            case UnderlineStyle.Dashed:
            {
                int cellW = m.CellWidth;
                int dash = Math.Max(1, (cellW * 2 + 2) / 5);
                for (int cx = x; cx < x2; cx += cellW)
                {
                    int d0 = cx + (cellW - dash) / 4;
                    list.Add(GridInstance.Solid(d0, uy, Math.Min(d0 + dash, x2), uy + t, color));
                }

                break;
            }

            case UnderlineStyle.Curly:
            {
                int amplitude = Math.Max(t, (int)MathF.Round(m.CellHeight / 16f));
                int top = Math.Clamp(uy - amplitude, y, bottom - 2 * amplitude - t);
                list.Add(new GridInstance
                {
                    X0 = x,
                    Y0 = top,
                    X1 = x2,
                    Y1 = top + 2 * amplitude + t,
                    U0 = t,
                    V0 = amplitude,
                    Color = color,
                    Bg = color,
                    Flags = (uint)GridInstanceKind.Curly,
                });
                break;
            }
        }
    }

    private static void EmitDecorationsOver(ref InstanceList list, in FrameCell cell, int x, int y, int span, in CellMetrics m, in GridStyle style)
    {
        if ((cell.Flags & (CellFlags.Strikethrough | CellFlags.Overline)) == 0 || (cell.Flags & CellFlags.Invisible) != 0)
        {
            return;
        }

        uint color = Pack(cell.Fg, style.ForegroundOpacity);
        int x2 = x + m.CellWidth * span;
        if ((cell.Flags & CellFlags.Strikethrough) != 0)
        {
            int sy = y + m.StrikethroughY;
            list.Add(GridInstance.Solid(x, sy, x2, sy + m.StrikethroughThickness, color));
        }

        if ((cell.Flags & CellFlags.Overline) != 0)
        {
            int oy = y + m.OverlineY;
            list.Add(GridInstance.Solid(x, oy, x2, oy + m.OverlineThickness, color));
        }
    }

    // ---------------------------------------------------------------------------------------------
    // Kitty graphics images
    // ---------------------------------------------------------------------------------------------

    /// <summary>Takes a copy of the frame's placements when they differ from the last ones seen.</summary>
    private void UpdatePlacements(ImagePlacement[] placements)
    {
        if (ReferenceEquals(placements, _placementsSeen))
        {
            return;
        }

        _placementsSeen = placements;
        if (placements.AsSpan().SequenceEqual(_placements.AsSpan(0, _placementCount)))
        {
            return;
        }

        if (_placements.Length < placements.Length)
        {
            _placements = new ImagePlacement[Math.Max(placements.Length, _placements.Length * 2)];
            _placementOrder = new int[_placements.Length];
        }

        placements.AsSpan().CopyTo(_placements);
        _placementCount = placements.Length;
        _placementStamp++;
    }

    /// <summary>
    /// One quad per visible placement, in its layer, ordered by z (stable: equal z keeps the terminal's
    /// order). The quad is the placement's rendered size scaled from the terminal's cell pixels to the
    /// font's, clipped to the grid with the source crop clipped to match.
    /// </summary>
    private void BuildImages(float gridWidth, float gridHeight, in CellMetrics m, in GridStyle style)
    {
        for (int i = 0; i < _imageLayers.Length; i++)
        {
            _imageLayers[i].Clear();
        }

        int n = _placementCount;
        uint alpha = (uint)Math.Clamp(MathF.Round(255f * style.ForegroundOpacity), 0f, 255f);
        if (n == 0 || alpha == 0)
        {
            return;
        }

        var order = _placementOrder;
        for (int i = 0; i < n; i++)
        {
            int idx = i;
            int z = _placements[i].Z;
            int j = i - 1;
            while (j >= 0 && _placements[order[j]].Z > z)
            {
                order[j + 1] = order[j];
                j--;
            }

            order[j + 1] = idx;
        }

        float cw = m.CellWidth;
        float ch = m.CellHeight;
        uint color = 0x00FFFFFFu | (alpha << 24);
        for (int k = 0; k < n; k++)
        {
            ref readonly var p = ref _placements[order[k]];
            float w = p.PixelWidth > 0 && p.CellPixelWidth > 0 ? p.PixelWidth * cw / p.CellPixelWidth : p.WidthCells * cw;
            float h = p.PixelHeight > 0 && p.CellPixelHeight > 0 ? p.PixelHeight * ch / p.CellPixelHeight : p.HeightCells * ch;
            if (w <= 0f || h <= 0f)
            {
                continue;
            }

            // The kitty X=/Y= offset moves the image within its first cell, in cell pixels scaled to
            // the font's cell like the size (kittybrowser places every changed rectangle this way).
            float ox = p.OffsetX > 0 && p.CellPixelWidth > 0 ? p.OffsetX * cw / p.CellPixelWidth : 0f;
            float oy = p.OffsetY > 0 && p.CellPixelHeight > 0 ? p.OffsetY * ch / p.CellPixelHeight : 0f;
            float x0 = p.Col * cw + ox;
            float y0 = p.Row * ch + oy;
            float x1 = x0 + w;
            float y1 = y0 + h;
            if (x1 <= 0f || y1 <= 0f || x0 >= gridWidth || y0 >= gridHeight)
            {
                continue;
            }

            SourceRange(p.SrcX, p.SrcWidth, p.ImageWidth, out float u0, out float u1);
            SourceRange(p.SrcY, p.SrcHeight, p.ImageHeight, out float v0, out float v1);

            // Clip to the grid; the source rectangle shrinks in proportion.
            float cx0 = MathF.Max(x0, 0f), cy0 = MathF.Max(y0, 0f);
            float cx1 = MathF.Min(x1, gridWidth), cy1 = MathF.Min(y1, gridHeight);
            float du = (u1 - u0) / w, dv = (v1 - v0) / h;
            var quad = new GridInstance
            {
                X0 = cx0,
                Y0 = cy0,
                X1 = cx1,
                Y1 = cy1,
                U0 = u0 + (cx0 - x0) * du,
                V0 = v0 + (cy0 - y0) * dv,
                U1 = u1 - (x1 - cx1) * du,
                V1 = v1 - (y1 - cy1) * dv,
                Color = color,
                Bg = 0,
                Data = (uint)p.ImageId,
                Flags = (uint)GridInstanceKind.Image,
            };

            int layer = p.Z < BelowBackgroundZ ? 0 : p.Z < 0 ? 1 : 2;
            _imageLayers[layer].Add(in quad);
        }
    }

    /// <summary>A source crop as a normalised [t0, t1] range; the whole image when the size is unknown.</summary>
    private static void SourceRange(int offset, int length, int size, out float t0, out float t1)
    {
        if (size <= 0)
        {
            t0 = 0f;
            t1 = 1f;
            return;
        }

        offset = Math.Clamp(offset, 0, size);
        int end = length > 0 ? Math.Min(size, offset + length) : size;
        t0 = offset / (float)size;
        t1 = Math.Max(offset, end) / (float)size;
    }

    // ---------------------------------------------------------------------------------------------
    // Cursor
    // ---------------------------------------------------------------------------------------------

    private void BuildCursor(TerminalFrame frame, in GridStyle style)
    {
        _tail.Clear();
        var cursor = frame.Cursor;
        if (_cursorRow < 0 || (cursor.Blinking && !style.CursorBlinkOn && style.Focused))
        {
            return;
        }

        var m = _fonts!.Metrics;
        var row = frame.RowData[_cursorRow];
        int col = _cursorCol;
        ref readonly var cell = ref row.Cells[col];
        int span = cell.Width == CellWidth.Wide ? 2 : 1;
        int x = col * m.CellWidth;
        int y = _cursorRow * m.CellHeight;
        int x2 = x + m.CellWidth * span;
        int y2 = y + m.CellHeight;
        uint color = Pack(frame.Colors.Cursor, style.ForegroundOpacity);
        int t = Math.Max(1, m.CursorThickness);
        var shape = style.Focused ? cursor.Shape : CursorShape.BlockHollow;
        switch (shape)
        {
            case CursorShape.Block:
                _tail.Add(GridInstance.Solid(x, y, x2, y2, color));
                // The character under a block cursor is redrawn in the background colour.
                EmitCell(ref _tail, in cell, x, y, span, Pack(frame.Colors.DefaultBackground, style.ForegroundOpacity), Pack(frame.Colors.Cursor, 1f), in style);
                break;

            case CursorShape.BlockHollow:
                _tail.Add(GridInstance.Solid(x, y, x2, y + t, color));
                _tail.Add(GridInstance.Solid(x, y2 - t, x2, y2, color));
                _tail.Add(GridInstance.Solid(x, y + t, x + t, y2 - t, color));
                _tail.Add(GridInstance.Solid(x2 - t, y + t, x2, y2 - t, color));
                break;

            case CursorShape.Bar:
                _tail.Add(GridInstance.Solid(x, y, x + Math.Max(t, (m.CellWidth + 7) / 8), y2, color));
                break;

            case CursorShape.Underline:
            {
                int uy = y + m.UnderlineY;
                _tail.Add(GridInstance.Solid(x, uy, x2, Math.Min(y2, uy + Math.Max(t, m.UnderlineThickness)), color));
                break;
            }
        }
    }

    // ---------------------------------------------------------------------------------------------
    // Helpers
    // ---------------------------------------------------------------------------------------------

    /// <summary>Packs a colour as sRGB RGBA8 with its alpha scaled by <paramref name="opacity"/>.</summary>
    public static uint Pack(RgbaColor c, float opacity)
    {
        uint a = opacity >= 1f ? c.A : (uint)Math.Clamp(c.A * opacity, 0f, 255f);
        return c.R | ((uint)c.G << 8) | ((uint)c.B << 16) | (a << 24);
    }

    private static FontStyle StyleOf(CellFlags flags) =>
        (FontStyle)(((flags & CellFlags.Bold) != 0 ? 1 : 0) | ((flags & CellFlags.Italic) != 0 ? 2 : 0));

    private static int FirstCodepoint(string s) => char.IsHighSurrogate(s[0]) && s.Length > 1 ? char.ConvertToUtf32(s[0], s[1]) : s[0];

    /// <summary>Decodes a grapheme into <see cref="_codepoints"/>; returns the count.</summary>
    private int Decode(string s)
    {
        EnsureCodepoints(s.Length);
        int n = 0;
        for (int i = 0; i < s.Length; i++)
        {
            char c = s[i];
            if (char.IsHighSurrogate(c) && i + 1 < s.Length && char.IsLowSurrogate(s[i + 1]))
            {
                _codepoints[n++] = char.ConvertToUtf32(c, s[i + 1]);
                i++;
            }
            else
            {
                _codepoints[n++] = c;
            }
        }

        return n;
    }

    /// <summary>Codepoints in the decoded grapheme that are not variation selectors.</summary>
    private int CountBase(int n)
    {
        int count = 0;
        for (int i = 0; i < n; i++)
        {
            int cp = _codepoints[i];
            if (cp is < 0xFE00 or > 0xFE0F)
            {
                count++;
            }
        }

        return count;
    }

    private void EnsureCodepoints(int n)
    {
        if (_codepoints.Length < n)
        {
            _codepoints = new int[Math.Max(n, _codepoints.Length * 2)];
        }
    }

    private sealed class RowCache
    {
        public InstanceList Bg = new(8);
        public InstanceList Fg = new(64);
        public bool Valid;
        public long Version;
        public int SelectionStart;
        public int SelectionEnd;
        public int CursorCol;
    }

    private readonly record struct GlobalKey(
        FontSet? Fonts,
        int FontVersion,
        int MaskGeneration,
        int ColorGeneration,
        int GpuGeneration,
        GridStyle Style,
        int Cols,
        RgbaColor DefaultBackground,
        RgbaColor DefaultForeground);

    private readonly record struct ImageKey(long PlacementStamp, int CellWidth, int CellHeight, int Cols, int Rows, float Opacity);

    private readonly record struct CursorKey(int X, int Y, bool Visible, CursorShape Shape, bool Blinking, bool BlinkOn, bool Focused, long RowVersion, RgbaColor Color, long Stamp);
}

/// <summary>A growable list of instances that keeps its array between frames.</summary>
internal struct InstanceList
{
    private GridInstance[] _items;

    public InstanceList(int capacity)
    {
        _items = new GridInstance[Math.Max(4, capacity)];
        Count = 0;
    }

    public int Count { get; private set; }

    public void Clear() => Count = 0;

    public void Add(in GridInstance instance)
    {
        if (Count == _items.Length)
        {
            Array.Resize(ref _items, _items.Length * 2);
        }

        _items[Count++] = instance;
    }

    public readonly void CopyTo(Span<GridInstance> destination, ref int at)
    {
        _items.AsSpan(0, Count).CopyTo(destination.Slice(at));
        at += Count;
    }
}
