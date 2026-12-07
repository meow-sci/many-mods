using System.Text;
using NUnit.Framework;
using PurrTTY.Terminal;
using PurrTTY.Terminal.Ghostty;
using PurrTTY.Terminal.Input;
using TerminalKit.Model;

namespace PurrTTY.Terminal.Tests;

/// <summary>
/// Integration tests for <see cref="GhosttyTerminalSurface"/>. These verify
/// purrtty's integration with libghostty-vt — frame production, theming,
/// selection, OSC sidecar, and input encoding — not the engine's VT behavior
/// itself (which we trust).
/// </summary>
[TestFixture]
public sealed class GhosttyTerminalSurfaceTests
{
    private static GhosttyTerminalSurface NewSurface(int cols = 40, int rows = 10)
        => new(cols, rows);

    private static void WriteText(ITerminalSurface surface, string text)
        => surface.Write(Encoding.UTF8.GetBytes(text));

    private static string RowText(TerminalFrame frame, int row)
    {
        var sb = new StringBuilder();
        var cells = frame.RowData[row].Cells;
        for (int c = 0; c < frame.Cols; c++)
        {
            sb.Append(cells[c].Grapheme ?? " ");
        }

        return sb.ToString().TrimEnd();
    }

    [Test]
    public void Constructor_RaisesTheKittyImageStorageLimit_ForVideoStreams()
    {
        // libghostty-vt defaults the kitty image storage limit to 10 MB — about one frame of the
        // gatOS screen stream at large sizes, so every fixed-id re-transmit would evict the rest
        // of the store. The surface must raise it at construction so the video replace is in-place.
        using var surface = NewSurface();

        Assert.That(surface.EngineTerminal.KittyImageStorageLimit,
            Is.EqualTo(GhosttyTerminalSurface.KittyImageStorageLimitBytes));
        Assert.That(surface.EngineTerminal.KittyImageStorageLimit,
            Is.GreaterThanOrEqualTo(4UL * 1920 * 1920 * 4), "must hold several max-size frames");
    }

    [Test]
    public void Write_ProducesGraphemesAndCursorPosition()
    {
        using var surface = NewSurface();
        WriteText(surface, "hello world");
        var frame = surface.BuildFrame();

        Assert.That(RowText(frame, 0), Is.EqualTo("hello world"));
        Assert.That(frame.Cursor.X, Is.EqualTo(11));
        Assert.That(frame.Cursor.Y, Is.EqualTo(0));
        Assert.That(frame.Cursor.Visible, Is.True);
    }

    [Test]
    public void SetCursorStyle_AppliesAsDefaultAndYieldsToDecscusr()
    {
        using var surface = NewSurface();

        // The setting is the engine *default*: it applies immediately while the
        // app has not chosen a style, so a menu change is visible live.
        surface.SetCursorStyle(CursorShape.Underline, blink: true);
        var frame = surface.BuildFrame();
        Assert.That(frame.Cursor.Shape, Is.EqualTo(CursorShape.Underline));
        Assert.That(frame.Cursor.Blinking, Is.True);

        // An app's explicit DECSCUSR (CSI 6 q = steady bar) wins over the default...
        WriteText(surface, "\x1b[6 q");
        frame = surface.BuildFrame();
        Assert.That(frame.Cursor.Shape, Is.EqualTo(CursorShape.Bar));
        Assert.That(frame.Cursor.Blinking, Is.False);

        // ...and changing the default while overridden must not stomp the app's choice.
        surface.SetCursorStyle(CursorShape.Block, blink: false);
        frame = surface.BuildFrame();
        Assert.That(frame.Cursor.Shape, Is.EqualTo(CursorShape.Bar));

        // DECSCUSR reset (CSI 0 q) returns to the configured default.
        WriteText(surface, "\x1b[0 q");
        frame = surface.BuildFrame();
        Assert.That(frame.Cursor.Shape, Is.EqualTo(CursorShape.Block));
        Assert.That(frame.Cursor.Blinking, Is.False);
    }

    [Test]
    public void EncodeKey_CtrlLetter_LegacyMode_ProducesControlByte()
    {
        using var surface = NewSurface();

        // No app keyboard mode set → legacy encoding. Ctrl+R is the C0 control
        // DC2 (0x12). This guards the legacy path against the unshifted-codepoint
        // change (which must not perturb it).
        Span<byte> buf = stackalloc byte[64];
        int n = surface.EncodeKey(
            new TerminalKeyEvent(TerminalKey.R, KeyAction.Press, KeyModifiers.Ctrl), buf);

        Assert.That(n, Is.EqualTo(1), "Ctrl+R should encode to a single control byte in legacy mode");
        Assert.That(buf[0], Is.EqualTo(0x12), "Ctrl+R legacy encoding is DC2 (0x12)");
    }

