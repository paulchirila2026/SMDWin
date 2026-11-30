using System.Text.RegularExpressions;
using Xunit;

namespace SMDWin.Tests
{
    // A resource key written twice in the same dictionary (Styles.xaml, App.xaml…) makes the app close at start-up,
    // before its own log exists (S128: two "AccentSwatchStyle"). Only the top-level keys of each file are compared:
    // keys inside a ControlTemplate's or a control's own resources may repeat legitimately.
    public class XamlDuplicateKeyTests
    {
        private static string? FindRoot()
        {
            string? dir = AppContext.BaseDirectory;
            while (dir != null && !Directory.Exists(Path.Combine(dir, "Languages"))) dir = Path.GetDirectoryName(dir);
            return dir;
        }

        [Fact]
        public void ResourceDictionaries_HaveNoDuplicateTopLevelKeys()
        {
            string? root = FindRoot();
            if (root == null) return;
            var dup = new List<string>();
            foreach (var file in Directory.GetFiles(Path.Combine(root, "views"), "*.xaml").Append(Path.Combine(root, "App.xaml")))
            {
                if (!File.Exists(file)) continue;
                var doc = System.Xml.Linq.XDocument.Load(file);
                if (doc.Root == null || doc.Root.Name.LocalName != "ResourceDictionary") continue;
                var keys = doc.Root.Elements()
                    .Select(e => e.Attributes().FirstOrDefault(a => a.Name.LocalName == "Key")?.Value)
                    .Where(k => k != null).GroupBy(k => k).Where(g => g.Count() > 1).Select(g => Path.GetFileName(file) + ": " + g.Key);
                dup.AddRange(keys!);
            }
            Assert.True(dup.Count == 0, "Duplicate resource keys:\n" + string.Join("\n", dup));
        }
    }
}
