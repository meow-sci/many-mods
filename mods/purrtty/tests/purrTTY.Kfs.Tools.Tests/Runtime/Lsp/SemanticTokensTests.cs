using System.Text.Json.Nodes;
using NUnit.Framework;
using purrTTY.Kfs.Lsp;

namespace purrTTY.Kfs.Tools.Tests.Runtime.Lsp;

/// <summary>
/// kC semantic tokens through the whole server on the game's real tables and headers: services and
/// library functions, header macros and types, the document's own macros, parameters, members, the
/// project's functions and printf-style conversions in strings, in the legend the server advertises.
/// </summary>
[TestFixture]
public sealed class SemanticTokensTests : ToolsRuntimeFixture
{
    private static FeatureSession Bench(string encoding = "utf-16")
    {
        var ws = new TempWorkspace();
        return FeatureSession.Start(ws, KfsLanguageHost.ForBench(Runtime.Tables, ws.Root), encoding);
    }

    private const string Party =
        "#include <kfs.h>\n" +
        "#include <purrtty.h>\n" +
        "#pragma kfs tick_hz 20\n" +
        "#pragma kfs task party rate_hz=20\n" +
        "#define MAX_LIGHTS 32u\n" +
        "/* a comment: x_light_count MAX_LIGHTS */\n" +
        "uint32_t lights[MAX_LIGHTS];\n" +
        "static float clamp01(float v) { return v < 0.0f ? 0.0f : v; }\n" +
        "void party(void)\n" +
        "{\n" +
        "    uint32_t n = x_light_count();\n" +
        "    if (x_light_geti(0u, X_LIGHT_PRESENT) != 0u) { lights[0] = n; }\n" +
        "    float t = clamp01(sys.t_s);\n" +
        "    kfs_logf(\"party: %u lights, %.2f s, 100%%\", n, t);\n" +
        "}\n";

    /// <summary>The tokens decoded as "word=type[+modifier...]", in document order.</summary>
    private static List<string> Decode(FeatureSession s, string uri, string text)
    {
        JsonObject legend = (JsonObject)s.Capabilities["semanticTokensProvider"]!["legend"]!;
        string[] types = legend["tokenTypes"]!.AsArray().Select(t => t!.GetValue<string>()).ToArray();
        string[] modifiers = legend["tokenModifiers"]!.AsArray().Select(t => t!.GetValue<string>()).ToArray();
        JsonNode result = s.Client.Call("textDocument/semanticTokens/full", new JsonObject { ["textDocument"] = new JsonObject { ["uri"] = uri } })!;
        int[] data = result["data"]!.AsArray().Select(d => d!.GetValue<int>()).ToArray();
        Assert.That(data.Length % 5, Is.Zero);
        string[] lines = text.Split('\n');
        var words = new List<string>();
        int line = 0, start = 0;
        for (int i = 0; i < data.Length; i += 5)
        {
            if (data[i] > 0) { line += data[i]; start = data[i + 1]; }
            else start += data[i + 1];
            string word = lines[line].Substring(start, data[i + 2]);
            var mods = modifiers.Where((_, bit) => (data[i + 4] & (1 << bit)) != 0);
            words.Add(string.Join("+", new[] { $"{word}={types[data[i + 3]]}" }.Concat(mods)));
        }
        return words;
    }

    [Test]
    public void Kc_Tokens_Classify_Library_Project_And_Local_Names()
    {
        using FeatureSession s = Bench();
        Assert.That(s.Capabilities["semanticTokensProvider"]?["full"]?.GetValue<bool>(), Is.True);
        string uri = s.Open("x_party/party.c", Party);
        List<string> tokens = Decode(s, uri, Party);

        Assert.That(tokens, Does.Contain("MAX_LIGHTS=macro+declaration"), "the #define");
        Assert.That(tokens, Does.Contain("MAX_LIGHTS=macro"), "a use of the document's macro");
        Assert.That(tokens, Does.Contain("uint32_t=type+defaultLibrary"));
        Assert.That(tokens, Does.Contain("clamp01=function+declaration"));
        Assert.That(tokens, Does.Contain("v=parameter"));
        Assert.That(tokens, Does.Contain("party=function+declaration"));
        Assert.That(tokens, Does.Contain("x_light_count=function+defaultLibrary"), "a purrTTY service");
        Assert.That(tokens, Does.Contain("x_light_geti=function+defaultLibrary"));
        Assert.That(tokens, Does.Contain("kfs_logf=function+defaultLibrary"), "a stock builtin");
        Assert.That(tokens, Does.Contain("X_LIGHT_PRESENT=macro+readonly+defaultLibrary"), "a catalogue constant");
        Assert.That(tokens, Does.Contain("sys=variable+defaultLibrary"));
        Assert.That(tokens, Does.Contain("t_s=property"));
        Assert.That(tokens, Does.Contain("clamp01=function"), "a call of the document's function");
        Assert.That(tokens.Where(t => t.EndsWith("=formatSpecifier", StringComparison.Ordinal)), Is.EqualTo(new[] { "%u=formatSpecifier", "%.2f=formatSpecifier", "%%=formatSpecifier" }));

        Assert.That(tokens.Count(t => t.StartsWith("x_light_count=", StringComparison.Ordinal)), Is.EqualTo(1), "nothing inside a comment");
        Assert.That(tokens.Where(t => t.StartsWith("n=", StringComparison.Ordinal) || t.StartsWith("t=", StringComparison.Ordinal)), Is.Empty, "locals keep the editor's own colour");
        Assert.That(tokens.Count(t => t.StartsWith("party=", StringComparison.Ordinal)), Is.EqualTo(1), "the pragma's task name is not lexed");
    }

    [Test]
    public void Tokens_Use_The_Negotiated_Encoding_And_Kasm_Gets_None()
    {
        const string Text = "#include <purrtty.h>\nvoid f(void) { /* ünï */ x_light_count(); }\n";
        using (FeatureSession s = Bench("utf-8"))
        {
            string uri = s.Open("u.c", Text);
            JsonNode result = s.Client.Call("textDocument/semanticTokens/full", new JsonObject { ["textDocument"] = new JsonObject { ["uri"] = uri } })!;
            int[] data = result["data"]!.AsArray().Select(d => d!.GetValue<int>()).ToArray();
            // f, then x_light_count: its column counts the UTF-8 bytes of ü and ï (two each).
            int col = Text.Split('\n')[1].IndexOf("x_light_count", StringComparison.Ordinal) + 2;
            Assert.That(data[5..8], Is.EqualTo(new[] { 0, col - data[1], "x_light_count".Length }));

            string kasm = s.Open("b.kasm", ".func main\n    halt\n.endfunc\n");
            JsonNode none = s.Client.Call("textDocument/semanticTokens/full", new JsonObject { ["textDocument"] = new JsonObject { ["uri"] = kasm } })!;
            Assert.That(none["data"]!.AsArray(), Is.Empty);
        }
    }
}
