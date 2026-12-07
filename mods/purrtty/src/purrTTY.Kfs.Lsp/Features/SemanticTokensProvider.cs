// RULE FOR THIS FILE: no game type.

using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using purrTTY.Kfs.Lsp.Documents;
using purrTTY.Kfs.Lsp.Index;
using purrTTY.Kfs.Lsp.Protocol;

namespace purrTTY.Kfs.Lsp.Features;

/// <summary>
/// <c>textDocument/semanticTokens/full</c> for kC: what an editor's syntax highlighter cannot know.
/// The kC text is lexed (comments, strings, characters and numbers skipped; preprocessor lines read
/// for their directive) and each identifier is classified against the same indexes hover uses:
/// <list type="bullet">
///   <item>kFS services (<c>x_*</c> and stock) and library prototypes: <c>function</c> + <c>defaultLibrary</c>;</item>
///   <item>header macros and constants (<c>X_LIGHT_*</c>, <c>&lt;vehicle.h&gt;</c>'s <c>THRUSTER_COUNT</c>): <c>macro</c> + <c>defaultLibrary</c> + <c>readonly</c>;</item>
///   <item>header types: <c>type</c> + <c>defaultLibrary</c>; header objects (<c>sys</c>, <c>commands</c>): <c>variable</c> + <c>defaultLibrary</c>;</item>
///   <item>the document's own <c>#define</c>s: <c>macro</c> (+ <c>declaration</c> where defined);</item>
///   <item>the parameters of a function inside its body: <c>parameter</c>;</item>
///   <item>the project's functions and globals of the last successful build, and any other name
///   followed by <c>(</c>: <c>function</c> / <c>variable</c>;</item>
///   <item>a name after <c>.</c> or <c>-&gt;</c>: <c>property</c>;</item>
///   <item>printf-style conversions inside string literals (<c>%u</c>, <c>%.2f</c>, <c>%%</c>): <c>formatSpecifier</c>.</item>
/// </list>
/// Anything else (locals, keywords, numbers) gets no token, so the editor's own highlighting stays.
/// kASM documents get an empty result (the shipped syntax file covers kASM).
/// </summary>
public sealed partial class SemanticTokensProvider
{
    /// <summary>The token types, in legend order.</summary>
    public static readonly IReadOnlyList<string> TokenTypes = ["type", "parameter", "variable", "property", "enumMember", "function", "macro", "formatSpecifier"];

    /// <summary>The token modifiers, in legend order (bit i is modifier i).</summary>
    public static readonly IReadOnlyList<string> TokenModifiers = ["declaration", "readonly", "defaultLibrary"];

    private const int TType = 0, TParameter = 1, TVariable = 2, TProperty = 3, TFunction = 5, TMacro = 6, TFormat = 7;
    private const int MDeclaration = 1, MReadonly = 2, MDefaultLibrary = 4;

    private static readonly HashSet<string> Keywords = new(StringComparer.Ordinal)
    {
        "auto", "break", "case", "char", "const", "continue", "default", "do", "double", "else", "enum", "extern",
        "float", "for", "goto", "if", "inline", "int", "long", "register", "restrict", "return", "short", "signed",
        "sizeof", "static", "struct", "switch", "typedef", "union", "unsigned", "void", "volatile", "while",
        "_Bool", "bool", "true", "false", "NULL", "__at", "defined",
    };

    /// <summary>Registers the provider on <paramref name="server"/> (advertises <c>semanticTokensProvider</c> with its legend).</summary>
    public static void AddTo(KfsLanguageServer server)
    {
        ArgumentNullException.ThrowIfNull(server);
        var provider = new SemanticTokensProvider();
        server.Features.AddRequest("textDocument/semanticTokens/full", provider.Full, caps => caps["semanticTokensProvider"] = new JsonObject
        {
            ["legend"] = new JsonObject
            {
                ["tokenTypes"] = new JsonArray(TokenTypes.Select(t => (JsonNode)JsonValue.Create(t)).ToArray()),
                ["tokenModifiers"] = new JsonArray(TokenModifiers.Select(t => (JsonNode)JsonValue.Create(t)).ToArray()),
            },
            ["full"] = true,
            ["range"] = false,
        });
    }