    [Test]
    public void EncodeKey_CtrlLetter_KittyMode_ProducesCsiU()
    {
        using var surface = NewSurface();

        // Enable the kitty keyboard protocol (push flags=1, disambiguate) the way
        // an app like atuin does, then tick so the engine applies the mode.
        WriteText(surface, "\x1b[>1u");
        surface.BuildFrame();

        // Regression: under the kitty protocol the encoder builds CSI<code>;<mods>u
        // from the key's unshifted codepoint and has no key.codepoint() fallback.
        // Before the fix this returned zero bytes, silently dropping Ctrl+R.
        Span<byte> buf = stackalloc byte[64];
        int n = surface.EncodeKey(
            new TerminalKeyEvent(TerminalKey.R, KeyAction.Press, KeyModifiers.Ctrl), buf);

        Assert.That(n, Is.GreaterThan(0), "Ctrl+R must not encode to zero bytes under the kitty protocol");
        // 'r' = 114, modifiers = 1 + ctrl(4) = 5 → CSI 114 ; 5 u
        Assert.That(Encoding.ASCII.GetString(buf[..n]), Is.EqualTo("\x1b[114;5u"));
    }

    [Test]
    public void Sgr_ForegroundResolvesToPaletteColor()
    {
        using var surface = NewSurface();
        // Red foreground (SGR 31 → palette index 1), one glyph, reset.
        WriteText(surface, "\x1b[31mX\x1b[0m");
        var frame = surface.BuildFrame();

        var cellFg = frame.RowData[0].Cells[0].Fg;
        Assert.That(cellFg, Is.EqualTo(frame.Colors.Palette[1]),
            "SGR 31 should resolve to ANSI palette index 1 (red).");
        Assert.That(cellFg, Is.Not.EqualTo(frame.Colors.DefaultForeground));
    }

    [Test]
    public void SetTheme_DefaultColorsReflectedInFrame()
    {
        using var surface = NewSurface();
        var theme = new TerminalTheme
        {
            DefaultForeground = new RgbaColor(10, 200, 30),
            DefaultBackground = new RgbaColor(1, 2, 3),
        };
        for (int i = 0; i < 256; i++)
        {
            theme.Palette[i] = new RgbaColor((byte)i, 0, 0);
        }

        surface.SetTheme(theme);
        WriteText(surface, "Z");
        var frame = surface.BuildFrame();

        Assert.That(frame.Colors.DefaultForeground, Is.EqualTo(new RgbaColor(10, 200, 30)));
        Assert.That(frame.Colors.DefaultBackground, Is.EqualTo(new RgbaColor(1, 2, 3)));
        // The 'Z' cell uses default fg (no SGR color set).
        Assert.That(frame.RowData[0].Cells[0].Fg, Is.EqualTo(new RgbaColor(10, 200, 30)));
    }

    [Test]
    public void Sgr_BoldAndItalic_SetCellFlags()
    {
        using var surface = NewSurface();
        // Bold 'B', reset, italic 'I', reset.
        WriteText(surface, "\x1b[1mB\x1b[0m\x1b[3mI\x1b[0m");
        var frame = surface.BuildFrame();

        Assert.That(frame.RowData[0].Cells[0].Flags & CellFlags.Bold, Is.EqualTo(CellFlags.Bold),
            "SGR 1 should set the Bold flag on the cell.");
        Assert.That(frame.RowData[0].Cells[1].Flags & CellFlags.Italic, Is.EqualTo(CellFlags.Italic),
            "SGR 3 should set the Italic flag on the cell.");
    }

    [Test]
    public void Sgr_BackgroundOnBlankCells_PreservedUnderOptimizedReader()
    {
        // Regression guard for the optimized cell reader: it gates the bg/fg
        // reads behind has_styling, so a styled-but-textless cell (a space with a
        // background color) must still carry that background.
        using var surface = NewSurface();
        WriteText(surface, "\x1b[44m   \x1b[0m"); // three spaces, blue background
        var frame = surface.BuildFrame();

        var blue = frame.Colors.Palette[4];
        Assert.That(frame.RowData[0].Cells[0].Bg, Is.EqualTo(blue));
        Assert.That(frame.RowData[0].Cells[2].Bg, Is.EqualTo(blue));
        Assert.That(blue, Is.Not.EqualTo(frame.Colors.DefaultBackground));
    }

    [Test]
    public void EraseToEndOfLine_WithBackground_FillsTrailingCells()
    {
        // htop and friends paint a row by printing text then erasing to the end
        // of the line under a background color. Those trailing cells carry a
        // background but no text (and, as it turns out, has_styling == false), so
        // the reader must not skip their pre-resolved background.
        using var surface = NewSurface(20, 3);
        WriteText(surface, "\x1b[44mMENU\x1b[K");
        var frame = surface.BuildFrame();

        var blue = frame.Colors.Palette[4];
        Assert.That(blue, Is.Not.EqualTo(frame.Colors.DefaultBackground));
        Assert.That(frame.RowData[0].Cells[10].Bg, Is.EqualTo(blue),
            "cells erased to EOL under a background color must retain it");
    }

