using System.Text.Json.Nodes;
using NUnit.Framework;
using purrTTY.Kfs.ExamplePrograms;
using purrTTY.Kfs.Tools.Tests.Nvim;

namespace purrTTY.Kfs.Tools.Tests.Runtime.Nvim;

/// <summary>
/// kC colours end to end: a real headless Neovim launched as <c>purr nvim</c> launches it, against
/// the in-game server stack, on the shipped party time example. The shipped colour scheme is applied,
/// tree-sitter highlights the buffer with Neovim's C parser, and the server's semantic tokens mark
/// what the parser cannot know; every token class ends up with its own colour.
/// </summary>
[TestFixture]
public sealed class HighlightNeovimTests : ToolsRuntimeFixture
{
    [OneTimeSetUp]
    public void RequireNeovim() => Neovim.RequireOrIgnore();

    private static readonly (string Name, string Needle, int Offset)[] Probes =
    [
        ("service", "x_light_geti(i, X_LIGHT_PRESENT)", 0),
        ("log", "kfs_logf(\"party_time: %u lights", 0),
        ("catalog", "x_light_geti(i, X_LIGHT_PRESENT)", 16),
        ("define", "#define WHEEL_TICKS", 8),
        ("macro", "% WHEEL_TICKS;", 2),
        ("type", "uint32_t i = 0u", 0),
        ("number", "uint32_t i = 0u", 13),
        ("float", "if (x > 1.0f)", 8),
        ("format", "%u lights, %u spot", 0),
        ("string", "party_time: %u lights", 0),
        ("comment", "/* one turn of the colour wheel", 3),
        ("keyword", "if (x_light_geti(i, X_LIGHT_TYPE)", 0),
        ("function", "clamp01(fabsf", 0),
        ("operator", "% WHEEL_TICKS;", 0),
    ];

    private static JsonObject Find(string text, string needle, int offset)
    {
        string[] lines = text.Split('\n');
        int row = Array.FindIndex(lines, l => l.Contains(needle, StringComparison.Ordinal));
        Assert.That(row, Is.GreaterThanOrEqualTo(0), needle);
        return new JsonObject { ["row"] = row, ["col"] = lines[row].IndexOf(needle, StringComparison.Ordinal) + offset };
    }

    [Test]
    public void Party_Time_Gets_A_Colour_For_Every_Token_Class()
    {
        string text = ExampleCatalog.Files["x_party_time/party_time.c"];
        using var sb = new NvimSandbox();
        string root = sb.Dir("Kitten Space Agency/kfs");
        using InGameStack stack = InGameStack.Create(Runtime.Tables, root, sb.Dir("cfg dir"));
        Assert.That(stack.StartService(), Is.True, stack.Core!.Status);
        string file = sb.Write("Kitten Space Agency/kfs/x_party_time/party_time.c", text);

        var probes = new JsonArray(Probes.Select(p =>
        {
            JsonObject at = Find(text, p.Needle, p.Offset);
            at["name"] = p.Name;
            return (JsonNode)at;
        }).ToArray());
        using NvimRun run = sb.Start("highlight", root, file, stack.Endpoint, new { probes },
            configDirectory: stack.ConfigDirectory, pump: stack.Frame);
        JsonObject r = run.Finish();
        Assert.That(r["error"], Is.Null, () => r.ToJsonString());

        Assert.That(r["colors_name"]?.GetValue<string>(), Is.EqualTo("purrtty_kfs"), "purr nvim applies the shipped scheme");
        Assert.That(r["treesitter"]!.GetValue<bool>(), Is.True, () => r.ToJsonString());
        Assert.That(r["filetype"]!.GetValue<string>(), Is.EqualTo("kc"));

        JsonObject p = (JsonObject)r["probes"]!;
        string Group(string name) => p[name]?["group"]?.GetValue<string>() ?? $"<none: {p[name]?.ToJsonString()}>";
        string? Fg(string name) => p[name]?["fg"]?.GetValue<string>();

        Assert.Multiple(() =>
        {
            Assert.That(Group("service"), Is.EqualTo("@lsp.typemod.function.defaultLibrary"));
            Assert.That(Group("log"), Is.EqualTo("@lsp.typemod.function.defaultLibrary"));
            Assert.That(Group("catalog"), Is.EqualTo("@lsp.typemod.macro.defaultLibrary"));
            Assert.That(Group("define"), Is.EqualTo("@lsp.typemod.macro.declaration"));
            Assert.That(Group("macro"), Is.EqualTo("@lsp.type.macro"));
            Assert.That(Group("type"), Is.EqualTo("@lsp.typemod.type.defaultLibrary"));
            Assert.That(Group("number"), Is.EqualTo("@number"));
            Assert.That(Group("float"), Is.EqualTo("@number"), "C's query has no @number.float");
            Assert.That(Group("format"), Is.EqualTo("@lsp.type.formatSpecifier"));
            Assert.That(Group("string"), Is.EqualTo("@string"));
            Assert.That(Group("comment"), Is.EqualTo("@comment"));
            Assert.That(Group("keyword"), Is.EqualTo("@keyword.conditional"));
            Assert.That(Group("function"), Is.EqualTo("@lsp.type.function"));
            Assert.That(Group("operator"), Is.EqualTo("@operator"));
        });

        // One colour per class: services, header constants, own macros, types, numbers, printf
        // conversions, strings, comments, keywords, functions and operators all differ.
        string[] classes = ["service", "catalog", "macro", "type", "number", "format", "string", "comment", "keyword", "function", "operator"];
        var colours = classes.ToDictionary(c => c, Fg);
        Assert.That(colours.Values, Has.None.Null, () => r.ToJsonString());
        Assert.That(colours.Values.Distinct().Count(), Is.EqualTo(classes.Length), () => string.Join(", ", colours.Select(c => $"{c.Key}={c.Value}")));
        Assert.That(Fg("log"), Is.EqualTo(Fg("service")), "every built-in function looks alike");
        Assert.That(Fg("float"), Is.EqualTo(Fg("number")));
    }
}