    /// <summary>The handler of <c>textDocument/semanticTokens/full</c>.</summary>
    public Task<JsonNode?> Full(LspRequestContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (LspJson.DocumentUri(context.Params) is not { } uri || context.Server.Documents.Get(uri) is not { } document)
            return Task.FromResult<JsonNode?>(new JsonObject { ["data"] = new JsonArray() });
        if (PositionRequest.LanguageOf(document) == SourceLanguage.Kasm)
            return Task.FromResult<JsonNode?>(new JsonObject { ["data"] = new JsonArray() });

        KfsIndex index = KfsIndexCache.For(context.Server.Host);
        ProjectSymbols project = ProjectSymbols.For(context.Server, document.Path);
        List<Token> tokens = Classify(document.Text, name => Library(index, name), name => Project(project, name));
        return Task.FromResult<JsonNode?>(new JsonObject { ["data"] = Encode(document.Lines, tokens, context.Server.Encoding) });
    }

    /// <summary>One token: a UTF-16 range of one line, a type index and a modifier bit set.</summary>
    internal readonly record struct Token(int Line, int Start, int Length, int Type, int Modifiers);

    private static (int Type, int Modifiers)? Library(KfsIndex index, string name) =>
        index.KcNames.TryGetValue(name, out IndexEntry? e) ? e.Kind switch
        {
            EntryKind.Service or EntryKind.Function => (TFunction, MDefaultLibrary),
            EntryKind.Macro or EntryKind.Constant => (TMacro, MDefaultLibrary | MReadonly),
            EntryKind.Type => (TType, MDefaultLibrary),
            EntryKind.Variable => (TVariable, MDefaultLibrary),
            _ => null,
        } : null;

    private static (int Type, int Modifiers)? Project(ProjectSymbols project, string name) =>
        project.Names.TryGetValue(name, out IndexEntry? e) ? e.Kind switch
        {
            EntryKind.ProjectFunction => (TFunction, 0),
            EntryKind.ProjectGlobal => (TVariable, 0),
            _ => null,
        } : null;