    [Test]
    public void ReverseVideo_SwapsResolvedForegroundAndBackground()
    {
        // The frontend does not swap on the Inverse flag; it relies on the engine
        // pre-resolving reverse video into the cell's fg/bg, which the reader reads
        // unconditionally. This covers SGR 7 (status bars, selected menu items).
        using var surface = NewSurface();
        var theme = new TerminalTheme
        {
            DefaultForeground = new RgbaColor(200, 200, 200),
            DefaultBackground = new RgbaColor(10, 10, 10),
        };
        for (int i = 0; i < 256; i++)
        {
            theme.Palette[i] = new RgbaColor((byte)i, 0, 0);
        }
        surface.SetTheme(theme);

        WriteText(surface, "N\x1b[7mR\x1b[0m"); // normal 'N', reverse-video 'R'
        var frame = surface.BuildFrame();

        var normal = frame.RowData[0].Cells[0];
        var reverse = frame.RowData[0].Cells[1];

        Assert.That(reverse.Fg, Is.EqualTo(normal.Bg), "reverse video draws the glyph in the background color");
        Assert.That(reverse.Bg, Is.EqualTo(normal.Fg), "reverse video fills the cell in the foreground color");
    }

    [Test]
    public void TrueColorBackground_ResolvesExactRgb()
    {
        // SGR 48;2;r;g;b direct-color background.
        using var surface = NewSurface();
        WriteText(surface, "\x1b[48;2;12;34;56mX\x1b[0m");
        var frame = surface.BuildFrame();

        Assert.That(frame.RowData[0].Cells[0].Bg, Is.EqualTo(new RgbaColor(12, 34, 56)));
    }

    [Test]
    public void ClearScreenWithBackground_FillsBlankCells()
    {
        // ED (CSI 2 J) under a background color performs background-color erase:
        // every cleared cell carries that background even though none have text.
        using var surface = NewSurface(20, 3);
        WriteText(surface, "\x1b[42m\x1b[2J");
        var frame = surface.BuildFrame();

        var green = frame.Colors.Palette[2];
        Assert.That(green, Is.Not.EqualTo(frame.Colors.DefaultBackground));
        Assert.That(frame.RowData[1].Cells[5].Bg, Is.EqualTo(green));
    }

    [Test]
    public void Resize_UpdatesDimensions()
    {
        using var surface = NewSurface(40, 10);
        surface.Resize(80, 24, 8, 16);
        var frame = surface.BuildFrame();

        Assert.That(surface.Cols, Is.EqualTo(80));
        Assert.That(surface.Rows, Is.EqualTo(24));
        Assert.That(frame.Cols, Is.EqualTo(80));
        Assert.That(frame.Rows, Is.EqualTo(24));
    }

    [Test]
    public void SelectAll_ReturnsTextAndMarksRows()
    {
        using var surface = NewSurface();
        WriteText(surface, "alpha beta");
        surface.BuildFrame();

        surface.SelectAll();
        var frame = surface.BuildFrame();

        Assert.That(surface.GetSelectionText(), Does.Contain("alpha beta"));
        Assert.That(frame.RowData[0].HasSelection, Is.True);
    }

    [Test]
    public void HasSelection_TracksSelectionLifecycle()
    {
        // The cheap native probe used by the context menu's enable state — it
        // must agree with the full text-extraction path at every step.
        using var surface = NewSurface();
        WriteText(surface, "alpha beta");
        surface.BuildFrame();

        Assert.That(surface.HasSelection, Is.False);

        surface.SelectAll();
        Assert.That(surface.HasSelection, Is.True);

        surface.ClearSelection();
        Assert.That(surface.HasSelection, Is.False);
    }

    [Test]
    public void SelectWord_SelectsSingleWord()
    {
        using var surface = NewSurface();
        WriteText(surface, "alpha beta gamma");
        surface.BuildFrame();

        surface.SelectWord(new GridPoint(7, 0)); // inside "beta"
        surface.BuildFrame();

        Assert.That(surface.GetSelectionText(), Is.EqualTo("beta"));
    }

    [Test]
    public void BeginExtendSelect_AnchorSurvivesViewportScroll()
    {
        // The drag anchor is pinned to content (a GridRef), so it must stay put
        // when the viewport scrolls between Begin and Extend — exactly what the
        // controller's drag-autoscroll relies on.
        using var surface = NewSurface(20, 3);
        for (int i = 0; i < 10; i++)
        {
            WriteText(surface, i == 9 ? "row09" : $"row{i:00}\r\n");
        }
        surface.BuildFrame();

        surface.ScrollToTop();          // viewport now shows the oldest rows
        surface.BuildFrame();
        surface.BeginSelectCells(new GridPoint(0, 0)); // anchor on "row00"

        surface.ScrollToBottom();       // viewport jumps to the newest rows
        surface.BuildFrame();
        surface.ExtendSelectCells(new GridPoint(4, 2)); // head on "row09"
        surface.BuildFrame();

        var text = surface.GetSelectionText();
        Assert.That(text, Is.Not.Null);
        Assert.That(text, Does.Contain("row00"), "anchor should have stayed pinned to the first row");
        Assert.That(text, Does.Contain("row09"), "selection should extend to the last row");
    }

