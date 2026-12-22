using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using SMDWin.Services;
using Brush = System.Windows.Media.Brush;
using Brushes = System.Windows.Media.Brushes;
using Color = System.Windows.Media.Color;
using Pen = System.Windows.Media.Pen;
using Point = System.Windows.Point;
using FontFamily = System.Windows.Media.FontFamily;

namespace SMDWin.Views.Net
{
    /// <summary>
    /// A small map of the world (land outline from Natural Earth) with the places of a route: points joined in order.
    /// It zooms to the points (with some margin), so a route inside Europe fills the card. Places can be approximate
    /// (a country's centre): those points are drawn hollow. Colours come from the theme on every draw.
    /// </summary>
    internal sealed class WorldMapView : FrameworkElement
    {
        public sealed record MapPoint(double Lat, double Lon, string Label, bool Precise, bool IsEnd = false);

        private static List<Point[]>? _land;
        private static List<Point[]> Land => _land ??= WorldLand.Rings.Split('|', StringSplitOptions.RemoveEmptyEntries)
            .Select(r => r.Split(' ').Select(p => { var xy = p.Split(','); return new Point(int.Parse(xy[0], CultureInfo.InvariantCulture) / 10.0, int.Parse(xy[1], CultureInfo.InvariantCulture) / 10.0); }).ToArray())
            .Select(Unwrap).ToList();

        /// <summary>Russia and Fiji cross the 180° line: in the data the outline jumps from +180 to −180, and drawn as it is that
        /// jump was a line across the whole map (the grey stripes over the Arctic, 22.12). Here the longitude goes on past 180.</summary>
        internal static Point[] Unwrap(Point[] ring)
        {
            var r = new Point[ring.Length];
            double shift = 0;
            for (int i = 0; i < ring.Length; i++)
            {
                if (i > 0) { double d = ring[i].X - ring[i - 1].X; if (d > 180) shift -= 360; else if (d < -180) shift += 360; }
                r[i] = new Point(ring[i].X + shift, ring[i].Y);
            }
            return r;
        }

        private List<MapPoint> _points = new();
        public bool ConnectPoints { get; set; } = true;
        public string EmptyText { get; set; } = "";
        /// <summary>Always the whole world, no zoom to the points (DNS page, S170: the zoom made the map jump and shrink).</summary>
        public bool WholeWorld { get; set; }

        public void SetPoints(IEnumerable<MapPoint> pts) { _points = pts.ToList(); InvalidateVisual(); }