    /// <summary>
    /// Lexes kC <paramref name="text"/> and classifies its identifiers (see the type's summary);
    /// <paramref name="library"/> and <paramref name="project"/> resolve names of the headers and of
    /// the last build. Tokens come out in document order, never overlapping, each on one line.
    /// </summary>
    internal static List<Token> Classify(string text, Func<string, (int, int)?> library, Func<string, (int, int)?> project)
    {
        var lines = new LineIndex(text);
        var tokens = new List<Token>();
        var macros = new HashSet<string>(StringComparer.Ordinal);

        // First pass: the document's own #defines, so a use above its definition is a macro too.
        for (int l = 0; l < lines.Count; l++)
        {
            if (DefineLine().Match(lines.Line(l)) is { Success: true } d) macros.Add(d.Groups["name"].Value);
        }

        bool inComment = false;
        int depth = 0;
        HashSet<string>? parameters = null;       // the parameters of the function whose body is open
        HashSet<string>? pending = null;          // the parameters of the last `name(...)` at depth 0
        for (int l = 0; l < lines.Count; l++)
        {
            string line = lines.Line(l);
            int i = 0;
            if (!inComment)
            {
                int first = 0;
                while (first < line.Length && char.IsWhiteSpace(line[first])) first++;
                if (first < line.Length && line[first] == '#')
                {
                    Match pp = Directive().Match(line);
                    string directive = pp.Success ? pp.Groups["directive"].Value : "";
                    if (directive is "include" or "pragma" or "error" or "warning" or "line") continue;
                    i = pp.Success ? pp.Index + pp.Length : line.Length;
                    if (directive == "define" && DefineLine().Match(line) is { Success: true } def)
                    {
                        Group n = def.Groups["name"];
                        tokens.Add(new Token(l, n.Index, n.Length, TMacro, MDeclaration));
                        i = n.Index + n.Length;
                        // Function-like macro parameters: plain text.
                        if (i < line.Length && line[i] == '(')
                        {
                            int close = line.IndexOf(')', i);
                            i = close < 0 ? line.Length : close + 1;
                        }
                    }
                    else if (directive is "ifdef" or "ifndef" or "undef")
                    {
                        while (i < line.Length && char.IsWhiteSpace(line[i])) i++;
                        int s = i;
                        while (i < line.Length && IsIdent(line[i])) i++;
                        if (i > s) tokens.Add(new Token(l, s, i - s, TMacro, MacroModifiers(line[s..i], macros, library)));
                    }
                }
            }

            while (i < line.Length)
            {
                char c = line[i];
                if (inComment)
                {
                    int end = line.IndexOf("*/", i, StringComparison.Ordinal);
                    if (end < 0) { i = line.Length; break; }
                    inComment = false;
                    i = end + 2;
                    continue;
                }
                if (c == '/' && i + 1 < line.Length && line[i + 1] == '/') break;
                if (c == '/' && i + 1 < line.Length && line[i + 1] == '*') { inComment = true; i += 2; continue; }
                if (c == '"')
                {
                    int s = i + 1;
                    i = s;
                    while (i < line.Length && line[i] != '"') i += line[i] == '\\' ? 2 : 1;
                    int e = Math.Min(i, line.Length);
                    foreach (Match f in FormatSpecifier().Matches(line[s..e]))
                        tokens.Add(new Token(l, s + f.Index, f.Length, TFormat, 0));
                    i = e + 1;
                    continue;
                }
                if (c == '\'')
                {
                    i++;
                    while (i < line.Length && line[i] != '\'') i += line[i] == '\\' ? 2 : 1;
                    i++;
                    continue;
                }
                if (char.IsDigit(c) || c == '.' && i + 1 < line.Length && char.IsDigit(line[i + 1]))
                {
                    while (i < line.Length && (IsIdent(line[i]) || line[i] == '.' ||
                        (line[i] is '+' or '-' && i > 0 && line[i - 1] is 'e' or 'E' or 'p' or 'P'))) i++;
                    continue;
                }
                if (c == '{')
                {
                    if (depth == 0 && pending is not null) parameters = pending;
                    pending = null;
                    depth++;
                    i++;
                    continue;
                }
                if (c == '}')
                {
                    depth = Math.Max(0, depth - 1);
                    if (depth == 0) parameters = null;
                    i++;
                    continue;
                }
                if (c == ';' && depth == 0) { pending = null; i++; continue; }
                if (!IsIdentStart(c)) { i++; continue; }

                int start = i;
                while (i < line.Length && IsIdent(line[i])) i++;
                string name = line[start..i];
                if (Keywords.Contains(name)) continue;

                int prev = start - 1;
                while (prev >= 0 && char.IsWhiteSpace(line[prev])) prev--;
                bool member = prev >= 0 && (line[prev] == '.' || prev >= 1 && line[prev] == '>' && line[prev - 1] == '-');
                int next = i;
                while (next < line.Length && char.IsWhiteSpace(line[next])) next++;
                bool call = next < line.Length && line[next] == '(';

                if (member)
                {
                    tokens.Add(new Token(l, start, name.Length, TProperty, 0));
                    continue;
                }
                if (parameters is not null && parameters.Contains(name))
                {
                    tokens.Add(new Token(l, start, name.Length, TParameter, 0));
                    continue;
                }
                if (macros.Contains(name))
                {
                    tokens.Add(new Token(l, start, name.Length, TMacro, 0));
                    continue;
                }
                if (library(name) is { } lib)
                {
                    tokens.Add(new Token(l, start, name.Length, lib.Item1, lib.Item2));
                    continue;
                }
                if (depth == 0 && call)
                {
                    // A function declared or defined here: its parameters are those of its body.
                    pending = Parameters(line, next, lines, l);
                    tokens.Add(new Token(l, start, name.Length, TFunction, MDeclaration));
                    continue;
                }
                if (project(name) is { } own)
                {
                    tokens.Add(new Token(l, start, name.Length, own.Item1, own.Item2));
                    continue;
                }
                if (call) tokens.Add(new Token(l, start, name.Length, TFunction, 0));
            }
        }
        return tokens;
    }