    [Test]
    public void BeginExtendSelect_AnchorPrunedFromScrollback_StaysValid()
    {
        // The drag anchor is a *tracked* grid ref. When heavy output prunes the
        // anchored page out of scrollback mid-drag, the engine relocates the
        // tracked pin to the oldest surviving content (an untracked anchor
        // would be a dangling page pointer here — corrupt selection or crash).
        // maxScrollback: 0 keeps only the active screen, so the anchor row is
        // reclaimed almost immediately.
        using var surface = new GhosttyTerminalSurface(20, 5, maxScrollback: 0);
        WriteText(surface, "anchor row\r\n");
        surface.BuildFrame();
        surface.BeginSelectCells(new GridPoint(0, 0)); // anchor on "anchor row"

        for (int i = 0; i < 2000; i++)
        {
            WriteText(surface, $"filler line {i}\r\n"); // prunes the anchor's page
        }
        surface.BuildFrame();

        surface.ExtendSelectCells(new GridPoint(4, 2));
        surface.BuildFrame();

        // The drag either ended (anchor discarded) or clamped to surviving
        // content — both are graceful; what matters is the selection (if any)
        // is coherent live content, not garbage from a freed page.
        var text = surface.GetSelectionText();
        if (text is not null)
        {
            Assert.That(text, Does.Contain("filler line"),
                "a pruned anchor must resolve to surviving content");
        }

        // The anchor mechanism re-arms for the next drag.
        surface.BeginSelectCells(new GridPoint(0, 0));
        surface.ExtendSelectCells(new GridPoint(10, 0));
        surface.BuildFrame();
        Assert.That(surface.GetSelectionText(), Is.Not.Null.And.Not.Empty);
    }

    [Test]
    public void Write_BeyondInboxCap_DropsButStaysCoherent()
    {
        // Hidden-terminal scenario: PTY output arrives but nothing ticks
        // BuildFrame. The inbox must cap (MaxInboxBytes) instead of growing without
        // bound, and the surface must stay usable after the drop. A full inbox now
        // drains across a few ticks (MaxBytesPerTick caps one tick's native VT parse;
        // the catch-up branch carries the remainder losslessly).
        using var surface = NewSurface();
        const int cap = GhosttyTerminalSurface.MaxInboxBytes;
        var chunk = new byte[1024 * 1024];
        Array.Fill(chunk, (byte)'x');
        int offeredMiB = cap / (1024 * 1024) + 4;
        for (int i = 0; i < offeredMiB; i++)
        {
            surface.Write(chunk); // 4 MiB more than the cap
        }

        surface.BuildFrame();
        Assert.That(surface.LastFrameStats.BytesConsumed,
            Is.EqualTo(Math.Min(cap, GhosttyTerminalSurface.MaxBytesPerTick)),
            "the first tick drains a full per-tick chunk");

        long consumed = surface.LastFrameStats.BytesConsumed;
        for (int i = 0; i < 16; i++)
        {
            surface.BuildFrame();
            consumed += surface.LastFrameStats.BytesConsumed;
        }

        Assert.That(consumed, Is.LessThanOrEqualTo((long)cap),
            "everything past the cap should have been dropped");

        // Output accepted after the drop still parses correctly (the drop
        // boundary is healed with CAN+ST before new bytes are enqueued).
        WriteText(surface, "\x1b[2J\x1b[Hstill alive");
        var frame = surface.BuildFrame();
        Assert.That(RowText(frame, 0), Is.EqualTo("still alive"));
    }

    [Test]
    public void ExtendSelect_WithoutBegin_IsNoOp()
    {
        using var surface = NewSurface();
        WriteText(surface, "nothing selected");
        surface.BuildFrame();

        surface.ExtendSelectCells(new GridPoint(3, 0));
        surface.BuildFrame();

        Assert.That(surface.GetSelectionText(), Is.Null);
    }

    [Test]
    public void SelectLine_SelectsWholeLine()
    {
        using var surface = NewSurface();
        WriteText(surface, "the whole line here");
        surface.BuildFrame();

        surface.SelectLine(new GridPoint(3, 0));
        surface.BuildFrame();

        Assert.That(surface.GetSelectionText(), Is.EqualTo("the whole line here"));
    }

    [Test]
    public void ClearSelection_RemovesSelection()
    {
        using var surface = NewSurface();
        WriteText(surface, "stuff");
        surface.BuildFrame();
        surface.SelectAll();
        surface.BuildFrame();

        surface.ClearSelection();
        var frame = surface.BuildFrame();

        Assert.That(surface.GetSelectionText(), Is.Null);
        Assert.That(frame.RowData[0].HasSelection, Is.False);
    }

