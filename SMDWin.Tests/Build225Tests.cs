using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using SMDWin.Models;
using SMDWin.Services;
using SMDWin.Views;
using Xunit;

namespace SMDWin.Tests
{
    /// <summary>0.4.9.1: what the first three laptops with 0.4.9 showed (28.12).</summary>
    public class Build225Tests
    {
        private static void Sta(Action a)
        {
            Exception? error = null;
            var t = new Thread(() => { try { a(); } catch (Exception ex) { error = ex; } });
            t.SetApartmentState(ApartmentState.STA); t.Start(); t.Join(); Assert.True(error == null, error?.ToString());
        }

        [Fact]
        public void AClickOnAPieceOfText_FindsItsButton() => Sta(() =>
        {
            var text = new TextBlock { Text = "Settings" };
            var grid = new Grid(); grid.Children.Add(text);
            var button = new Button { Content = grid };
            button.Measure(new Size(200, 50)); button.Arrange(new Rect(0, 0, 200, 50));

            Assert.Empty(TreeUp.Pieces(text));                                   // looking does not change the text
            Assert.Empty(LogicalTreeHelper.GetChildren(text).OfType<Inline>());
            var run = (Run)text.Inlines.First();                                 // this does: from now on the text is made of pieces
            Assert.Single(TreeUp.Pieces(text));

            Assert.Throws<InvalidOperationException>(() => System.Windows.Media.VisualTreeHelper.GetParent(run));
            Assert.Same(text, TreeUp.Parent(run));
            DependencyObject? d = run;
            for (int i = 0; d != null && d is not Button && i < 15; i++) d = TreeUp.Parent(d);
            Assert.Same(button, d);
            Assert.Null(TreeUp.Parent(null));
        });

        [Fact]
        public void NoCodeStepsUp_WithTheCallThatFailsOnText()
        {
            string root = AppContext.BaseDirectory;
            while (!File.Exists(Path.Combine(root, "SMDWin.csproj"))) root = Path.GetDirectoryName(root) ?? throw new DirectoryNotFoundException("SMDWin.csproj");
            var bad = new[] { "views", "Services" }.SelectMany(d => Directory.GetFiles(Path.Combine(root, d), "*.cs", SearchOption.AllDirectories))
                .Where(f => Path.GetFileName(f) != "TreeUp.cs" && File.ReadAllText(f).Contains("VisualTreeHelper.GetParent(")).Select(Path.GetFileName).ToList();
            Assert.True(bad.Count == 0, "Use TreeUp.Parent in: " + string.Join(", ", bad));
        }

        [Theory]
        [InlineData(590.01f, "NVIDIA GeForce RTX 4050 Laptop GPU", 0f, null)]
        [InlineData(590.01f, "NVIDIA GeForce RTX 4050 Laptop GPU", null, null)]
        [InlineData(15.3f, "NVIDIA GeForce RTX 4050 Laptop GPU", 0f, 15.3f)]
        [InlineData(70.6f, "NVIDIA GeForce RTX 4050 Laptop GPU", 99f, 70.6f)]
        [InlineData(175f, "NVIDIA GeForce RTX 4090 Laptop GPU", 100f, 175f)]
        [InlineData(590f, "NVIDIA GeForce RTX 5090", 99f, 590f)]
        [InlineData(590f, "NVIDIA GeForce RTX 5090", 0f, null)]
        public void AnImpossiblePower_IsDropped(float watts, string name, float? load, float? expected)
        {
            Assert.Equal(expected, SensorValidation.GpuPower(watts, name, load));
            var s = new TempSnapshot { GpuPowerW = watts, GpuSensorName = name, GpuLoadPct = load };
            SensorValidation.Sanitize(s);
            Assert.Equal(expected, s.GpuPowerW);
        }

        [Fact]
        public void TheTrafficOfVirtualAdapters_IsNotAdded()
        {
            var t = NetworkTrafficSampler.PhysicalTotal(new[]
            {
                new AdapterTrafficEntry { Name = "Wi-Fi", SendKBs = 10, RecvKBs = 100 },
                new AdapterTrafficEntry { Name = "VPN", SendKBs = 9, RecvKBs = 90, IsVirtual = true },
            });
            Assert.Equal((10d, 100d), t);
        }
    }
}
