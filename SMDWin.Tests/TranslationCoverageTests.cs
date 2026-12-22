using System.Text.Json;
using System.Text.RegularExpressions;
using SMDWin.Services;
using Xunit;

namespace SMDWin.Tests
{
    // Every text written as PT("English text") in the code must have a translation in ro / de / fr:
    // otherwise the screen would silently stay in English in those languages.
    public class TranslationCoverageTests
    {
        internal static string? FindRoot()
        {
            string? dir = AppContext.BaseDirectory;
            while (dir != null && !Directory.Exists(Path.Combine(dir, "Languages"))) dir = Path.GetDirectoryName(dir);
            return dir;
        }

        [Theory]
        [InlineData("ro")]
        [InlineData("de")]
        [InlineData("fr")]
        public void EveryPtText_HasATranslation(string lang)
        {
            string? root = FindRoot();
            if (root == null) return;   // the sources are not next to the test run
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "Languages", lang + ".json")),
                new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            var keys = new HashSet<string>();
            if (doc.RootElement.TryGetProperty(LiteralTexts.Section, out var page))
                foreach (var p in page.EnumerateObject()) keys.Add(p.Name);

            var pt = new Regex("(?:\\bPTs?|_tr)\\(\\s*\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.Compiled);
            var missing = new List<string>();
            foreach (string file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar) ||
                    file.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar) ||
                    file.Contains("SMDWin.Tests")) continue;
                foreach (Match m in pt.Matches(File.ReadAllText(file)))
                {
                    string text = Regex.Unescape(m.Groups[1].Value);
                    if (!LiteralTexts.IsTranslatable(text)) continue;
                    if (!keys.Contains(LiteralTexts.Key(text))) missing.Add(Path.GetFileName(file) + ": " + text);
                }
            }
            Assert.True(missing.Count == 0, lang + " — missing translations:\n" + string.Join("\n", missing.Distinct().Take(30)));
        }

        /// <summary>"Scanned {a}/{b:F1} — {c} open" (as in the source) → "Scanned {0}/{1:F1} — {2} open".</summary>
        internal static string Template(string body)
        {
            var o = new System.Text.StringBuilder();
            int n = 0;
            for (int i = 0; i < body.Length; i++)
            {
                if (body[i] != '{') { o.Append(body[i]); continue; }
                if (i + 1 < body.Length && body[i + 1] == '{') { o.Append("{{"); i++; continue; }
                int depth = 1, par = 0, fmt = -1, j = i + 1; bool quoted = false;
                for (; depth > 0 && j < body.Length; j++)
                {
                    char c = body[j];
                    if (c == '"') quoted = !quoted;
                    else if (quoted) continue;
                    else if (c is '(' or '[') par++;
                    else if (c is ')' or ']') par--;
                    else if (c == '{') depth++;
                    else if (c == '}') depth--;
                    else if (c == ':' && par == 0 && depth == 1 && fmt < 0) fmt = j;
                }
                o.Append('{').Append(n++).Append(fmt > 0 ? body[fmt..(j - 1)] : "").Append('}');
                i = j - 1;
            }
            return o.ToString();
        }

        [Fact]
        public void Template_NumbersTheValues_AndKeepsTheirFormat()
        {
            Assert.Equal("Scanned {0}/{1:F1} — {2} open", Template("Scanned {a}/{b.C(1, 2):F1} — {(x ? 1 : 2)} open"));
            Assert.Equal("no values", Template("no values"));
        }

        /// <summary>b203: the texts with values written as PTF($"…") / TranslateF($"…") are looked up by their template.</summary>
        [Theory]
        [InlineData("ro")]
        [InlineData("de")]
        [InlineData("fr")]
        public void EveryPtfText_HasATranslation_WithTheSameValues(string lang)
        {
            string? root = FindRoot();
            if (root == null) return;
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "Languages", lang + ".json")),
                new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            var page = doc.RootElement.GetProperty(LiteralTexts.Section);
            var call = new Regex("\\b(?:PTF|TranslateF)\\(\\$\"((?:[^\"\\\\{]|\\\\.|\\{\\{|\\{(?:[^\"{}]|\"[^\"]*\"|\\{[^{}]*\\})*\\})*)\"\\)", RegexOptions.Compiled);
            var bad = new List<string>();
            foreach (string file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar) ||
                    file.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar) ||
                    file.Contains("SMDWin.Tests")) continue;
                foreach (Match m in call.Matches(File.ReadAllText(file)))
                {
                    string t = Template(m.Groups[1].Value);
                    if (!LiteralTexts.IsTranslatable(t)) continue;
                    if (!page.TryGetProperty(LiteralTexts.Key(t), out var found)) { bad.Add(Path.GetFileName(file) + ": " + t); continue; }
                    string Values(string s) => string.Join("", Regex.Matches(s, @"\{\d[^}]*\}").Select(x => x.Value).OrderBy(x => x));
                    if (Values(found.GetString() ?? "") != Values(t)) bad.Add(Path.GetFileName(file) + ": other values in " + found.GetString());
                }
            }
            Assert.True(bad.Count == 0, lang + ":\n" + string.Join("\n", bad.Distinct().Take(30)));
        }

        /// <summary>b203: "events.ro.json" was taken by the build for a Romanian satellite resource, so the 210 explanations of the
        /// Event Viewer never reached the program. Everything the program reads from itself must really be inside.</summary>
        [Theory]
        [InlineData("SMDWinBundle/EventDB/events.json")]
        [InlineData("SMDWinBundle/EventDB/events.ro.json")]
        [InlineData("SMDWinBundle/BsodCodes.json")]
        [InlineData("SMDWinBundle/WindowsLifecycle.json")]
        [InlineData("SMDWinBundle/Manual.json")]
        public void EmbeddedData_IsInsideTheProgram(string name)
        {
            using var s = typeof(LiteralTexts).Assembly.GetManifestResourceStream(name);
            Assert.NotNull(s);
        }

        [Fact]
        public void Manual_HasEveryTextInTheFourLanguages()
        {
            using var s = typeof(LiteralTexts).Assembly.GetManifestResourceStream("SMDWinBundle/Manual.json");
            using var doc = JsonDocument.Parse(s!);
            void Four(JsonElement e) { foreach (var l in new[] { "en", "ro", "de", "fr" }) Assert.False(string.IsNullOrWhiteSpace(e.GetProperty(l).GetString()), e.ToString()); }
            int tabs = 0;
            foreach (var tab in doc.RootElement.EnumerateArray())
            {
                tabs++;
                Four(tab.GetProperty("title"));
                Assert.True(FluentIcons.Has(tab.GetProperty("icon").GetString()!), tab.GetProperty("icon").GetString());
                foreach (var sec in tab.GetProperty("sections").EnumerateArray()) { Four(sec.GetProperty("h")); Four(sec.GetProperty("b")); }
            }
            Assert.True(tabs >= 15);
        }

        /// <summary>S174: every LanguageService.S("Section", "Key", …) call — and every one-line helper such as
        /// T(key, fallback) => LanguageService.S("NetTools", key, fallback) — must have its key in ro / de / fr. The DNS page and
        /// the About window had 22 keys missing everywhere, so they stayed in English in every language.</summary>
        [Theory]
        [InlineData("ro")]
        [InlineData("de")]
        [InlineData("fr")]
        public void EverySectionKey_Exists(string lang)
        {
            string? root = FindRoot();
            if (root == null) return;
            using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "Languages", lang + ".json")),
                new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true });
            bool Has(string sec, string key) => doc.RootElement.TryGetProperty(sec, out var o) && o.ValueKind == JsonValueKind.Object && o.TryGetProperty(key, out _);

            var direct = new Regex(@"LanguageService\.S\(\s*""([^""]+)""\s*,\s*""([^""]+)""\s*[,)]", RegexOptions.Compiled);   // not "State" + cap
            var helper = new Regex(@"string\s+(\w+)\(\s*string\s+(\w+)\s*,\s*string\s+\w+\s*\)\s*=>\s*(?:SMDWin\.Services\.)?LanguageService\.S\(\s*""([^""]+)""\s*,\s*\2\b", RegexOptions.Compiled);
            var missing = new List<string>();
            foreach (string file in Directory.EnumerateFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                if (file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar) ||
                    file.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar) ||
                    file.Contains("SMDWin.Tests")) continue;
                string src = File.ReadAllText(file);
                foreach (Match m in direct.Matches(src))
                    if (!Has(m.Groups[1].Value, m.Groups[2].Value)) missing.Add($"{Path.GetFileName(file)}: {m.Groups[1].Value}.{m.Groups[2].Value}");
                foreach (Match h in helper.Matches(src))
                {
                    var call = new Regex(@"(?<![\w.])" + Regex.Escape(h.Groups[1].Value) + @"\(\s*""([^""]+)""\s*,\s*""");
                    foreach (Match c in call.Matches(src))
                        if (!Has(h.Groups[3].Value, c.Groups[1].Value)) missing.Add($"{Path.GetFileName(file)}: {h.Groups[3].Value}.{c.Groups[1].Value}");
                }
            }
            Assert.True(missing.Count == 0, lang + " — keys missing:\n" + string.Join("\n", missing.Distinct().Take(30)));
        }
    }
}