    [Test]
    public void Osc52_RaisesClipboardRequestWithDecodedText()
    {
        using var surface = NewSurface();
        ClipboardRequest? captured = null;
        surface.ClipboardRequested += req => captured = req;

        // base64("hi there") = "aGkgdGhlcmU="
        WriteText(surface, "\x1b]52;c;aGkgdGhlcmU=\x07");
        surface.BuildFrame();

        Assert.That(captured, Is.Not.Null);
        Assert.That(captured!.Target, Is.EqualTo("c"));
        Assert.That(captured.Text, Is.EqualTo("hi there"));
    }

    [Test]
    public void Osc1_RaisesIconNameChanged()
    {
        using var surface = NewSurface();
        string? icon = null;
        surface.IconNameChanged += name => icon = name;

        WriteText(surface, "\x1b]1;myicon\x07");
        surface.BuildFrame();

        Assert.That(icon, Is.EqualTo("myicon"));
    }

    [Test]
    public void Osc52_SplitAcrossWrites_WithStTerminator_Decodes()
    {
        using var surface = NewSurface();
        ClipboardRequest? captured = null;
        surface.ClipboardRequested += req => captured = req;

        // Real PTYs chunk arbitrarily, and tmux/nvim terminate OSC 52 with
        // ST (ESC \) rather than BEL — the sidecar must frame across both.
        WriteText(surface, "\x1b]52;c;aGkg");
        surface.BuildFrame();
        Assert.That(captured, Is.Null, "incomplete sequence must not dispatch");

        WriteText(surface, "dGhlcmU=\x1b\\");
        surface.BuildFrame();

        Assert.That(captured, Is.Not.Null);
        Assert.That(captured!.Text, Is.EqualTo("hi there"));
    }

    [Test]
    public void Osc52_Query_RaisesRequestWithNullText()
    {
        using var surface = NewSurface();
        ClipboardRequest? captured = null;
        surface.ClipboardRequested += req => captured = req;

        // OSC 52 with "?" payload is a clipboard READ request; Text == null
        // signals the query (the reply round-trip is handled by the frontend).
        WriteText(surface, "\x1b]52;c;?\x07");
        surface.BuildFrame();

        Assert.That(captured, Is.Not.Null);
        Assert.That(captured!.Target, Is.EqualTo("c"));
        Assert.That(captured.Text, Is.Null);
    }

    [Test]
    public void Osc52_PayloadPastCap_IsDiscardedNotTruncated()
    {
        using var surface = NewSurface();
        ClipboardRequest? captured = null;
        surface.ClipboardRequested += req => captured = req;

        // An empty target makes the header ("52;;") a multiple of 4 chars, so a
        // payload TRUNCATED at the 64 KiB cap would still be valid base64 — the
        // dangerous case where a silent prefix could replace the clipboard. The
        // sidecar must drop the oversized sequence outright instead.
        string big = Convert.ToBase64String(new byte[80 * 1024]);
        WriteText(surface, $"\x1b]52;;{big}\x07");
        surface.BuildFrame();

        Assert.That(captured, Is.Null, "a truncated OSC 52 must never dispatch a prefix");

        // And the stream must be healthy again afterwards.
        WriteText(surface, "\x1b]52;c;aGkgdGhlcmU=\x07");
        surface.BuildFrame();
        Assert.That(captured, Is.Not.Null);
        Assert.That(captured!.Text, Is.EqualTo("hi there"));
    }

    [Test]
    public void Osc_AbortedByCan_DoesNotDispatch()
    {
        using var surface = NewSurface();
        ClipboardRequest? captured = null;
        surface.ClipboardRequested += req => captured = req;

        // The inbox-overflow heal sequence (CAN + ST, gotcha 18) relies on CAN
        // aborting an open control string: a partial OSC 52 interrupted by a
        // drop must be abandoned, never dispatched with stray bytes inside.
        WriteText(surface, "\x1b]52;c;aGkg");
        WriteText(surface, "\x18\x1b\\");
        surface.BuildFrame();
        Assert.That(captured, Is.Null);

        // Parser is back in ground state: a complete OSC afterwards dispatches.
        WriteText(surface, "\x1b]52;c;aGkgdGhlcmU=\x07");
        surface.BuildFrame();
        Assert.That(captured, Is.Not.Null);
        Assert.That(captured!.Text, Is.EqualTo("hi there"));
    }

    [Test]
    public void TitleChange_RaisesTitleChanged()
    {
        using var surface = NewSurface();
        string? title = null;
        surface.TitleChanged += t => title = t;

        WriteText(surface, "\x1b]0;My Title\x07");
        surface.BuildFrame();

        Assert.That(title, Is.EqualTo("My Title"));
    }

