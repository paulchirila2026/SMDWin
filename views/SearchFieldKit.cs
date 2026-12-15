using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SMDWin.Services;
using TextBox = System.Windows.Controls.TextBox;
using Control = System.Windows.Controls.Control;
using Panel = System.Windows.Controls.Panel;
using Border = System.Windows.Controls.Border;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using Brushes = System.Windows.Media.Brushes;
using DockPanel = System.Windows.Controls.DockPanel;
using Application = System.Windows.Application;

namespace SMDWin.Views
{
    /// <summary>
    /// S173: one look for every search box — the sidebar's: a 32 px field with the magnifier on the left, the text and its
    /// hint after it, the accent line under it while typing. The pages had five different boxes (plain, with the hint over a
    /// padded box, wider, narrower). A box built in XAML or in code is wrapped in place: same position, same size rules.
    /// </summary>
    internal static class SearchFieldKit
    {
        private const string MagnifierPath = "F1 M16.1,17.16 A8,8 0 1 1 17.16,16.1 L21.78,20.72 A0.75,0.75 0 1 1 20.72,21.78 Z M17.5,11 A6.5,6.5 0 0 0 4.5,11 A6.5,6.5 0 0 0 17.5,11";

        /// <summary>Wraps <paramref name="box"/> in the common search field. <paramref name="hint"/> is its placeholder, if it
        /// has one; null = the TextBlock drawn over the box in the same cell, when there is one. Safe to call twice.</summary>
        public static void Wrap(TextBox? box, TextBlock? hint = null)
        {
            try
            {
                if (box == null || box.Tag as string == "search-wrapped") return;
                if (box.Parent is not Panel parent) return;
                int index = parent.Children.IndexOf(box);
                if (index < 0) return;

                hint ??= parent.Children.OfType<TextBlock>().FirstOrDefault(t => !t.IsHitTestVisible
                            && Grid.GetRow(t) == Grid.GetRow(box) && Grid.GetColumn(t) == Grid.GetColumn(box));

                var field = new Border
                {
                    HorizontalAlignment = box.HorizontalAlignment,
                    VerticalAlignment = VerticalAlignment.Center,
                    Width = box.Width, MinWidth = box.MinWidth, MaxWidth = box.MaxWidth,
                    Margin = box.Margin,
                    ToolTip = box.ToolTip,
                };
                if (Application.Current?.TryFindResource("SearchFieldBorderStyle") is Style st) field.Style = st;
                Grid.SetRow(field, Grid.GetRow(box)); Grid.SetColumn(field, Grid.GetColumn(box));
                Grid.SetRowSpan(field, Grid.GetRowSpan(box)); Grid.SetColumnSpan(field, Grid.GetColumnSpan(box));
                DockPanel.SetDock(field, DockPanel.GetDock(box));

                parent.Children.RemoveAt(index);
                if (hint != null && hint.Parent is Panel hp) hp.Children.Remove(hint);

                var inner = new Grid();
                inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                inner.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var path = new System.Windows.Shapes.Path { Data = Geometry.Parse(MagnifierPath) };
                path.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, "TextPrimaryBrush");
                var icon = new Viewbox
                {
                    Width = 13, Height = 13, Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Center, Opacity = 0.55,
                    Child = new Canvas { Width = 24, Height = 24, Children = { path } },
                };
                inner.Children.Add(icon);

                if (Application.Current?.TryFindResource("VanillaTextBoxBareStyle") is Style bare) box.Style = bare;
                box.Background = Brushes.Transparent;
                box.BorderThickness = new Thickness(0);
                box.Padding = new Thickness(0);
                box.Margin = new Thickness(0);
                box.Width = double.NaN; box.MinWidth = 0; box.MaxWidth = double.PositiveInfinity; box.Height = double.NaN;
                box.HorizontalAlignment = HorizontalAlignment.Stretch;
                box.VerticalAlignment = VerticalAlignment.Center;
                box.VerticalContentAlignment = VerticalAlignment.Center;
                box.FontSize = Ui.FontS;
                box.FocusVisualStyle = null;
                box.SetResourceReference(Control.ForegroundProperty, "TextPrimaryBrush");
                box.Tag = "search-wrapped";
                Grid.SetColumn(box, 1); Grid.SetRow(box, 0); Grid.SetColumnSpan(box, 1); Grid.SetRowSpan(box, 1);
                inner.Children.Add(box);

                if (hint != null)
                {
                    hint.Margin = new Thickness(0);
                    hint.FontSize = Ui.FontS;
                    hint.Opacity = 1;
                    hint.VerticalAlignment = VerticalAlignment.Center;
                    hint.HorizontalAlignment = HorizontalAlignment.Left;
                    hint.IsHitTestVisible = false;
                    hint.SetResourceReference(TextBlock.ForegroundProperty, "TextSecondaryBrush");
                    Grid.SetColumn(hint, 1); Grid.SetRow(hint, 0);
                    inner.Children.Add(hint);
                }

                field.Child = inner;
                field.MouseLeftButtonDown += (_, _) => box.Focus();
                parent.Children.Insert(index, field);
            }
            catch (Exception ex) { AppLogger.Debug($"SearchFieldKit.Wrap: {ex.Message}"); }
        }
    }
}