    private static int MacroModifiers(string name, HashSet<string> macros, Func<string, (int, int)?> library) =>
        !macros.Contains(name) && library(name) is { } lib && lib.Item1 == TMacro ? lib.Item2 : 0;

    /// <summary>The parameter names of the list that opens at <paramref name="open"/> (a <c>(</c>), read up to its <c>)</c>, possibly on later lines.</summary>
    private static HashSet<string> Parameters(string line, int open, LineIndex lines, int l)
    {
        var text = new System.Text.StringBuilder();
        int depth = 0;
        string current = line;
        int i = open;
        for (int guard = 0; guard < 32; guard++)
        {
            for (; i < current.Length; i++)
            {
                char c = current[i];
                if (c == '(') depth++;
                else if (c == ')' && --depth == 0) return Names(text.ToString());
                if (depth >= 1 && !(depth == 1 && c == '(')) text.Append(c);
            }
            if (++l >= lines.Count) break;
            current = lines.Line(l);
            i = 0;
            text.Append(' ');
        }
        return Names(text.ToString());

        static HashSet<string> Names(string list)
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            foreach (string part in list.Split(','))
            {
                // The declarator's name: the last identifier before any array suffix.
                string p = part;
                int bracket = p.IndexOf('[');
                if (bracket >= 0) p = p[..bracket];
                Match last = LastIdentifier().Match(p);
                if (last.Success && !Keywords.Contains(last.Value) && p.Trim() != last.Value) names.Add(last.Value);
            }
            return names;
        }
    }

    private static bool IsIdentStart(char c) => char.IsAsciiLetter(c) || c == '_';

    private static bool IsIdent(char c) => char.IsAsciiLetterOrDigit(c) || c == '_';

    /// <summary>LSP's relative encoding of <paramref name="tokens"/> (five integers each), columns in the connection's encoding.</summary>
    internal static JsonArray Encode(LineIndex lines, List<Token> tokens, PositionEncoding encoding)
    {
        var data = new JsonArray();
        int prevLine = 0, prevStart = 0;
        foreach (Token t in tokens)
        {
            string text = lines.Line(t.Line);
            int start = PositionMapper.ToCharacter(text, t.Start, encoding);
            int end = PositionMapper.ToCharacter(text, t.Start + t.Length, encoding);
            int deltaLine = t.Line - prevLine;
            data.Add(deltaLine);
            data.Add(deltaLine == 0 ? start - prevStart : start);
            data.Add(end - start);
            data.Add(t.Type);
            data.Add(t.Modifiers);
            prevLine = t.Line;
            prevStart = start;
        }
        return data;
    }

    [GeneratedRegex(@"^\s*#\s*(?<directive>[A-Za-z_]+)")]
    private static partial Regex Directive();

    [GeneratedRegex(@"^\s*#\s*define\s+(?<name>[A-Za-z_][A-Za-z0-9_]*)")]
    private static partial Regex DefineLine();

    [GeneratedRegex(@"%(?:%|[-+#0]*(?:\d+|\*)?(?:\.(?:\d+|\*))?(?:hh|h|ll|l|z|j|t|L)?[diuoxXfFeEgGaAcspn])")]
    private static partial Regex FormatSpecifier();

    [GeneratedRegex(@"[A-Za-z_][A-Za-z0-9_]*(?=[^A-Za-z0-9_]*$)")]
    private static partial Regex LastIdentifier();
}
