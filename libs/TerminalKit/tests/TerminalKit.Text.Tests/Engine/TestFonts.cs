using TerminalKit.Text.Fonts;

namespace TerminalKit.Text.Tests.Engine;

/// <summary>
/// Font fixtures. TerminalKit ships no fonts itself; the tests borrow the purrTTY mod's bundled ones
/// (mods/purrtty/src/purrTTY.GameMod/TerminalFonts), found by walking up to the repository root.
/// </summary>
internal static class TestFonts
{
    private static readonly Lazy<string?> s_dir = new(() =>
    {
        var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "ManyMods.slnx")))
        {
            dir = dir.Parent;
        }

        string? fonts = dir == null ? null : Path.Combine(dir.FullName, "mods", "purrtty", "src", "purrTTY.GameMod", "TerminalFonts");
        return fonts != null && Directory.Exists(fonts) ? fonts : null;
    });

    public static string Dir => s_dir.Value ?? throw new IgnoreException("purrTTY's bundled fonts are not in this checkout");

    public static string Path_(string file) => Path.Combine(Dir, file);

    /// <summary>A text engine with JetBrains Mono (ligatures, 4 styles), ProFont (regular only), Hack
    /// and the Noto colour emoji fallback; no system fallback unless asked.</summary>
    public static TextEngine Engine(bool systemFallback = false)
    {
        var engine = new TextEngine(new TextEngineOptions { SystemFallback = systemFallback });
        string d = Dir;
        engine.Library.RegisterFamily("JetBrains Mono",
            Path.Combine(d, "JetBrainsMonoNerdFontMono-Regular.iamttf"),
            Path.Combine(d, "JetBrainsMonoNerdFontMono-Bold.iamttf"),
            Path.Combine(d, "JetBrainsMonoNerdFontMono-Italic.iamttf"),
            Path.Combine(d, "JetBrainsMonoNerdFontMono-BoldItalic.iamttf"));
        engine.Library.RegisterFamily("ProFont", Path.Combine(d, "ProFontWindowsNerdFontMono-Regular.iamttf"));
        engine.Library.RegisterFamily("Hack",
            Path.Combine(d, "HackNerdFontMono-Regular.iamttf"),
            Path.Combine(d, "HackNerdFontMono-Bold.iamttf"),
            Path.Combine(d, "HackNerdFontMono-Italic.iamttf"),
            Path.Combine(d, "HackNerdFontMono-BoldItalic.iamttf"));
        engine.Library.AddFallback(Path.Combine(d, "Fallback", "Noto-COLRv1.iamttf"));
        return engine;
    }

    public static FontSetOptions Options(string family = "JetBrains Mono", float px = 16f) => new() { Family = family, PixelSize = px };
}