        private Brush Res(string key, Brush fallback) => TryFindResource(key) as Brush ?? fallback;

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            if (w < 40 || h < 40) return;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));

            // the area to show: the points with a margin, at least 36° × 22°; the whole world without points
            double minLon = -170, maxLon = 190, minLat = -50, maxLat = 76;
            if (_points.Count > 0 && !WholeWorld)
            {
                minLon = _points.Min(p => p.Lon); maxLon = _points.Max(p => p.Lon);
                minLat = _points.Min(p => p.Lat); maxLat = _points.Max(p => p.Lat);
                double padLon = Math.Max(8, (maxLon - minLon) * 0.25), padLat = Math.Max(5, (maxLat - minLat) * 0.25);
                minLon -= padLon; maxLon += padLon; minLat -= padLat; maxLat += padLat;
                double cLon = (minLon + maxLon) / 2, cLat = (minLat + maxLat) / 2;
                double spanLon = Math.Max(36, maxLon - minLon), spanLat = Math.Max(22, maxLat - minLat);
                minLon = cLon - spanLon / 2; maxLon = cLon + spanLon / 2; minLat = Math.Max(-80, cLat - spanLat / 2); maxLat = Math.Min(84, cLat + spanLat / 2);
            }
            double midLat = (minLat + maxLat) / 2 * Math.PI / 180;
            double kx = Math.Cos(midLat);                       // degrees of longitude are shorter away from the equator
            double sx = w / ((maxLon - minLon) * kx), sy = h / (maxLat - minLat);
            double s = Math.Min(sx, sy);
            double ox = (w - (maxLon - minLon) * kx * s) / 2, oy = (h - (maxLat - minLat) * s) / 2;
            Point P(double lon, double lat) => new(ox + (lon - minLon) * kx * s, oy + (maxLat - lat) * s);

            dc.PushClip(new RectangleGeometry(new Rect(0, 0, w, h), 4, 4));
            // S171: the land a little stronger (ControlFillBrush was almost invisible on a light card — the map looked pale and small)
            var landBase = (Res("TextSecondaryBrush", Brushes.Gray) as SolidColorBrush)?.Color ?? Colors.Gray;
            var landFill = new SolidColorBrush(Color.FromArgb(46, landBase.R, landBase.G, landBase.B)); landFill.Freeze();
            var landEdge = new Pen(Res("CardFootLineBrush", Brushes.Gray), 0.8); landEdge.Freeze();
            var geo = new StreamGeometry();
            using (var g = geo.Open())
            {
                foreach (var ring in Land)
                {
                    // rings far outside the view are skipped (cheap test on the first point and the bounds of the ring)
                    double rMinLon = ring.Min(p => p.X), rMaxLon = ring.Max(p => p.X), rMinLat = ring.Min(p => p.Y), rMaxLat = ring.Max(p => p.Y);
                    if (rMaxLat < minLat - 5 || rMinLat > maxLat + 5) continue;
                    // the same land once more, a full turn away, when that copy falls inside the view
                    foreach (double turn in new[] { 0.0, -360.0, 360.0 })
                    {
                        if (rMaxLon + turn < minLon - 5 || rMinLon + turn > maxLon + 5) continue;
                        g.BeginFigure(P(ring[0].X + turn, ring[0].Y), true, true);
                        g.PolyLineTo(ring.Skip(1).Select(p => P(p.X + turn, p.Y)).ToList(), true, true);
                    }
                }
            }
            geo.Freeze();
            dc.DrawGeometry(landFill, landEdge, geo);

            var accent = Res("AccentBrush", Brushes.DodgerBlue);
            var text = Res("TextPrimaryBrush", Brushes.White);
            var bg = Res("BgCardBrush", Brushes.Black);
            if (_points.Count == 0)
            {
                if (!string.IsNullOrEmpty(EmptyText))
                {
                    var ft = Text(EmptyText, Res("TextSecondaryBrush", Brushes.Gray), 12);
                    ft.MaxTextWidth = Math.Max(50, w - 40); ft.TextAlignment = TextAlignment.Center;
                    dc.DrawText(ft, new Point(20, h / 2 - ft.Height / 2));
                }
                dc.Pop();
                return;
            }

            if (ConnectPoints && _points.Count > 1)
            {
                var line = new Pen(accent, 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round, LineJoin = PenLineJoin.Round };
                line.Freeze();
                for (int i = 1; i < _points.Count; i++)
                {
                    Point a = P(_points[i - 1].Lon, _points[i - 1].Lat), b = P(_points[i].Lon, _points[i].Lat);
                    if ((a - b).Length < 1) continue;
                    // a gentle arc, like a flight path, so overlapping legs stay apart
                    var mid = new Point((a.X + b.X) / 2, (a.Y + b.Y) / 2 - Math.Min(40, (a - b).Length * 0.18));
                    var arc = new StreamGeometry();
                    using (var g = arc.Open()) { g.BeginFigure(a, false, false); g.QuadraticBezierTo(mid, b, true, true); }
                    arc.Freeze();
                    dc.DrawGeometry(null, line, arc);
                }
            }

            // the points; the same place drawn once, with all its labels joined
            var placed = new List<(Point P, List<string> Labels, bool Precise, bool End)>();
            foreach (var mp in _points)
            {
                var p = P(mp.Lon, mp.Lat);
                var same = placed.FindIndex(x => (x.P - p).Length < 6);
                if (same >= 0) { if (!placed[same].Labels.Contains(mp.Label)) placed[same].Labels.Add(mp.Label);
                                 MergeHopLabels(placed[same].Labels); placed[same] = (placed[same].P, placed[same].Labels, placed[same].Precise || mp.Precise, placed[same].End || mp.IsEnd); }
                else placed.Add((p, new List<string> { mp.Label }, mp.Precise, mp.IsEnd));
            }
            var ring2 = new Pen(bg, 2); ring2.Freeze();
            var bgc = (bg as SolidColorBrush)?.Color ?? Colors.Black;
            var plateBrush = new SolidColorBrush(Color.FromArgb(200, bgc.R, bgc.G, bgc.B)); plateBrush.Freeze();
            var hollow = new Pen(accent, 2); hollow.Freeze();
            foreach (var (p, labels, precise, end) in placed)
            {
                double r = end ? 6.5 : 5;
                if (precise) dc.DrawEllipse(accent, ring2, p, r, r);
                else { dc.DrawEllipse(bg, hollow, p, r, r); }
                var ft = Text(string.Join(" · ", labels), text, 11.5, end ? FontWeights.SemiBold : FontWeights.Normal);
                double lx = p.X + 9, ly = p.Y - ft.Height / 2;
                if (lx + ft.Width > w - 4) lx = p.X - 9 - ft.Width;
                var plate = new Rect(lx - 4, ly - 1, ft.Width + 8, ft.Height + 2);
                dc.DrawRoundedRectangle(plateBrush, null, plate, 3, 3);
                dc.DrawText(ft, new Point(lx, ly));
            }
            dc.Pop();
        }

        /// <summary>"8 · Bucharest", "9 · Bucharest" → "8, 9 · Bucharest".</summary>
        private static void MergeHopLabels(List<string> labels)
        {
            var groups = labels.Select(l => { int i = l.IndexOf(" · ", StringComparison.Ordinal); return i > 0 ? (Num: l[..i], Place: l[(i + 3)..]) : (Num: "", Place: l); })
                               .GroupBy(x => x.Place).ToList();
            var merged = groups.Select(g => g.All(x => x.Num.Length > 0) ? string.Join(", ", g.Select(x => x.Num)) + " · " + g.Key : g.Key).ToList();
            labels.Clear(); labels.AddRange(merged);
        }

        private FormattedText Text(string s, Brush b, double size, FontWeight? weight = null) =>
            new(s, CultureInfo.CurrentUICulture, System.Windows.FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, weight ?? FontWeights.Normal, FontStretches.Normal),
                size, b, VisualTreeHelper.GetDpi(this).PixelsPerDip);
    }

    /// <summary>
    /// The time to each hop of a route as a line: where it climbs is where the delay comes from. The biggest climb is
    /// drawn in the warning colour with its size ("+45 ms"); hops that did not answer leave a gap.
    /// </summary>
    internal sealed class HopChart : FrameworkElement
    {
        private List<(int Hop, double? Ms)> _hops = new();
        public void SetHops(IEnumerable<(int Hop, double? Ms)> hops) { _hops = hops.ToList(); InvalidateVisual(); }

        /// <summary>The biggest increase between two answering hops in a row: (from hop, to hop, +ms), or null.</summary>
        public static (int From, int To, double Delta)? BiggestJump(IReadOnlyList<(int Hop, double? Ms)> hops)
        {
            (int, int, double)? best = null;
            (int Hop, double Ms)? prev = null;
            foreach (var (hop, ms) in hops)
            {
                if (ms is not double v) continue;
                if (prev is { } p && v - p.Ms > (best?.Item3 ?? 0)) best = (p.Hop, hop, v - p.Ms);
                prev = (hop, v);
            }
            return best;
        }

        private Brush Res(string key, Brush fallback) => TryFindResource(key) as Brush ?? fallback;

        protected override void OnRender(DrawingContext dc)
        {
            double w = ActualWidth, h = ActualHeight;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, w, h));
            if (w < 60 || h < 50 || _hops.Count == 0) return;
            double pl = 40, pr = 12, pt = 18, pb = 22;
            double cw = w - pl - pr, ch = h - pt - pb;
            double max = Math.Max(10, _hops.Where(x => x.Ms.HasValue).Select(x => x.Ms!.Value).DefaultIfEmpty(10).Max());
            double nice = max <= 20 ? 20 : max <= 50 ? 50 : max <= 100 ? 100 : max <= 200 ? 200 : Math.Ceiling(max / 100) * 100;
            int n = Math.Max(_hops.Max(x => x.Hop), 2);
            double X(int hop) => pl + (hop - 1) * cw / (n - 1);
            double Y(double ms) => pt + ch - ms / nice * ch;

            var grid = new Pen(Res("CardFootLineBrush", Brushes.Gray), 1); grid.Freeze();
            var sec = Res("TextSecondaryBrush", Brushes.Gray);
            foreach (double v in new[] { 0, nice / 2, nice })
            {
                dc.DrawLine(grid, new Point(pl, Y(v)), new Point(pl + cw, Y(v)));
                var ft = Text($"{v:0} ms", sec, 10.5);
                dc.DrawText(ft, new Point(pl - 6 - ft.Width, Y(v) - ft.Height / 2));
            }
            foreach (var (hop, _) in _hops)
            {
                if (n > 16 && hop % 2 == 0 && hop != n) continue;
                var ft = Text(hop.ToString(CultureInfo.InvariantCulture), sec, 10.5);
                dc.DrawText(ft, new Point(X(hop) - ft.Width / 2, pt + ch + 5));
            }

            var accent = Res("DataBrush", Res("AccentBrush", Brushes.DodgerBlue));
            var warn = Res("StatusWarnBrush", Brushes.Orange);
            var line = new Pen(accent, 2) { LineJoin = PenLineJoin.Round }; line.Freeze();
            var jump = BiggestJump(_hops);
            var warnPen = new Pen(warn, 2.5); warnPen.Freeze();
            var gapPen = new Pen(accent, 1.5) { DashStyle = new DashStyle(new double[] { 2, 3 }, 0) }; gapPen.Freeze();
            (int Hop, double Ms)? prev = null, lastSeen = null;
            foreach (var (hop, ms) in _hops)
            {
                if (ms is not double v) { prev = null; continue; }
                // a dotted line over the hops that did not answer, so the route reads as one line
                if (prev == null && lastSeen is { } ls) dc.DrawLine(gapPen, new Point(X(ls.Hop), Y(ls.Ms)), new Point(X(hop), Y(v)));
                lastSeen = (hop, v);
                if (prev is { } p)
                {
                    bool isJump = jump is { } j && j.From == p.Hop && j.To == hop && j.Delta >= 15;
                    dc.DrawLine(isJump ? warnPen : line, new Point(X(p.Hop), Y(p.Ms)), new Point(X(hop), Y(v)));
                    if (isJump)
                    {
                        var ft = Text($"+{v - p.Ms:0} ms", warn, 11.5, FontWeights.SemiBold);
                        dc.DrawText(ft, new Point((X(p.Hop) + X(hop)) / 2 - ft.Width - 4, (Y(p.Ms) + Y(v)) / 2 - ft.Height));
                    }
                }
                prev = (hop, v);
            }
            var bg = Res("BgCardBrush", Brushes.Black);
            var ringPen = new Pen(bg, 1.5); ringPen.Freeze();
            foreach (var (hop, ms) in _hops)
                if (ms is double v) dc.DrawEllipse(accent, ringPen, new Point(X(hop), Y(v)), 3.5, 3.5);
        }

        private FormattedText Text(string s, Brush b, double size, FontWeight? weight = null) =>
            new(s, CultureInfo.CurrentUICulture, System.Windows.FlowDirection.LeftToRight,
                new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, weight ?? FontWeights.Normal, FontStretches.Normal),
                size, b, VisualTreeHelper.GetDpi(this).PixelsPerDip);
    }
}