    [Test]
    public void EncodeKey_NamedKeysEncodeWithoutText()
    {
        using var surface = NewSurface();
        surface.BuildFrame();

        Span<byte> buf = stackalloc byte[32];

        // Named keys (Enter/Tab/arrows) encode from Key alone; Text is only for
        // printable input. This mirrors how a frontend must build key events.
        int enter = surface.EncodeKey(new TerminalKeyEvent(TerminalKey.Enter), buf);
        Assert.That(buf[..enter].ToArray(), Is.EqualTo(new[] { (byte)'\r' }));

        int tab = surface.EncodeKey(new TerminalKeyEvent(TerminalKey.Tab), buf);
        Assert.That(buf[..tab].ToArray(), Is.EqualTo(new[] { (byte)'\t' }));

        int up = surface.EncodeKey(new TerminalKeyEvent(TerminalKey.ArrowUp), buf);
        Assert.That(Encoding.ASCII.GetString(buf[..up]), Is.EqualTo("\x1b[A"));
    }

    [Test]
    public void EncodeKey_PrintableUsesText()
    {
        using var surface = NewSurface();
        surface.BuildFrame();

        Span<byte> buf = stackalloc byte[32];
        int n = surface.EncodeKey(new TerminalKeyEvent(TerminalKey.A, KeyAction.Press, text: "a"), buf);

        Assert.That(Encoding.ASCII.GetString(buf[..n]), Is.EqualTo("a"));
    }

    [Test]
    public void EncodeMouse_SgrButtonsMapToWireCodes()
    {
        // Enable normal mouse tracking (1000) + SGR extended encoding (1006). The
        // neutral MouseButton ordering (Left=0/Middle=1/Right=2) is NOT libghostty's
        // (Left=1/Right=2/Middle=3), so the backend must translate — a straight cast
        // would mis-send Left as "unknown" and Middle as "left".
        using var surface = NewSurface(20, 5);
        WriteText(surface, "\x1b[?1000h\x1b[?1006h");
        surface.BuildFrame();
        surface.SetMouseGeometry(160, 80, 8, 16);
        Assert.That(surface.IsMouseTrackingEnabled, Is.True);

        Assert.That(EncodeMouseSgr(surface, MouseAction.Press, MouseButton.Left, 0, 0),
            Is.EqualTo("\x1b[<0;1;1M"), "left press → SGR wire button 0 at cell (1,1)");
        Assert.That(EncodeMouseSgr(surface, MouseAction.Press, MouseButton.Middle, 0, 0),
            Is.EqualTo("\x1b[<1;1;1M"), "middle press → SGR wire button 1");
        Assert.That(EncodeMouseSgr(surface, MouseAction.Press, MouseButton.Right, 0, 0),
            Is.EqualTo("\x1b[<2;1;1M"), "right press → SGR wire button 2");
        Assert.That(EncodeMouseSgr(surface, MouseAction.Release, MouseButton.Left, 0, 0),
            Is.EqualTo("\x1b[<0;1;1m"), "release uses a lowercase 'm' terminator");
    }

    [Test]
    public void EncodeMouse_UsesSurfaceLocalPixels()
    {
        // The encoder converts surface-local pixels (0,0 = grid top-left) to cells,
        // so the frontend must pass mouse-minus-canvas, not screen-global coords.
        using var surface = NewSurface(20, 5);
        WriteText(surface, "\x1b[?1000h\x1b[?1006h");
        surface.BuildFrame();
        surface.SetMouseGeometry(160, 80, 8, 16); // 8×16 cells

        Assert.That(EncodeMouseSgr(surface, MouseAction.Press, MouseButton.Left, 8, 16),
            Is.EqualTo("\x1b[<0;2;2M"), "pixel (8,16) with 8×16 cells is cell (2,2)");
        Assert.That(EncodeMouseSgr(surface, MouseAction.Press, MouseButton.Left, 24, 48),
            Is.EqualTo("\x1b[<0;4;4M"), "pixel (24,48) is cell (4,4)");
    }

    [Test]
    public void EncodeMouse_MotionReportsDragInButtonEventTracking()
    {
        // Button-event tracking (1002) + SGR (1006): a drag (motion with the left
        // button held) must report so apps like nvim update a selection live, not
        // only on release. SGR motion adds 32 to the button code → left (0) + 32 = 32.
        using var surface = NewSurface(20, 5);
        WriteText(surface, "\x1b[?1002h\x1b[?1006h");
        surface.BuildFrame();
        surface.SetMouseGeometry(160, 80, 8, 16);

        Assert.That(EncodeMouseSgr(surface, MouseAction.Motion, MouseButton.Left, 24, 48),
            Is.EqualTo("\x1b[<32;4;4M"), "left-drag motion → SGR button 0+32 at cell (4,4)");
    }

    [Test]
    public void EncodeMouse_MotionWithoutButtonIsDroppedInButtonEventTracking()
    {
        // 1002 reports motion only while a button is held; a no-button hover must
        // produce nothing (the encoder is mode-aware and drops it).
        using var surface = NewSurface(20, 5);
        WriteText(surface, "\x1b[?1002h\x1b[?1006h");
        surface.BuildFrame();
        surface.SetMouseGeometry(160, 80, 8, 16);

        Assert.That(EncodeMouseSgr(surface, MouseAction.Motion, MouseButton.None, 24, 48),
            Is.EqualTo(string.Empty), "no-button hover in 1002 emits no report");
    }

