using purrTTY.Display.Configuration;
using purrTTY.Logging;

namespace purrTTY.Display.Rendering;

/// <summary>
/// The registry of bundled terminal font families (TerminalFonts/*.iamttf beside the assemblies):
/// display names to per-variant font file names. <see cref="TerminalText"/> registers them with the
/// TerminalKit font engine; nothing is loaded into the ImGui atlas.
/// </summary>
public static class PurrTTYFontManager
{
    private static readonly Dictionary<string, FontFamilyDefinition> s_fontRegistry = new();
    private static IReadOnlyList<string>? s_familyNames;
    private static bool s_registryInitialized;

    static PurrTTYFontManager()
    {
        InitializeFontRegistry();
    }

    private static void InitializeFontRegistry()
    {
        if (s_registryInitialized)
        {
            return;
        }

        // Families with all 4 variants.
        RegisterFontFamily("Jet Brains Mono", "JetBrainsMonoNerdFontMono",
            hasBold: true, hasItalic: true, hasBoldItalic: true);
        RegisterFontFamily("Space Mono", "SpaceMonoNerdFontMono",
            hasBold: true, hasItalic: true, hasBoldItalic: true);
        RegisterFontFamily("Hack", "HackNerdFontMono",
            hasBold: true, hasItalic: true, hasBoldItalic: true);

        // Regular-only families (bold/italic fall back to regular).
        RegisterFontFamily("Pro Font", "ProFontWindowsNerdFontMono");
        RegisterFontFamily("Proggy Clean", "ProggyCleanNerdFontMono");
        RegisterFontFamily("Shure Tech Mono", "ShureTechMonoNerdFontMono");
        RegisterFontFamily("Departure Mono", "DepartureMonoNerdFont");

        s_registryInitialized = true;
    }

    private static void RegisterFontFamily(
        string displayName,
        string fontBaseName,
        bool hasBold = false,
        bool hasItalic = false,
        bool hasBoldItalic = false)
    {
        s_fontRegistry[displayName] = new FontFamilyDefinition
        {
            DisplayName = displayName,
            FontBaseName = fontBaseName,
            HasRegular = true,
            HasBold = hasBold,
            HasItalic = hasItalic,
            HasBoldItalic = hasBoldItalic,
        };
    }

    /// <summary>
    /// The font files of a family: its base file name (files are <c>&lt;base&gt;-Regular</c>,
    /// <c>-Bold</c>, <c>-Italic</c>, <c>-BoldItalic</c>) and which styles it ships.
    /// </summary>
    public static bool TryGetFontFiles(string displayName, out string baseName, out bool hasBold, out bool hasItalic, out bool hasBoldItalic)
    {
        if (displayName != null && s_fontRegistry.TryGetValue(displayName, out var definition))
        {
            baseName = definition.FontBaseName;
            hasBold = definition.HasBold;
            hasItalic = definition.HasItalic;
            hasBoldItalic = definition.HasBoldItalic;
            return true;
        }

        baseName = string.Empty;
        hasBold = hasItalic = hasBoldItalic = false;
        return false;
    }

    /// <summary>
    /// Display names of the registered font families. Cached: this is read from
    /// the menu draw path every frame the Font menu is open.
    /// </summary>
    public static IReadOnlyList<string> GetAvailableFontFamilies()
        => s_familyNames ??= s_fontRegistry.Keys.ToList().AsReadOnly();

    /// <summary>
    /// Maps a font-family display name to its per-variant font names, falling
    /// back to the Regular variant for styles the family does not provide (and
    /// to the default family when the name is unknown).
    /// </summary>
    public static TerminalFontConfig CreateFontConfigForFamily(string displayName)
    {
        if (displayName is null || !s_fontRegistry.TryGetValue(displayName, out var definition))
        {
            return TerminalFontConfig.CreateDefault();
        }

        var regularFontName = $"{definition.FontBaseName}-Regular";
        return new TerminalFontConfig
        {
            RegularFontName = regularFontName,
            BoldFontName = definition.HasBold ? $"{definition.FontBaseName}-Bold" : regularFontName,
            ItalicFontName = definition.HasItalic ? $"{definition.FontBaseName}-Italic" : regularFontName,
            BoldItalicFontName = definition.HasBoldItalic ? $"{definition.FontBaseName}-BoldItalic" : regularFontName,
        };
    }
}
