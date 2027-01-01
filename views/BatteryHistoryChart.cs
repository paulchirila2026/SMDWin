using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using SMDWin.Services;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;
using Color = System.Windows.Media.Color;
using Size = System.Windows.Size;
using FlowDirection = System.Windows.FlowDirection;

namespace SMDWin.Views
{
    /// <summary>The charge of the battery over the last hours or days: the line, its shade, the hours under it and a green line where the
    /// laptop was on the charger.</summary>
    internal sealed class BatteryHistoryChart : FrameworkElement
    {
        private IReadOnlyList<BatteryHistory.Point> _pts = Array.Empty<BatteryHistory.Point>();
        private DateTime _now = DateTime.Now;
        private double _hours = 24;

        public void Show(IReadOnlyList<BatteryHistory.Point> pts, double hours, DateTime now)
        {
            _pts = pts; _hours = hours; _now = now;
            InvalidateVisual();
        }

        protected override Size MeasureOverride(Size s) => new(double.IsInfinity(s.Width) ? 300 : s.Width, double.IsInfinity(s.Height) ? 0 : s.Height);

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 120 || h < 50) return;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
            Brush text = TryFindResource("TextSecondaryBrush") as Brush ?? Brushes.Gray, line = TryFindResource("DataBrush") as Brush ?? Brushes.DodgerBlue,
                  grid = TryFindResource("CardFootLineBrush") as Brush ?? Brushes.DimGray, good = TryFindResource("StatusGoodBrush") as Brush ?? Brushes.Green;
            var face = new Typeface(System.Windows.Documents.TextElement.GetFontFamily(this), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            double dip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            FormattedText T(string s) => new(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, Ui.FontXS, text, dip);

            const double left = 48, foot = 30, top = 8;
            double right = w - 8, bottom = h - foot;
            double X(DateTime t) => left + (right - left) * Math.Clamp(1 - (_now - t).TotalHours / _hours, 0, 1);
            double Y(double p) => bottom - (bottom - top) * p / 100;

            var dots = new Pen(grid, 1) { DashStyle = new DashStyle(new double[] { 2, 4 }, 0) };
            foreach (int p in bottom - top > 70 ? new[] { 0, 50, 100 } : new[] { 0, 100 })
            {
                double y = Math.Round(Y(p)) + 0.5;
                dc.DrawLine(dots, new Point(left, y), new Point(right, y));
                var ft = T($"{p} %");
                dc.DrawText(ft, new Point(left - 8 - ft.Width, y - ft.Height / 2));
            }

            // the hours (or the days), on round times
            double stepH = _hours <= 24 ? (w > 700 ? 3 : 6) : (w > 700 ? 12 : 24);
            var day = _now.Date;
            var nowText = T(MainWindow.PT("now"));
            dc.DrawText(nowText, new Point(right - nowText.Width, bottom + 11));
            for (var t = day.AddHours(Math.Floor((_now - day).TotalHours / stepH) * stepH); t > _now.AddHours(-_hours); t = t.AddHours(-stepH))
            {
                var ft = T(_hours <= 24 || t.Hour != 0 ? t.ToString("HH:mm") : t.ToString("ddd d", LanguageService.UiCulture));
                double x = X(t) - ft.Width / 2;
                if (x < left - 10 || x + ft.Width > right - nowText.Width - 12) continue;
                dc.DrawText(ft, new Point(x, bottom + 11));
            }
            if (_pts.Count < 2) return;

            var fig = new StreamGeometry(); var area = new StreamGeometry();
            using (var c = fig.Open()) using (var a = area.Open())
            {
                c.BeginFigure(new Point(X(_pts[0].T), Y(_pts[0].Pct)), false, false);
                a.BeginFigure(new Point(X(_pts[0].T), bottom), true, true);
                a.LineTo(new Point(X(_pts[0].T), Y(_pts[0].Pct)), false, false);
                foreach (var p in _pts.Skip(1)) { c.LineTo(new Point(X(p.T), Y(p.Pct)), true, true); a.LineTo(new Point(X(p.T), Y(p.Pct)), false, false); }
                a.LineTo(new Point(X(_pts[^1].T), bottom), false, false);
            }
            fig.Freeze(); area.Freeze();
            Color tint = line is SolidColorBrush sb ? sb.Color : Colors.DodgerBlue;
            var shade = new LinearGradientBrush(Color.FromArgb(0x4C, tint.R, tint.G, tint.B), Color.FromArgb(0, tint.R, tint.G, tint.B), 90); shade.Freeze();
            dc.DrawGeometry(shade, null, area);
            dc.DrawGeometry(null, new Pen(line, 2) { LineJoin = PenLineJoin.Round }, fig);
            dc.DrawEllipse(line, null, new Point(X(_pts[^1].T), Y(_pts[^1].Pct)), 4, 4);

            // on the charger: one green line per uninterrupted stretch
            for (int i = 0; i + 1 < _pts.Count; i++)
            {
                if (!_pts[i].Ac) continue;
                int j = i; while (j + 1 < _pts.Count && _pts[j].Ac) j++;
                double x0 = X(_pts[i].T), x1 = X(_pts[j].T);
                if (x1 - x0 >= 1) dc.DrawRoundedRectangle(good, null, new Rect(x0, bottom + 4, x1 - x0, 4), 2, 2);
                i = j;
            }
        }
    }
}