    [Test]
    public void EncodeMouse_MotionDroppedInNormalTracking()
    {
        // Normal tracking (1000) reports presses/releases only — motion offered by
        // the frontend must be dropped by the encoder, never sent to the PTY.
        using var surface = NewSurface(20, 5);
        WriteText(surface, "\x1b[?1000h\x1b[?1006h");
        surface.BuildFrame();
        surface.SetMouseGeometry(160, 80, 8, 16);

        Assert.That(EncodeMouseSgr(surface, MouseAction.Motion, MouseButton.Left, 24, 48),
            Is.EqualTo(string.Empty), "1000 tracking emits no motion report");
    }

    private static string EncodeMouseSgr(ITerminalSurface surface, MouseAction action, MouseButton button, float x, float y)
    {
        var ev = new TerminalMouseEvent { Action = action, Button = button, X = x, Y = y };
        Span<byte> buf = stackalloc byte[32];
        int n = surface.EncodeMouse(ev, buf);
        return Encoding.ASCII.GetString(buf[..n]);
    }

    [Test]
    public void BracketedPaste_WrapsWhenModeEnabled()
    {
        using var surface = NewSurface();
        WriteText(surface, "\x1b[?2004h"); // enable bracketed paste
        surface.BuildFrame();

        Assert.That(surface.IsBracketedPasteEnabled, Is.True);

        var encoded = surface.EncodePaste(Encoding.UTF8.GetBytes("paste"));
        var text = Encoding.ASCII.GetString(encoded);

        Assert.That(text, Does.Contain("paste"));
        Assert.That(text, Does.StartWith("\x1b[200~"));
        Assert.That(text, Does.EndWith("\x1b[201~"));
    }

    [Test]
    public void PtyReply_EmittedForDeviceStatusReport()
    {
        using var surface = NewSurface();
        byte[]? reply = null;
        surface.PtyReply += bytes => reply = bytes;

        // DSR — request cursor position report (CSI 6 n). Engine replies via PTY.
        WriteText(surface, "\x1b[6n");
        surface.BuildFrame();

        Assert.That(reply, Is.Not.Null);
        Assert.That(reply!.Length, Is.GreaterThan(0));
        Assert.That(reply[0], Is.EqualTo((byte)0x1b)); // CSI reply
    }

    [Test]
    public void Generation_AdvancesOnContentChange()
    {
        using var surface = NewSurface();
        WriteText(surface, "a");
        long g1 = surface.BuildFrame().Generation;

        WriteText(surface, "b");
        long g2 = surface.BuildFrame().Generation;

        Assert.That(g2, Is.GreaterThan(g1));
    }

    [Test]
    public void Generation_StableWhenNothingChanges()
    {
        // The engine's dirty tracking must let idle ticks skip the frame
        // rebuild entirely — generation only moves on real changes.
        using var surface = NewSurface();
        WriteText(surface, "hello");
        surface.BuildFrame();

        long g1 = surface.BuildFrame().Generation;
        long g2 = surface.BuildFrame().Generation;
        long g3 = surface.BuildFrame().Generation;

        Assert.That(g2, Is.EqualTo(g1));
        Assert.That(g3, Is.EqualTo(g1));
    }

    [Test]
    public void PartialUpdate_RefreshesDirtyRowAndPreservesCleanRows()
    {
        using var surface = NewSurface();
        WriteText(surface, "first\r\nsecond");
        surface.BuildFrame();

        // Overwrite row 0 only; row 1 is clean in the engine's dirty tracking,
        // so the frame must keep its cached cells for it.
        WriteText(surface, "\x1b[1;1HFIRST");
        var frame = surface.BuildFrame();

        Assert.That(RowText(frame, 0), Is.EqualTo("FIRST"));
        Assert.That(RowText(frame, 1), Is.EqualTo("second"));
    }

    [Test]
    public void Underline_SetsRowDecorationFlag()
    {
        using var surface = NewSurface();
        WriteText(surface, "\x1b[4mU\x1b[0m");
        var frame = surface.BuildFrame();

        Assert.That(frame.RowData[0].Cells[0].Underline, Is.EqualTo(UnderlineStyle.Single));
        Assert.That(frame.RowData[0].HasDecorations, Is.True);
        Assert.That(frame.RowData[1].HasDecorations, Is.False);
    }

    [Test]
    public void GraphemeCluster_ReadAsSingleCellWithWideSpacer()
    {
        using var surface = NewSurface();
        WriteText(surface, "e\u0301 \U0001F44D"); // e + combining acute (cluster), space, thumbs-up (wide)
        var frame = surface.BuildFrame();

        var cells = frame.RowData[0].Cells;
        Assert.That(cells[0].Grapheme, Is.EqualTo("e\u0301"));
        Assert.That(cells[2].Grapheme, Is.EqualTo("\U0001F44D"));
        Assert.That(cells[2].Width, Is.EqualTo(CellWidth.Wide));
        Assert.That(cells[3].Width, Is.EqualTo(CellWidth.Spacer));
    }

