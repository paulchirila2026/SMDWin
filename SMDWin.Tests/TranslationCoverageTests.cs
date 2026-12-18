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
        private static string? FindRoot()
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

            var pt = new Regex("\\bPTs?\\(\\s*\"((?:[^\"\\\\]|\\\\.)*)\"", RegexOptions.Compiled);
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
