using System.Reflection;
using purrTTY.Logging;
using TerminalKit.Text;
using TerminalKit.Text.Fonts;

namespace purrTTY.Display.Rendering;

/// <summary>
/// purrTTY's one <see cref="TextEngine"/> (TerminalKit): the bundled terminal font families, the colour
/// emoji fallback and the system font search, shared by every 2D window and in-world panel, so each
/// glyph at each size is rasterized once. Created lazily on the render thread; render thread only.
/// </summary>
public static class TerminalText
{
    private static TextEngine? s_engine;
    private static bool s_failed;

    /// <summary>The engine, or null if the fontstack natives could not load (logged once).</summary>
    public static TextEngine? Engine
    {
        get
        {
            if (s_engine != null || s_failed)
            {
                return s_engine;
            }

            try
            {
                s_engine = Create();
                ModLog.Log.Info($"purrTTY text: {FontLibrary.NativeVersion}; families {string.Join(", ", s_engine.Library.FamilyNames)}");
            }
            catch (Exception ex)
            {
                s_failed = true;
                ModLog.Log.Error($"purrTTY text: could not start the font engine ({ex.GetType().Name}: {ex.Message})");
            }

            return s_engine;
        }
    }

    /// <summary>Font-set options for a family display name at a pixel size (physical pixels).</summary>
    public static FontSetOptions Options(string? family, float pixelSize) => new()
    {
        Family = family,
        PixelSize = MathF.Max(4f, MathF.Round(pixelSize * 4f) / 4f),
    };

    /// <summary>
    /// Once per game frame: drops font sets (and their screen glyph caches) that no grid has used for
    /// about a minute, such as the old size after a font-size or DPI change. Never creates the engine.
    /// </summary>
    public static void TrimUnused() => s_engine?.TrimFontSets(unusedFrames: 3600);

    /// <summary>Frees the engine (mod unload).</summary>
    public static void Shutdown()
    {
        s_engine?.Dispose();
        s_engine = null;
    }

    private static TextEngine Create()
    {
        var engine = new TextEngine();
        string? dllDir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location);
        string fontsDir = Path.Combine(dllDir ?? ".", "TerminalFonts");

        // The default family is registered first (FontLibrary falls back to the first family).
        foreach (string family in PurrTTYFontManager.GetAvailableFontFamilies())
        {
            if (!PurrTTYFontManager.TryGetFontFiles(family, out string baseName, out bool bold, out bool italic, out bool boldItalic))
            {
                continue;
            }

            string? regular = FindFile(fontsDir, baseName + "-Regular");
            if (regular == null)
            {
                ModLog.Log.Error($"purrTTY text: no font file for '{family}' ({baseName}-Regular) in {fontsDir}");
                continue;
            }

            engine.Library.RegisterFamily(family, regular,
                bold ? FindFile(fontsDir, baseName + "-Bold") : null,
                italic ? FindFile(fontsDir, baseName + "-Italic") : null,
                boldItalic ? FindFile(fontsDir, baseName + "-BoldItalic") : null);
        }

        // Fallbacks, in search order: a broad monospace Nerd Font for symbols the chosen family
        // lacks, then colour emoji. System fonts (CJK and other scripts) come after these.
        string? symbols = FindFile(fontsDir, "JetBrainsMonoNerdFontMono-Regular");
        if (symbols != null)
        {
            engine.Library.AddFallback(symbols);
        }

        string emoji = Path.Combine(fontsDir, "Fallback", "Noto-COLRv1.iamttf");
        if (File.Exists(emoji))
        {
            engine.Library.AddFallback(emoji);
        }
        else
        {
            ModLog.Log.Error($"purrTTY text: colour emoji font missing ({emoji})");
        }

        return engine;
    }

    private static string? FindFile(string dir, string stem)
    {
        foreach (string ext in s_extensions)
        {
            string path = Path.Combine(dir, stem + ext);
            if (File.Exists(path))
            {
                return path;
            }
        }

        return null;
    }

    private static readonly string[] s_extensions = [".iamttf", ".otf", ".ttf"];
}