    [Test]
    public void SynchronizedOutput_WithholdsPartialFrames()
    {
        using var surface = NewSurface();
        WriteText(surface, "before");
        surface.BuildFrame();

        // App begins a synchronized update (DEC 2026), clears, redraws — the
        // frame must keep showing the last complete state until the mode ends.
        WriteText(surface, "\x1b[?2026h\x1b[2J\x1b[Hafter");
        var held = surface.BuildFrame();
        Assert.That(RowText(held, 0), Is.EqualTo("before"),
            "frame must hold while synchronized output is active");

        WriteText(surface, "\x1b[?2026l");
        var released = surface.BuildFrame();
        Assert.That(RowText(released, 0), Is.EqualTo("after"));
    }

    [Test]
    public void SynchronizedOutput_StuckMode_RendersLiveAfterTimeout()
    {
        using var surface = NewSurface();
        surface.SyncOutputTimeout = TimeSpan.FromMilliseconds(50);

        WriteText(surface, "before");
        surface.BuildFrame();

        // App sets 2026, redraws, and never clears the mode (hung/killed app).
        WriteText(surface, "\x1b[?2026h\x1b[2J\x1b[Hafter");
        Assert.That(RowText(surface.BuildFrame(), 0), Is.EqualTo("before"),
            "frame must hold while the sync pause is within its timeout");

        // Deadline-bounded poll: timeout behavior is the subject under test, so
        // a short polling interval against a generous deadline is required here.
        var deadline = DateTime.UtcNow + TimeSpan.FromSeconds(5);
        while (RowText(surface.BuildFrame(), 0) != "after" && DateTime.UtcNow < deadline)
        {
            Thread.Sleep(5);
        }

        Assert.That(RowText(surface.BuildFrame(), 0), Is.EqualTo("after"),
            "a stuck 2026 mode must stop withholding frames after SyncOutputTimeout");
    }

    [Test]
    public void RawCellLayout_MatchesNativeAccessors()
    {
        // The fast frame reader decodes the packed u64 cell managed-side; this
        // cross-checks the decode against the native accessors so a native pin
        // bump that changes the layout fails loudly here.
        Assert.That(global::Ghostty.Vt.RawCellLayout.Validate(out var error), Is.True, error);
    }

    [Test]
    public void Scrollback_AccumulatesBeyondViewport()
    {
        using var surface = NewSurface(20, 5);
        for (int i = 0; i < 100; i++)
        {
            WriteText(surface, $"line {i}\r\n");
        }

        var frame = surface.BuildFrame();
        // 100 lines into a 5-row viewport leaves at least 95 in scrollback
        // (the engine may keep the partially-scrolled first row on screen).
        Assert.That(frame.Scrollbar.ScrollbackHeight, Is.GreaterThanOrEqualTo(95),
            "100 lines into a 5-row viewport should accumulate ~95 scrollback rows.");
    }

    [Test]
    public void EraseScrollback_Alone_LeavesTheVisibleScreen()
    {
        // ED 3 (CSI 3 J) erases only the scrollback, as in xterm. The game console shell's
        // `clear` once sent nothing else — fine under purrtty's old bespoke emulator, which
        // also blanked the screen for it, but a no-op on screen under libghostty-vt.
        using var surface = NewSurface(20, 5);
        for (int i = 0; i < 20; i++)
        {
            WriteText(surface, $"line {i}\r\n");
        }

        WriteText(surface, "\x1b[3J");
        var frame = surface.BuildFrame();

        Assert.That(frame.Scrollbar.ScrollbackHeight, Is.EqualTo(0), "ED 3 erases the scrollback");
        Assert.That(RowText(frame, 0), Is.Not.Empty, "ED 3 does not touch the visible screen");
    }

    [Test]
    public void FullClearSequence_BlanksScreenAndScrollback_AndHomesTheCursor()
    {
        // What `clear` (ncurses) prints and what GameConsoleShell's `clear` sends:
        // CUP home, ED 2 (screen), ED 3 (scrollback).
        using var surface = NewSurface(20, 5);
        for (int i = 0; i < 20; i++)
        {
            WriteText(surface, $"line {i}\r\n");
        }

        WriteText(surface, "\x1b[H\x1b[2J\x1b[3J> ");
        var frame = surface.BuildFrame();

        Assert.That(frame.Scrollbar.ScrollbackHeight, Is.EqualTo(0), "scrollback erased");
        Assert.That(RowText(frame, 0), Is.EqualTo(">"), "the prompt is the only text, on the top row");
        for (int row = 1; row < frame.Rows; row++)
        {
            Assert.That(RowText(frame, row), Is.Empty, $"row {row} is blank");
        }

        Assert.That((frame.Cursor.X, frame.Cursor.Y), Is.EqualTo((2, 0)), "cursor follows the prompt on the top row");
    }
}
