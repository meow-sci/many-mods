namespace purrTTY.Kfs.Catalog;

/// <summary>
/// <c>&lt;purrtui.h&gt;</c>: plain kC helpers for programs drawing on an in-game PTY (writing
/// literals, numbers, cursor moves and colours; parsing keys, SGR mouse reports, size reports and
/// view tags). Hand-written (<c>Headers/purrtui.h</c>, embedded), registered with
/// <c>&lt;purrtty.h&gt;</c>, which it includes. No services of its own.
/// </summary>
public static class PurrTui
{
    /// <summary>The header's name: <c>#include &lt;purrtui.h&gt;</c>.</summary>
    public const string HeaderName = "purrtui.h";

    /// <summary>The header text, line ends <c>\r\n</c> as the game's headers.</summary>
    public static string Header { get; } = Load();

    private static string Load()
    {
        using Stream stream = typeof(PurrTui).Assembly.GetManifestResourceStream("purrTTY.Kfs.Headers/" + HeaderName)
            ?? throw new InvalidOperationException($"{HeaderName} is not embedded in purrTTY.Kfs");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Replace("\r\n", "\n", StringComparison.Ordinal).Replace("\n", "\r\n", StringComparison.Ordinal);
    }
}
