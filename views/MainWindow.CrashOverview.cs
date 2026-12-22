using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using SMDWin.Models;
using SMDWin.Services;
using WpfColor = System.Windows.Media.Color;
using Orientation = System.Windows.Controls.Orientation;
using HorizontalAlignment = System.Windows.HorizontalAlignment;
using VerticalAlignment = System.Windows.VerticalAlignment;
using Button = System.Windows.Controls.Button;
using TextBox = System.Windows.Controls.TextBox;
using Brushes = System.Windows.Media.Brushes;
using Panel = System.Windows.Controls.Panel;
using Control = System.Windows.Controls.Control;
using UniformGrid = System.Windows.Controls.Primitives.UniformGrid;
using Expander = System.Windows.Controls.Expander;

namespace SMDWin.Views
{
    /// <summary>
    /// S174 — the BSOD / Crash page, redone after the approved mockup (16.12, items 135–145):
    ///   · the CONCLUSION on top, in words, with how sure it is and up to 3 steps that open the right page;
    ///   · "signs that connect" from the rest of the program (usable RAM, Windows support, unexpected shutdowns, hardware errors);
    ///   · a 30-day timeline with figures — a day can be clicked to see only its incidents;
    ///   · ONE row per incident (minidump + blue screen event + Kernel-Power 41 within 2 minutes), the detail of the one chosen
    ///     on the right: what happened and what to do from the Microsoft knowledge base (Data/BsodCodes.json), technical data folded;
    ///   · the programs that close by themselves apart, folded — they are not system crashes.
    /// The old cards stay in the XAML (hidden): the WinDbg / Minidump buttons and the "other Windows" choice keep working.
    /// </summary>
    public partial class MainWindow
    {
        private Grid? _crashRoot;
        private List<CrashIncidents.Incident> _crashIncidents = new();
        private List<StabilityService.StabilityEvent> _crashEvents = new();
        private List<CrashEntry> _crashDumps = new();
        private DateTime? _crashDayFilter;
        private CrashIncidents.Incident? _crashSelected;
        private StackPanel? _crashListHost, _crashDetailHost, _crashTimelineHost, _crashConclusionHost, _crashSignsHost, _crashAppsHost;
        private TextBlock? _crashListSub;
        private FrameworkElement? _crashCols, _crashConclusionCard;
        private Grid? _crashTimelineGrid;
        private Border? _crashEmpty;

        private static string L(string en, string ro, string de, string fr) => T4(en, ro, de, fr);

        /// <summary>Builds the new layout once, over rows 1–2 of PanelCrash (the old cards are hidden).</summary>
        private void EnsureCrashOverview()
        {
            if (_crashRoot != null || PanelCrash == null) return;
            foreach (UIElement child in PanelCrash.Children)
                if (Grid.GetRow(child) >= 1) child.Visibility = Visibility.Collapsed;

            _crashRoot = new Grid();
            Grid.SetRow(_crashRoot, 1); Grid.SetRowSpan(_crashRoot, 2);
            _crashRoot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _crashRoot.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

            _crashConclusionHost = new StackPanel();
            var conclusionCard = Card(_crashConclusionHost);
            conclusionCard.Margin = new Thickness(0, 0, 0, 12);
            _crashRoot.Children.Add(conclusionCard);
            _crashConclusionCard = conclusionCard;

            // nothing to show: one calm card instead of three empty frames (Paul, 19.12)
            _crashEmpty = new Border { Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch };
            Grid.SetRowSpan(_crashEmpty, 2);
            _crashRoot.Children.Add(_crashEmpty);

            var cols = new Grid();
            Grid.SetRow(cols, 1);
            _crashCols = cols;
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
            cols.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star) });
            _crashRoot.Children.Add(cols);

            // left: signs, timeline (fills the free height), programs
            var left = new Grid();
            left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            left.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 170 });
            left.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _crashSignsHost = new StackPanel();
            var signs = Card(_crashSignsHost); signs.Margin = new Thickness(0, 0, 0, 12);
            left.Children.Add(signs);
            _crashTimelineHost = new StackPanel();
            var tlGrid = new Grid();
            _crashTimelineGrid = tlGrid;
            var timeline = Card(tlGrid); timeline.Margin = new Thickness(0, 0, 0, 12);
            Grid.SetRow(timeline, 1); left.Children.Add(timeline);
            _crashAppsHost = new StackPanel();
            var apps = Card(_crashAppsHost);
            Grid.SetRow(apps, 2); left.Children.Add(apps);
            cols.Children.Add(left);

            // right: the incidents (list on top, the chosen one under it)
            var right = new Grid();
            Grid.SetColumn(right, 2);
            right.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 160 });
            right.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var listPanel = new DockPanel();
            var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
            DockPanel.SetDock(head, Dock.Top);
            head.Children.Add(Txt(L("Incidents", "Incidente", "Vorfälle", "Incidents"), Ui.FontL, "TextPrimaryBrush", true));
            _crashListSub = Txt("", Ui.FontS, "TextSecondaryBrush"); _crashListSub.Margin = new Thickness(10, 2, 0, 0);
            head.Children.Add(_crashListSub);
            listPanel.Children.Add(head);
            _crashListHost = new StackPanel();
            listPanel.Children.Add(new ScrollViewer { Content = _crashListHost, VerticalScrollBarVisibility = ScrollBarVisibility.Auto });
            var listCard = Card(listPanel); listCard.Margin = new Thickness(0, 0, 0, 12);
            right.Children.Add(listCard);
            _crashDetailHost = new StackPanel();
            var detailCard = Card(_crashDetailHost);
            Grid.SetRow(detailCard, 1); right.Children.Add(detailCard);
            cols.Children.Add(right);

            PanelCrash.Children.Add(_crashRoot);
            AddCopyReportButton();
        }

        private void AddCopyReportButton()
        {
            try
            {
                if (BtnReloadCrashes?.Parent is not Panel bar) return;
                var b = new Wpf.Ui.Controls.Button { Content = L("Copy report", "Copiază raportul", "Bericht kopieren", "Copier le rapport"), Appearance = Wpf.Ui.Controls.ControlAppearance.Secondary,
                                                     Margin = new Thickness(8, 0, 0, 4), Padding = new Thickness(12, 6, 12, 6),
                                                     ToolTip = L("The conclusion and every incident, as text — for a client or a forum", "Concluzia și toate incidentele, ca text — pentru client sau un forum", "Fazit und alle Vorfälle als Text", "La conclusion et tous les incidents, en texte") };
                b.Click += (_, _) =>
                {
                    try { System.Windows.Clipboard.SetText(BuildCrashOverviewReport()); ShowToastSuccess(L("Report copied", "Raport copiat", "Bericht kopiert", "Rapport copié")); }
                    catch (Exception ex) { AppLogger.Warning(ex, "Crash report copy"); }
                };
                bar.Children.Insert(Math.Max(0, bar.Children.Count - 1), b);
            }
            catch (Exception ex) { AppLogger.Debug($"Crash copy button: {ex.Message}"); }
        }

        // ── data ──────────────────────────────────────────────────────────────
        private async Task LoadCrashOverviewAsync(List<CrashEntry> dumps)
        {
            EnsureCrashOverview();
            _crashDumps = dumps;
            _crashEvents = new();
            if (!AnalyzedWindows.IsOffline)
            {
                try { _crashEvents = await StabilityService.GetAsync(30); }
                catch (Exception ex) { AppLogger.Warning(ex, "Crash overview: stability"); }
            }
            var raws = new List<CrashIncidents.Raw>();
            foreach (var d in dumps)
                raws.Add(new(d.CrashTime, CrashIncidents.RawKind.Dump, d.KernelInfo?.CodeHex ?? d.StopCode, d.KernelInfo?.CulpritName,
                             d.KernelInfo?.CulpritIsGeneric ?? true, d));
            foreach (var e in _crashEvents)
            {
                switch (e.Kind)
                {
                    case StabilityService.Kind.BlueScreen: raws.Add(new(e.Time, CrashIncidents.RawKind.BlueScreenEvent, e.Detail)); break;
                    case StabilityService.Kind.UnexpectedShutdown:
                        // Kernel-Power 41 with a stop code = it was a blue screen
                        bool withCode = e.Detail.StartsWith("Crash with stop code", StringComparison.Ordinal);
                        raws.Add(new(e.Time, withCode ? CrashIncidents.RawKind.BlueScreenEvent : CrashIncidents.RawKind.UnexpectedShutdown, withCode ? e.Detail : null));
                        break;
                    case StabilityService.Kind.Hardware when e.Title.StartsWith("Fatal", StringComparison.Ordinal):
                        raws.Add(new(e.Time, CrashIncidents.RawKind.HardwareFatal)); break;
                }
            }
            // only the last 30 days on the page (older minidumps stay in the Minidump folder)
            var from = DateTime.Now.AddDays(-30);
            _crashIncidents = CrashIncidents.Build(raws.Where(r => r.Time >= from));
            _crashSelected = _crashIncidents.FirstOrDefault(i => i.BlueScreen) ?? _crashIncidents.FirstOrDefault();
            _crashDayFilter = null;
            RenderCrashOverview();
        }

        private void RenderCrashOverview()
        {
            try
            {
                var v = CrashIncidents.Diagnose(_crashIncidents);
                bool empty = _crashIncidents.Count == 0;
                if (_crashCols != null) _crashCols.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
                if (_crashConclusionCard != null) _crashConclusionCard.Visibility = empty ? Visibility.Collapsed : Visibility.Visible;
                if (_crashEmpty != null)
                {
                    _crashEmpty.Visibility = empty ? Visibility.Visible : Visibility.Collapsed;
                    if (empty) RenderCrashEmpty();
                }
                RenderConclusion(v);
                RenderSigns(v);
                RenderTimeline();
                RenderIncidentList();
                RenderIncidentDetail();
                RenderApps();
                UpdateSidebarBadge("Crash", _crashIncidents.Count(i => i.BlueScreen && (DateTime.Now - i.Time).TotalDays <= 7));
            }
            catch (Exception ex) { AppLogger.Warning(ex, "RenderCrashOverview"); }
        }

        // ── no system crash: one calm card ─────────────────────────────────────
        /// <summary>While the minidumps and the event log are read: one centred card saying so, nothing else.</summary>
        private bool ShowCrashChecking()
        {
            try
            {
                EnsureCrashOverview();
                if (_crashEmpty == null) return false;
                if (_crashCols != null) _crashCols.Visibility = Visibility.Collapsed;
                if (_crashConclusionCard != null) _crashConclusionCard.Visibility = Visibility.Collapsed;
                // a page already drawn (Reload) stays as it is until the new data comes
                if (_crashIncidents.Count > 0 || (_crashEmpty.Visibility == Visibility.Visible && _crashEmpty.Child != null && _crashEmptyShown)) return true;
                var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
                var bar = new System.Windows.Controls.ProgressBar { IsIndeterminate = true, Width = 180, Height = 3, Margin = new Thickness(0, 0, 0, 14) };
                sp.Children.Add(bar);
                var t = Txt(L("Checking blue screens and shutdowns…", "Se verifică ecranele albastre și opririle…", "Bluescreens und Abschaltungen werden geprüft…", "Vérification des écrans bleus et des arrêts…"), Ui.FontL, "TextSecondaryBrush");
                t.HorizontalAlignment = HorizontalAlignment.Center;
                sp.Children.Add(t);
                var card = Card(sp);
                _crashEmpty.Child = card;
                _crashEmpty.Visibility = Visibility.Visible;
                return true;
            }
            catch (Exception ex) { AppLogger.Debug($"ShowCrashChecking: {ex.Message}"); return false; }
        }
        private bool _crashEmptyShown;

        private void RenderCrashEmpty()
        {
            _crashEmptyShown = true;
            var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 20, 0, 20), MaxWidth = 760 };
            var ring = new Border { Width = 64, Height = 64, CornerRadius = new CornerRadius(32), HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 0, 0, 14) };
            ring.SetResourceReference(Border.BackgroundProperty, "StatusGoodBrush");
            var check = new TextBlock { Text = "\uE73E", FontFamily = new System.Windows.Media.FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets"), FontSize = 30, Foreground = Brushes.White,
                                        HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            ring.Child = check;
            sp.Children.Add(ring);
            var h = Txt(L("No blue screens in the last 30 days", "Niciun ecran albastru în ultimele 30 de zile", "Keine Bluescreens in den letzten 30 Tagen", "Aucun écran bleu ces 30 derniers jours"), Ui.FontXXL + 3, "TextPrimaryBrush", true);
            h.HorizontalAlignment = HorizontalAlignment.Center; h.TextAlignment = TextAlignment.Center; h.TextWrapping = TextWrapping.Wrap;
            sp.Children.Add(h);
            var older = _crashDumps.Where(d => d.CrashTime < DateTime.Now.AddDays(-30)).OrderByDescending(d => d.CrashTime).FirstOrDefault();
            // no older blue screen: only "no unexpected shutdowns" (the title already says there are none)
            string lastTxt = older == null ? "" : " · " + L($"Last blue screen: {DateFormatHelper.FormatDate(older.CrashTime)}", $"Ultimul ecran albastru: {DateFormatHelper.FormatDate(older.CrashTime)}", $"Letzter Bluescreen: {DateFormatHelper.FormatDate(older.CrashTime)}", $"Dernier écran bleu : {DateFormatHelper.FormatDate(older.CrashTime)}")
                ;
            var sub = Txt(L("No unexpected shutdowns", "Nicio oprire bruscă", "Keine unerwarteten Abschaltungen", "Aucun arrêt inattendu") + lastTxt, Ui.FontM, "TextSecondaryBrush");
            sub.HorizontalAlignment = HorizontalAlignment.Center; sub.Margin = new Thickness(0, 6, 0, 22);
            sp.Children.Add(sub);
            // the signs, on one row
            var signsCopy = new StackPanel();
            var old = _crashSignsHost; _crashSignsHost = signsCopy;
            RenderSigns(CrashIncidents.Diagnose(_crashIncidents));
            _crashSignsHost = old;
            if (signsCopy.Children.Count > 1 && signsCopy.Children[1] is UniformGrid ug) { signsCopy.Children.RemoveAt(1); ug.Columns = 4; ug.Margin = new Thickness(0); sp.Children.Add(ug); }
            // the programs that close by themselves, open when there are any
            var appsCopy = new StackPanel { Margin = new Thickness(0, 14, 0, 0) };
            var oldA = _crashAppsHost; _crashAppsHost = appsCopy; RenderApps(); _crashAppsHost = oldA;
            if (appsCopy.Children.Count > 0 && appsCopy.Children[0] is Expander ex && ex.IsEnabled) { ex.IsExpanded = true; sp.Children.Add(appsCopy); }
            // the card fills the page and the content sits in its middle; on a short window it scrolls instead (Paul, 19.12)
            var sv = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            var middle = new Grid();
            middle.SetBinding(FrameworkElement.MinHeightProperty, new System.Windows.Data.Binding(nameof(ScrollViewer.ViewportHeight)) { Source = sv });
            middle.Children.Add(sp);
            sv.Content = middle;
            var card = Card(sv);
            _crashEmpty!.Child = card;
        }

        // ── the conclusion ───────────────────────────────────────────────────
        private (string Head, string Detail, string Brush, string Sure) ConclusionText(CrashIncidents.Verdict v)
        {
            string when(DateTime? t) => t is DateTime d ? (d.Date == DateTime.Today ? L("today", "azi", "heute", "aujourd'hui") : DateFormatHelper.FormatDate(d)) : "";
            string shutLine = v.Shutdowns == 0 ? "" :
                L($"Also {v.Shutdowns} unexpected shutdown(s) in 30 days" + (v.WorstDayCount >= 3 ? $", {v.WorstDayCount} of them on one day ({when(v.WorstDay)})." : "."),
                  (v.Shutdowns == 1 ? "Plus o oprire bruscă în 30 de zile" : $"Plus {v.Shutdowns} opriri bruște în 30 de zile") + (v.WorstDayCount >= 3 ? $", {v.WorstDayCount} dintre ele într-o singură zi ({when(v.WorstDay)})." : "."),
                  $"Außerdem {v.Shutdowns} unerwartete Abschaltung(en) in 30 Tagen" + (v.WorstDayCount >= 3 ? $", {v.WorstDayCount} davon an einem Tag ({when(v.WorstDay)})." : "."),
                  $"Aussi {v.Shutdowns} arrêt(s) inattendu(s) en 30 jours" + (v.WorstDayCount >= 3 ? $", dont {v.WorstDayCount} le même jour ({when(v.WorstDay)})." : "."));
            string sure(CrashIncidents.Confidence c) => c switch
            {
                CrashIncidents.Confidence.High => L("High confidence", "Încredere mare", "Hohe Sicherheit", "Confiance élevée"),
                CrashIncidents.Confidence.Medium => L("Probable", "Probabil", "Wahrscheinlich", "Probable"),
                _ => L("Possible — little data", "Posibil — puține date", "Möglich — wenig Daten", "Possible — peu de données"),
            };
            switch (v.Kind)
            {
                case CrashIncidents.VerdictKind.Stable:
                    return (L("No system crashes in the last 30 days.", "Nicio blocare de sistem în ultimele 30 de zile.", "Keine Systemabstürze in den letzten 30 Tagen.", "Aucun plantage système ces 30 derniers jours."),
                            L("No blue screens and no unexpected shutdowns.", "Fără ecrane albastre și fără opriri bruște.", "Keine Bluescreens und keine unerwarteten Abschaltungen.", "Pas d'écran bleu ni d'arrêt inattendu."), "StatusGoodBrush", sure(v.Confidence));
                case CrashIncidents.VerdictKind.ShutdownsOnly:
                    return (L(v.Shutdowns == 1 ? "One unexpected shutdown, no blue screen." : $"{v.Shutdowns} unexpected shutdowns, no blue screen.", v.Shutdowns == 1 ? "O oprire bruscă, fără ecran albastru." : $"{v.Shutdowns} opriri bruște, fără ecran albastru.", $"{v.Shutdowns} unerwartete Abschaltung(en), kein Bluescreen.", $"{v.Shutdowns} arrêt(s) inattendu(s), sans écran bleu."),
                            L("Windows did not shut down cleanly: power was lost, the PC froze, or the power button was held. On a laptop: the battery, the charger or the power jack; on any PC: overheating.",
                              "Windows nu s-a închis normal: s-a pierdut curentul, PC-ul a înghețat sau butonul de pornire a fost ținut apăsat. La laptop: bateria, încărcătorul sau mufa; la orice PC: supraîncălzirea.",
                              "Windows wurde nicht sauber beendet: Strom weg, eingefroren oder Einschaltknopf gehalten. Beim Laptop: Akku, Netzteil oder Buchse; allgemein: Überhitzung.",
                              "Windows ne s'est pas arrêté proprement : coupure de courant, blocage ou bouton maintenu. Sur un portable : batterie, chargeur ou prise ; partout : surchauffe.")
                            + (v.WorstDayCount >= 3 ? " " + shutLine : ""), v.Shutdowns >= 3 ? "StatusCheckBrush" : "TextPrimaryBrush", sure(v.Confidence));
                case CrashIncidents.VerdictKind.Driver:
                    return (L($"{v.Culprit} appears in {v.CulpritCount} of {v.BlueScreens} blue screens — most likely this driver.",
                              $"{v.Culprit} apare în {v.CulpritCount} din {v.BlueScreens} ecrane albastre — cel mai probabil acest driver.",
                              $"{v.Culprit} erscheint in {v.CulpritCount} von {v.BlueScreens} Bluescreens — sehr wahrscheinlich dieser Treiber.",
                              $"{v.Culprit} apparaît dans {v.CulpritCount} écrans bleus sur {v.BlueScreens} — très probablement ce pilote."),
                            L("Reinstall or update it. If the crashes come back after a clean reinstall, the device itself (graphics card, network card) may be faulty.",
                              "Se reinstalează sau se actualizează. Dacă blocările revin după o reinstalare curată, poate fi defect dispozitivul (placa video, placa de rețea).",
                              "Neu installieren oder aktualisieren. Kommen die Abstürze nach einer sauberen Neuinstallation wieder, kann das Gerät selbst defekt sein.",
                              "Le réinstaller ou le mettre à jour. Si les plantages reviennent après une réinstallation propre, le périphérique lui-même peut être défectueux.")
                            + (shutLine.Length > 0 ? " " + shutLine : ""), "StatusErrorBrush", sure(v.Confidence));
                case CrashIncidents.VerdictKind.Hardware:
                    return (L("The hardware reported a fatal error — not a driver.", "Hardware-ul a raportat o eroare fatală — nu un driver.", "Die Hardware meldete einen schweren Fehler — kein Treiber.", "Le matériel a signalé une erreur fatale — pas un pilote."),
                            (v.Entry != null ? v.Entry.Title + ". " : "") + L("Usual causes: temperature, power supply, memory or an overclock.", "Cauze obișnuite: temperatura, alimentarea, memoria sau un overclock.", "Übliche Ursachen: Temperatur, Stromversorgung, Speicher oder Übertaktung.", "Causes habituelles : température, alimentation, mémoire ou overclocking.")
                            + (shutLine.Length > 0 ? " " + shutLine : ""), "StatusErrorBrush", sure(v.Confidence));
                case CrashIncidents.VerdictKind.DifferentCodes:
                    string span = v.Span is TimeSpan s && s.TotalHours < 24 ? (s.TotalMinutes < 90 ? L($"{Math.Max(1, (int)s.TotalMinutes)} minutes apart", $"la {Math.Max(1, (int)s.TotalMinutes)} minute distanță", $"{Math.Max(1, (int)s.TotalMinutes)} Minuten auseinander", $"à {Math.Max(1, (int)s.TotalMinutes)} minutes d'écart")
                                                                                   : L("within a day", "în aceeași zi", "am selben Tag", "dans la même journée"))
                                                                : L("within a week", "în aceeași săptămână", "in einer Woche", "dans la même semaine");
                    return (L($"{v.BlueScreens} blue screens {span}, with different codes and no common driver — probably memory (RAM) or power, not one driver.",
                              $"{v.BlueScreens} ecrane albastre {span}, cu coduri diferite și fără un driver comun — probabil memoria (RAM) sau alimentarea, nu un driver.",
                              $"{v.BlueScreens} Bluescreens {span}, mit verschiedenen Codes und ohne gemeinsamen Treiber — wahrscheinlich Speicher (RAM) oder Stromversorgung.",
                              $"{v.BlueScreens} écrans bleus {span}, avec des codes différents et sans pilote commun — probablement la mémoire (RAM) ou l'alimentation."),
                            L($"Based on {v.BlueScreens} crashes — a practical rule, not a certainty.", $"Pe baza a {v.BlueScreens} blocări — o regulă practică, nu o certitudine.", $"Auf Basis von {v.BlueScreens} Abstürzen — eine Faustregel, keine Gewissheit.", $"Sur la base de {v.BlueScreens} plantages — une règle pratique, pas une certitude.")
                            + (shutLine.Length > 0 ? " " + shutLine : ""), "StatusErrorBrush", sure(v.Confidence));
                case CrashIncidents.VerdictKind.SameCode:
                    return (L($"{v.BlueScreens} blue screens with the same code: {v.Entry?.Title ?? "—"}.", $"{v.BlueScreens} ecrane albastre cu același cod: {v.Entry?.Title ?? "—"}.", $"{v.BlueScreens} Bluescreens mit demselben Code: {v.Entry?.Title ?? "—"}.", $"{v.BlueScreens} écrans bleus avec le même code : {v.Entry?.Title ?? "—"}."),
                            (v.Entry?.Cause ?? "") + (shutLine.Length > 0 ? " " + shutLine : ""), "StatusErrorBrush", sure(v.Confidence));
                default:
                    return (L($"One blue screen ({when(v.Last)}): {v.Entry?.Title ?? L("unknown code", "cod necunoscut", "unbekannter Code", "code inconnu")}.",
                              $"Un ecran albastru ({when(v.Last)}): {v.Entry?.Title ?? "cod necunoscut"}.",
                              $"Ein Bluescreen ({when(v.Last)}): {v.Entry?.Title ?? "unbekannter Code"}.",
                              $"Un écran bleu ({when(v.Last)}) : {v.Entry?.Title ?? "code inconnu"}."),
                            L("A single crash can be random — watch whether it comes back.", "O singură blocare poate fi întâmplătoare — se urmărește dacă revine.", "Ein einzelner Absturz kann Zufall sein — beobachten, ob er wiederkommt.", "Un seul plantage peut être fortuit — surveiller s'il revient.")
                            + (shutLine.Length > 0 ? " " + shutLine : ""), "StatusCheckBrush", sure(v.Confidence));
            }
        }

        private void RenderConclusion(CrashIncidents.Verdict v)
        {
            var host = _crashConclusionHost!; host.Children.Clear();
            var (headTxt, detail, brush, sure) = ConclusionText(v);
            var cap = Txt(L("CONCLUSION", "CONCLUZIE", "FAZIT", "CONCLUSION") + " · " + sure, Ui.FontXS, "TextSecondaryBrush", true);
            host.Children.Add(cap);
            var h = Txt(headTxt, Ui.FontXXL + 3, brush, true); h.TextWrapping = TextWrapping.Wrap; h.Margin = new Thickness(0, 6, 0, 4);
            host.Children.Add(h);
            var d = Txt(detail, Ui.FontM, "TextSecondaryBrush"); d.TextWrapping = TextWrapping.Wrap;
            host.Children.Add(d);

            var steps = StepsFor(v);
            if (steps.Count == 0) return;
            var row = new UniformGrid { Columns = steps.Count, Margin = new Thickness(0, 12, 0, 0) };
            int n = 1;
            foreach (var (title, text, link, go) in steps)
            {
                var sp = new StackPanel();
                sp.Children.Add(Txt(L("Step", "Pasul", "Schritt", "Étape") + " " + n++, Ui.FontXS, "TextSecondaryBrush"));
                sp.Children.Add(Wrap(Txt(title, Ui.FontM, "TextPrimaryBrush", true)));
                var t = Wrap(Txt(text, Ui.FontS, "TextSecondaryBrush")); t.Margin = new Thickness(0, 2, 0, 6);
                sp.Children.Add(t);
                if (link != null && go != null)
                {
                    var a = new TextBlock { Text = link + " →", FontSize = Ui.FontS, Cursor = System.Windows.Input.Cursors.Hand };
                    a.SetResourceReference(TextBlock.ForegroundProperty, "AccentTextBrush");
                    a.MouseLeftButtonUp += async (_, _) => { try { await go(); } catch (Exception ex) { AppLogger.Debug(ex.Message); } };
                    sp.Children.Add(a);
                }
                var b = new Border { Child = sp, Padding = new Thickness(12, 10, 12, 10), Margin = new Thickness(0, 0, 8, 0), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1) };
                b.SetResourceReference(Border.BorderBrushProperty, "CardEdgeBrush");
                row.Children.Add(b);
            }
            host.Children.Add(row);
        }

        private List<(string Title, string Text, string? Link, Func<Task>? Go)> StepsFor(CrashIncidents.Verdict v)
        {
            var s = new List<(string, string, string?, Func<Task>?)>();
            Func<Task> Page(string p) => () => NavigateTo(p);
            string openRam = L("Open RAM", "Deschide RAM", "RAM öffnen", "Ouvrir RAM"), openPower = L("Open Power", "Deschide Alimentare", "Energie öffnen", "Ouvrir Alimentation"),
                   openDrivers = L("Open Drivers", "Deschide Drivere", "Treiber öffnen", "Ouvrir Pilotes"), openStress = L("Open Temp & Stress", "Deschide Temp & Stres", "Temp & Stress öffnen", "Ouvrir Temp & Stress");
            switch (v.Kind)
            {
                case CrashIncidents.VerdictKind.DifferentCodes:
                case CrashIncidents.VerdictKind.Hardware:
                    s.Add((L("Test the memory", "Testează memoria", "Speicher testen", "Tester la mémoire"),
                           L("Run the extended RAM test, or take one module out and test them one at a time.", "Testul RAM extins sau scoaterea unui modul și testarea pe rând.", "Erweiterten RAM-Test oder Module einzeln testen.", "Test RAM étendu, ou tester les barrettes une par une."), openRam, Page("Ram")));
                    s.Add((L("Check power and temperature", "Verifică alimentarea și temperatura", "Strom und Temperatur prüfen", "Vérifier alimentation et température"),
                           L("Another charger / power supply; temperatures under load.", "Alt încărcător sau altă sursă; temperaturile sub sarcină.", "Anderes Netzteil; Temperaturen unter Last.", "Autre chargeur / alimentation ; températures en charge."), openStress, Page("Stress")));
                    s.Add((L("Update the BIOS", "Actualizează BIOS-ul", "BIOS aktualisieren", "Mettre à jour le BIOS"),
                           L("From the maker's site; undo any overclock or undervolt.", "De pe site-ul producătorului; fără overclock sau undervolt.", "Von der Herstellerseite; Übertaktung zurücknehmen.", "Depuis le site du fabricant ; annuler tout overclocking."), null, null));
                    break;
                case CrashIncidents.VerdictKind.Driver:
                    s.Add((L("Reinstall the driver", "Reinstalează driverul", "Treiber neu installieren", "Réinstaller le pilote"), v.Culprit ?? "", openDrivers, Page("Drivers")));
                    s.Add((L("Watch if it comes back", "Urmărește dacă revine", "Beobachten", "Surveiller"),
                           L("After a clean reinstall, the same crash means the device itself.", "După o reinstalare curată, aceeași blocare înseamnă dispozitivul.", "Nach sauberer Neuinstallation: das Gerät selbst.", "Après réinstallation propre : le périphérique lui-même."), null, null));
                    break;
                case CrashIncidents.VerdictKind.ShutdownsOnly:
                    s.Add((L("Check the power", "Verifică alimentarea", "Stromversorgung prüfen", "Vérifier l'alimentation"),
                           L("Battery, charger and power jack (laptop) or the power supply.", "Bateria, încărcătorul și mufa (laptop) sau sursa.", "Akku, Netzteil, Buchse oder PC-Netzteil.", "Batterie, chargeur et prise, ou l'alimentation."), openPower, Page("Battery")));
                    s.Add((L("Check temperatures", "Verifică temperaturile", "Temperaturen prüfen", "Vérifier les températures"),
                           L("A PC that overheats switches itself off.", "Un PC care se supraîncălzește se oprește singur.", "Ein überhitzter PC schaltet sich ab.", "Un PC qui surchauffe s'éteint seul."), openStress, Page("Stress")));
                    break;
                case CrashIncidents.VerdictKind.Single:
                case CrashIncidents.VerdictKind.SameCode:
                    if (v.Entry != null)
                        foreach (var st in v.Entry.Steps.Take(3)) s.Add((st, "", null, null));
                    break;
            }
            return s;
        }

        // ── signs from the rest of the program ───────────────────────────────
        private void RenderSigns(CrashIncidents.Verdict v)
        {
            var host = _crashSignsHost!; host.Children.Clear();
            host.Children.Add(Txt(L("Signs that connect · from the rest of the program", "Semne care se leagă · din restul programului", "Zusammenhängende Hinweise", "Indices liés · du reste du programme"), Ui.FontL, "TextPrimaryBrush", true));
            var grid = new UniformGrid { Columns = 2, Margin = new Thickness(0, 10, 0, 0) };

            // usable RAM against installed
            try
            {
                if (GetPhysicallyInstalledSystemMemory(out ulong kb) && kb > 0)
                {
                    double inst = kb / 1048576.0;
                    var ms = new CrashMemStatusEx(); ms.dwLength = (uint)System.Runtime.InteropServices.Marshal.SizeOf<CrashMemStatusEx>();
                    if (CrashMemStatus(ref ms))
                    {
                        double usable = ms.ullTotalPhys / 1073741824.0;
                        bool low = usable < inst * 0.75;
                        grid.Children.Add(Sign(L("Usable RAM", "RAM utilizabil", "Nutzbarer RAM", "RAM utilisable"), $"{usable:0.#} / {inst:0.#} GB",
                            low ? L("Windows does not use all the RAM", "Windows nu folosește tot RAM-ul", "Windows nutzt nicht den ganzen RAM", "Windows n'utilise pas toute la RAM")
                                : L("Windows can use all the installed RAM", "Windows poate folosi tot RAM-ul instalat", "Windows kann den ganzen eingebauten RAM nutzen", "Windows peut utiliser toute la RAM installée"), low ? "StatusCheckBrush" : "TextPrimaryBrush"));
                    }
                }
            }
            catch (Exception ex) { AppLogger.Debug($"Crash signs RAM: {ex.Message}"); }

            // Windows: support / preview
            try
            {
                var life = WindowsLifecycle.ThisPc();
                using var k = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
                string disp = k?.GetValue("DisplayVersion")?.ToString() ?? "";
                int.TryParse(k?.GetValue("CurrentBuild")?.ToString(), out int build);
                bool preview = life.Level == WindowsLifecycle.Level.Unknown && build > WindowsLifecycle.All.Where(e => e.Os == (build >= 22000 ? 11 : 10)).Select(e => e.Build).DefaultIfEmpty(0).Max();
                string note = preview ? L("preview (Insider) — more crashes", "versiune preview (Insider) — mai multe erori", "Vorschau (Insider)", "préversion (Insider)")
                            : life.Level is WindowsLifecycle.Level.Ended or WindowsLifecycle.Level.EndedLongAgo ? L("no security updates any more", "fără actualizări de securitate", "keine Sicherheitsupdates mehr", "plus de mises à jour de sécurité")
                            : life.End is DateTime e ? L($"supported until {e:dd.MM.yyyy}", $"suportat până la {e:dd.MM.yyyy}", $"unterstützt bis {e:dd.MM.yyyy}", $"pris en charge jusqu'au {e:dd.MM.yyyy}") : "";
                grid.Children.Add(Sign("Windows", $"{disp} · build {build}", note, preview || life.Level is WindowsLifecycle.Level.Ended or WindowsLifecycle.Level.EndedLongAgo ? "StatusCheckBrush" : "TextPrimaryBrush"));
            }
            catch (Exception ex) { AppLogger.Debug($"Crash signs Windows: {ex.Message}"); }

            int hwCorrected = _crashEvents.Count(e => e.Kind == StabilityService.Kind.Hardware && !e.Title.StartsWith("Fatal", StringComparison.Ordinal));
            grid.Children.Add(Sign(L("Unexpected shutdowns", "Opriri bruște", "Unerwartete Abschaltungen", "Arrêts inattendus"), v.Shutdowns.ToString(),
                L("30 days, without a blue screen", "30 de zile, fără ecran albastru", "30 Tage, ohne Bluescreen", "30 jours, sans écran bleu"), v.Shutdowns >= 3 ? "StatusCheckBrush" : "TextPrimaryBrush"));
            grid.Children.Add(Sign(L("Hardware errors (WHEA)", "Erori hardware (WHEA)", "Hardwarefehler (WHEA)", "Erreurs matérielles (WHEA)"), hwCorrected.ToString(),
                L("corrected, 30 days", "corectate, 30 de zile", "korrigiert, 30 Tage", "corrigées, 30 jours"), hwCorrected >= 10 ? "StatusCheckBrush" : "TextPrimaryBrush"));
            host.Children.Add(grid);
        }

        private FrameworkElement Sign(string label, string value, string note, string valueBrush)
        {
            var sp = new StackPanel { Margin = new Thickness(0, 0, 12, 10) };
            sp.Children.Add(Txt(label, Ui.FontXS, "TextSecondaryBrush"));
            sp.Children.Add(Txt(value, Ui.FontL, valueBrush, true));
            if (note.Length > 0) sp.Children.Add(Wrap(Txt(note, Ui.FontXS, "TextSecondaryBrush")));
            return sp;
        }

        // ── the 30-day timeline ──────────────────────────────────────────────
        private void RenderTimeline()
        {
            // 19.12: the card grows with the page; the bars now fill it to the bottom (they sat in a fixed 126 px block at the top,
            // so their base was half way down the card). Rows: title · bars (the free height) · dates · hint.
            var grid = _crashTimelineGrid!; grid.Children.Clear(); grid.RowDefinitions.Clear();
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star), MinHeight = 90 });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var host = new StackPanel();   // the title line
            grid.Children.Add(host);
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 10) };
            head.Children.Add(Txt(L("Timeline · 30 days", "Cronologie · 30 de zile", "Zeitachse · 30 Tage", "Chronologie · 30 jours"), Ui.FontL, "TextPrimaryBrush", true));
            var legend = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            legend.Children.Add(LegendDot("StatusErrorBrush", L("Blue screen", "Ecran albastru", "Bluescreen", "Écran bleu")));
            legend.Children.Add(LegendDot("StatusCheckBrush", L("Unexpected shutdown", "Oprire bruscă", "Abschaltung", "Arrêt inattendu")));
            DockPanel.SetDock(legend, Dock.Right); head.Children.Insert(0, legend);
            host.Children.Add(head);

            var days = Enumerable.Range(0, 30).Select(i => DateTime.Today.AddDays(i - 29)).ToList();
            int max = Math.Max(1, days.Max(d => _crashIncidents.Count(i => i.Day == d)));
            var bars = new UniformGrid { Columns = 30 };
            foreach (var d in days)
            {
                var dayInc = _crashIncidents.Where(i => i.Day == d).ToList();
                int n = dayInc.Count;
                bool bsod = dayInc.Any(i => i.BlueScreen || i.HardwareFatal);
                var col = new Grid { Margin = new Thickness(1.5, 0, 1.5, 0), Background = Brushes.Transparent, Cursor = n > 0 ? System.Windows.Input.Cursors.Hand : null };
                col.RowDefinitions.Add(new RowDefinition { Height = new GridLength(16) });
                col.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
                if (n > 0)
                {
                    var num = Txt(n.ToString(), Ui.FontXS, bsod ? "StatusErrorBrush" : "StatusCheckBrush", true);
                    num.HorizontalAlignment = HorizontalAlignment.Center;
                    col.Children.Add(num);
                    // the bar's share of the column height: n of the busiest day's count
                    var cell = new Grid();
                    cell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(max - n + 0.0001, GridUnitType.Star) });
                    cell.RowDefinitions.Add(new RowDefinition { Height = new GridLength(n, GridUnitType.Star) });
                    var bar = new Border { MinHeight = 8, CornerRadius = new CornerRadius(3, 3, 0, 0),
                                           Opacity = _crashDayFilter == null || _crashDayFilter == d ? 1 : 0.35 };
                    bar.SetResourceReference(Border.BackgroundProperty, bsod ? "StatusErrorBrush" : "StatusCheckBrush");
                    Grid.SetRow(bar, 1); cell.Children.Add(bar);
                    Grid.SetRow(cell, 1); col.Children.Add(cell);
                    col.ToolTip = $"{DateFormatHelper.FormatDate(d)} · {n}";
                    var day = d;
                    col.MouseLeftButtonUp += (_, _) => { _crashDayFilter = _crashDayFilter == day ? null : day; RenderTimeline(); RenderIncidentList(); };
                }
                else
                {
                    var dot = new Border { Height = 3, VerticalAlignment = VerticalAlignment.Bottom, CornerRadius = new CornerRadius(1.5) };
                    dot.SetResourceReference(Border.BackgroundProperty, "BorderBrush2");
                    Grid.SetRow(dot, 1); col.Children.Add(dot);
                }
                bars.Children.Add(col);
            }
            Grid.SetRow(bars, 1); grid.Children.Add(bars);
            var axis = new UniformGrid { Columns = 5, Margin = new Thickness(0, 4, 0, 0) };
            foreach (int i in new[] { 0, 7, 14, 21, 29 })
            {
                var t = Txt(i == 29 ? L("today", "azi", "heute", "aujourd'hui") : days[i].ToString("d MMM"), Ui.FontXS, "TextSecondaryBrush");
                t.HorizontalAlignment = i == 29 ? HorizontalAlignment.Right : HorizontalAlignment.Left;
                axis.Children.Add(t);
            }
            Grid.SetRow(axis, 2); grid.Children.Add(axis);
            var hint = Wrap(Txt(_crashDayFilter is DateTime f
                ? L($"Showing only {DateFormatHelper.FormatDate(f)} — click the day again for all.", $"Se arată doar {DateFormatHelper.FormatDate(f)} — un nou clic pe zi arată tot.", $"Nur {DateFormatHelper.FormatDate(f)} — erneut klicken für alle.", $"Seulement le {DateFormatHelper.FormatDate(f)} — recliquer pour tout voir.")
                : L("Click a day to see only its incidents.", "Un clic pe o zi arată doar incidentele ei.", "Einen Tag anklicken, um nur seine Vorfälle zu sehen.", "Cliquer un jour pour ne voir que ses incidents."), Ui.FontXS, "TextSecondaryBrush"));
            Grid.SetRow(hint, 3); grid.Children.Add(hint);
        }

        private FrameworkElement LegendDot(string brush, string text)
        {
            var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(12, 0, 0, 0) };
            var b = new Border { Width = 9, Height = 9, CornerRadius = new CornerRadius(2), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) };
            b.SetResourceReference(Border.BackgroundProperty, brush);
            sp.Children.Add(b);
            sp.Children.Add(Txt(text, Ui.FontXS, "TextSecondaryBrush"));
            return sp;
        }

        // ── the incidents ────────────────────────────────────────────────────
        private (string Title, string Sub, string Chip, string ChipBrush) IncidentText(CrashIncidents.Incident i)
        {
            if (i.BlueScreen || i.HardwareFatal)
            {
                var e = i.Entry;
                string title = e?.Title ?? (i.HardwareFatal ? L("Fatal hardware error", "Eroare hardware fatală", "Schwerer Hardwarefehler", "Erreur matérielle fatale") : L("Blue screen", "Ecran albastru", "Bluescreen", "Écran bleu"));
                string sub = e != null ? $"{e.Name} · {e.Code}" : (i.Code ?? "");
                if (i.Culprit != null) sub += " · " + i.Culprit;
                string chip, brush;
                switch (i.HardwareFatal ? "hardware" : e?.Category ?? "")
                {
                    case "hardware": chip = L("Hardware", "Hardware", "Hardware", "Matériel"); brush = "StatusErrorBrush"; break;
                    case "driver": chip = i.Culprit != null ? L("Driver", "Driver", "Treiber", "Pilote") : L("Driver (probably)", "Driver (probabil)", "Treiber (wahrsch.)", "Pilote (probable)"); brush = "StatusCheckBrush"; break;
                    case "mixed": chip = L("Memory or driver", "Memorie sau driver", "Speicher oder Treiber", "Mémoire ou pilote"); brush = "StatusCheckBrush"; break;
                    case "storage": chip = L("Disk", "Disc", "Laufwerk", "Disque"); brush = "StatusCheckBrush"; break;
                    case "system_files": chip = L("Windows files", "Fișiere Windows", "Windows-Dateien", "Fichiers Windows"); brush = "StatusCheckBrush"; break;
                    case "bios_firmware": chip = "BIOS"; brush = "StatusCheckBrush"; break;
                    default: chip = L("Unknown", "Necunoscut", "Unbekannt", "Inconnu"); brush = "TextSecondaryBrush"; break;
                }
                return (title, sub, chip, brush);
            }
            return (L("Unexpected shutdown", "Oprire bruscă", "Unerwartete Abschaltung", "Arrêt inattendu"),
                    L("power, freeze or forced power-off", "curent, înghețare sau oprire forțată", "Strom, Einfrieren oder erzwungenes Ausschalten", "courant, blocage ou arrêt forcé"),
                    L("Power?", "Alimentare?", "Strom?", "Alimentation ?"), "TextSecondaryBrush");
        }

        private void RenderIncidentList()
        {
            var host = _crashListHost!; host.Children.Clear();
            var list = _crashIncidents.Where(i => _crashDayFilter == null || i.Day == _crashDayFilter).ToList();
            int bs = _crashIncidents.Count(i => i.BlueScreen || i.HardwareFatal), sh = _crashIncidents.Count - bs;
            if (_crashListSub != null)
                _crashListSub.Text = L($"{bs} blue screen{(bs == 1 ? "" : "s")} · {sh} shutdown{(sh == 1 ? "" : "s")} · newest first", (bs == 1 ? "un ecran albastru" : $"{bs} ecrane albastre") + " · " + (sh == 1 ? "o oprire bruscă" : $"{sh} opriri bruște") + " · cele mai noi primele", $"{bs} Bluescreens · {sh} Abschaltungen", $"{bs} écrans bleus · {sh} arrêts");
            if (list.Count == 0)
            {
                host.Children.Add(Wrap(Txt(L("Nothing to show.", "Nimic de arătat.", "Nichts anzuzeigen.", "Rien à afficher."), Ui.FontM, "TextSecondaryBrush")));
                return;
            }
            foreach (var i in list.Take(200))
            {
                var (title, sub, chip, chipBrush) = IncidentText(i);
                var g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(92) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                var when = new StackPanel();
                when.Children.Add(Txt(i.Time.ToString("dd.MM.yyyy"), Ui.FontS, "TextSecondaryBrush"));
                when.Children.Add(Txt(i.Time.ToString("HH:mm"), Ui.FontS, "TextPrimaryBrush", true));
                g.Children.Add(when);
                var mid = new StackPanel { Margin = new Thickness(0, 0, 10, 0) };
                var tt = Txt(title, Ui.FontM, "TextPrimaryBrush", true); tt.TextTrimming = TextTrimming.CharacterEllipsis; tt.ToolTip = title;
                mid.Children.Add(tt);
                var st = Txt(sub, Ui.FontXS, "TextSecondaryBrush"); st.TextTrimming = TextTrimming.CharacterEllipsis; st.ToolTip = sub;
                mid.Children.Add(st);
                Grid.SetColumn(mid, 1); g.Children.Add(mid);
                var pill = new Border { CornerRadius = new CornerRadius(10), Padding = new Thickness(9, 2, 9, 3), VerticalAlignment = VerticalAlignment.Center, BorderThickness = new Thickness(1) };
                pill.SetResourceReference(Border.BorderBrushProperty, chipBrush);
                pill.Child = Txt(chip, Ui.FontXS, chipBrush, true);
                Grid.SetColumn(pill, 2); g.Children.Add(pill);
                var row = new Border { Child = g, Padding = new Thickness(10, 8, 10, 8), CornerRadius = new CornerRadius(8), Cursor = System.Windows.Input.Cursors.Hand };
                if (ReferenceEquals(i, _crashSelected)) row.SetResourceReference(Border.BackgroundProperty, "BorderBrush2");
                else row.Background = Brushes.Transparent;
                var inc = i;
                row.MouseLeftButtonUp += (_, _) => { _crashSelected = inc; RenderIncidentList(); RenderIncidentDetail(); };
                host.Children.Add(row);
            }
            var foot = Wrap(Txt(L("A blue screen, its event and the restart after it are joined into one row.", "Ecranul albastru, evenimentul lui și repornirea de după sunt unite într-un singur rând.", "Bluescreen, Ereignis und Neustart danach sind eine Zeile.", "L'écran bleu, son événement et le redémarrage forment une seule ligne."), Ui.FontXS, "TextSecondaryBrush"));
            foot.Margin = new Thickness(10, 8, 10, 0);
            host.Children.Add(foot);
        }

        private void RenderIncidentDetail()
        {
            var host = _crashDetailHost!; host.Children.Clear();
            var i = _crashSelected;
            if (i == null)
            {
                host.Children.Add(Wrap(Txt(L("No incident selected.", "Niciun incident ales.", "Kein Vorfall gewählt.", "Aucun incident choisi."), Ui.FontM, "TextSecondaryBrush")));
                return;
            }
            var (title, _, _, _) = IncidentText(i);
            host.Children.Add(Txt(L("WHAT HAPPENED", "CE S-A ÎNTÂMPLAT", "WAS PASSIERT IST", "CE QUI S'EST PASSÉ") + " · " + i.Time.ToString("dd.MM.yyyy HH:mm"), Ui.FontXS, "TextSecondaryBrush", true));
            var h = Wrap(Txt(title, Ui.FontXL, "TextPrimaryBrush", true)); h.Margin = new Thickness(0, 4, 0, 4);
            host.Children.Add(h);
            var e = i.Entry;
            string cause = i.BlueScreen || i.HardwareFatal
                ? e?.Cause ?? L("This stop code is not yet in the knowledge base. The technical data below can be searched on Microsoft Learn.", "Codul nu e încă în baza de cunoștințe. Datele tehnice de mai jos se pot căuta pe Microsoft Learn.", "Dieser Code ist noch nicht in der Wissensdatenbank.", "Ce code n'est pas encore dans la base de connaissances.")
                : L("Windows did not shut down cleanly: the power was lost, the PC froze, or the power button was held. No blue screen was saved for it.",
                    "Windows nu s-a închis normal: s-a pierdut curentul, PC-ul a înghețat sau butonul de pornire a fost ținut apăsat. Nu s-a salvat niciun ecran albastru.",
                    "Windows wurde nicht sauber beendet: Strom weg, eingefroren oder Einschaltknopf gehalten. Kein Bluescreen gespeichert.",
                    "Windows ne s'est pas arrêté proprement : coupure, blocage ou bouton maintenu. Aucun écran bleu enregistré.");
            host.Children.Add(Wrap(Txt(cause, Ui.FontM, "TextSecondaryBrush")));

            var steps = (i.BlueScreen || i.HardwareFatal) ? e?.Steps ?? new List<string>()
                : new List<string> { L("Check the battery, the charger and the power jack (or the power supply)", "Se verifică bateria, încărcătorul și mufa (sau sursa)", "Akku, Netzteil und Buchse prüfen", "Vérifier batterie, chargeur et prise"),
                                     L("Check temperatures under load", "Se verifică temperaturile sub sarcină", "Temperaturen unter Last prüfen", "Vérifier les températures en charge") };
            if (steps.Count > 0)
            {
                var cap = Txt(L("WHAT TO DO", "CE SE POATE FACE", "WAS TUN", "QUE FAIRE"), Ui.FontXS, "TextSecondaryBrush", true); cap.Margin = new Thickness(0, 12, 0, 4);
                host.Children.Add(cap);
                int n = 1;
                foreach (var s in steps) { var t = Wrap(Txt($"{n++}. {s}", Ui.FontM, "TextPrimaryBrush")); t.Margin = new Thickness(0, 0, 0, 3); host.Children.Add(t); }
            }
            if (e != null && e.Source.Length > 0)
            {
                var src = new TextBlock { Text = L("Source: Microsoft Learn", "Sursa: Microsoft Learn", "Quelle: Microsoft Learn", "Source : Microsoft Learn") + " ↗", FontSize = Ui.FontXS, Cursor = System.Windows.Input.Cursors.Hand, Margin = new Thickness(0, 6, 0, 0), ToolTip = e.Source };
                src.SetResourceReference(TextBlock.ForegroundProperty, "AccentTextBrush");
                string url = e.Source;
                src.MouseLeftButtonUp += (_, _) => { try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true }); } catch (Exception ex) { AppLogger.Debug(ex.Message); } };
                host.Children.Add(src);
            }

            // technical data, folded
            if (i.Dump is CrashEntry d || i.Code != null)
            {
                var tech = new StackPanel();
                var dump = i.Dump as CrashEntry;
                string code = dump?.KernelInfo != null ? $"{dump.KernelInfo.CodeHex} · {dump.KernelInfo.BugCheckName}" : i.Code ?? "";
                tech.Children.Add(Wrap(Txt(L("Code", "Cod", "Code", "Code") + ": " + code, Ui.FontS, "TextSecondaryBrush")));
                if (dump?.KernelInfo != null) tech.Children.Add(Wrap(Txt(L("Parameters", "Parametri", "Parameter", "Paramètres") + ": " + dump.KernelInfo.ParamsHex, Ui.FontS, "TextSecondaryBrush")));
                if (dump != null) tech.Children.Add(Wrap(Txt(L("File", "Fișier", "Datei", "Fichier") + ": " + dump.FileName, Ui.FontS, "TextSecondaryBrush")));
                string culprit = dump?.KernelInfo == null ? "—" : dump.KernelInfo.CulpritIsGeneric || string.IsNullOrEmpty(dump.KernelInfo.CulpritName)
                    ? L("generic (not a driver)", "generic (nu e un driver)", "generisch (kein Treiber)", "générique (pas un pilote)") : dump.KernelInfo.CulpritName!;
                if (dump != null) tech.Children.Add(Wrap(Txt(L("Module", "Modul", "Modul", "Module") + ": " + culprit, Ui.FontS, "TextSecondaryBrush")));
                if (dump != null)
                {
                    var btns = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 8, 0, 0) };
                    var wd = new Wpf.Ui.Controls.Button { Content = _crashService.IsWinDbgAvailable() ? "WinDbg" : L("Install WinDbg", "Instalează WinDbg", "WinDbg installieren", "Installer WinDbg"), Appearance = Wpf.Ui.Controls.ControlAppearance.Secondary, Margin = new Thickness(0, 0, 8, 0) };
                    wd.Click += async (_, _) => await HandleWinDbgAsync(dump.FilePath, null);
                    var fo = new Wpf.Ui.Controls.Button { Content = L("Minidump folder", "Folderul Minidump", "Minidump-Ordner", "Dossier Minidump"), Appearance = Wpf.Ui.Controls.ControlAppearance.Secondary };
                    fo.Click += (_, _) => _crashService.OpenMinidumpFolder();
                    btns.Children.Add(wd); btns.Children.Add(fo);
                    tech.Children.Add(btns);
                }
                var ex = new Expander { Header = L("Technical data", "Date tehnice", "Technische Daten", "Données techniques"), Content = tech, Margin = new Thickness(0, 12, 0, 0), IsExpanded = false };
                ex.SetResourceReference(Control.ForegroundProperty, "TextSecondaryBrush");
                host.Children.Add(ex);
            }
        }

        // ── the programs that close by themselves ───────────────────────────
        private void RenderApps()
        {
            var host = _crashAppsHost!; host.Children.Clear();
            var apps = _crashEvents.Where(e => e.Kind is StabilityService.Kind.AppCrash or StabilityService.Kind.AppHang)
                                   .GroupBy(e => e.Title, StringComparer.OrdinalIgnoreCase)
                                   .Select(g => (Name: g.Key, N: g.Count(), Last: g.Max(x => x.Time), Hang: g.All(x => x.Kind == StabilityService.Kind.AppHang)))
                                   .OrderByDescending(a => a.N).ToList();
            var body = new StackPanel();
            foreach (var a in apps.Take(12))
            {
                var g = new DockPanel { Margin = new Thickness(0, 3, 0, 3) };
                var r = Txt($"×{a.N} · {DateFormatHelper.FormatDate(a.Last)}", Ui.FontS, "TextSecondaryBrush");
                DockPanel.SetDock(r, Dock.Right); g.Children.Add(r);
                var n = Txt(a.Name + (a.Hang ? " · " + L("froze", "a înghețat", "eingefroren", "figé") : ""), Ui.FontS, "TextPrimaryBrush");
                n.TextTrimming = TextTrimming.CharacterEllipsis; n.ToolTip = a.Name;
                g.Children.Add(n);
                body.Children.Add(g);
            }
            if (apps.Count > 0)
                body.Children.Add(Wrap(Txt(_crashIncidents.Count == 0
                    ? L("Programs that crashed or stopped responding. They did not bring Windows down.", "Programe care s-au blocat sau nu au mai răspuns. Nu au oprit Windows.", "Programme, die abgestürzt sind oder nicht mehr reagierten. Windows selbst lief weiter.", "Programmes qui ont planté ou cessé de répondre. Windows n'a pas été arrêté.")
                    : L("Not related to the system crashes above.", "Nu au legătură cu blocările de sistem de mai sus.", "Kein Bezug zu den Systemabstürzen oben.", "Sans rapport avec les plantages système ci-dessus."), Ui.FontXS, "TextSecondaryBrush")));
            var ex = new Expander
            {
                Header = L($"Application crashes and hangs · {apps.Count}", $"Blocări și înghețări de aplicații · {apps.Count}", $"Abstürze und Hänger von Anwendungen · {apps.Count}", $"Plantages et blocages d'applications · {apps.Count}"),
                Content = body, IsExpanded = false, IsEnabled = apps.Count > 0,
            };
            ex.SetResourceReference(Control.ForegroundProperty, "TextPrimaryBrush");
            host.Children.Add(ex);
        }

        // ── the text report ──────────────────────────────────────────────────
        private string BuildCrashOverviewReport()
        {
            var v = CrashIncidents.Diagnose(_crashIncidents);
            var (head, detail, _, sure) = ConclusionText(v);
            var sb = new StringBuilder();
            sb.AppendLine("SMD Win — BSOD / Crash · " + DateTime.Now.ToString("dd.MM.yyyy HH:mm") + " · " + Environment.MachineName);
            sb.AppendLine();
            sb.AppendLine(head + " (" + sure + ")");
            sb.AppendLine(detail);
            int n = 1;
            foreach (var (t, x, _, _) in StepsFor(v)) sb.AppendLine($"  {n++}. {t}{(x.Length > 0 ? " — " + x : "")}");
            sb.AppendLine();
            foreach (var i in _crashIncidents)
            {
                var (title, sub, chip, _) = IncidentText(i);
                sb.AppendLine($"{i.Time:dd.MM.yyyy HH:mm}  {title}  [{chip}]  {sub}");
            }
            return sb.ToString();
        }

        // ── small helpers ────────────────────────────────────────────────────
        private Border Card(UIElement child)
        {
            var b = new Border { Child = child, Padding = new Thickness(18, 14, 18, 14), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1) };
            b.SetResourceReference(Border.BackgroundProperty, "CardSurfaceBrush");
            b.SetResourceReference(Border.BorderBrushProperty, "CardEdgeBrush");
            return b;
        }

        private static TextBlock Txt(string text, double size, string brush, bool bold = false)
        {
            var t = new TextBlock { Text = text, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal };
            t.SetResourceReference(TextBlock.ForegroundProperty, brush);
            return t;
        }

        private static TextBlock Wrap(TextBlock t) { t.TextWrapping = TextWrapping.Wrap; return t; }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool GetPhysicallyInstalledSystemMemory(out ulong totalMemoryInKilobytes);

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        private struct CrashMemStatusEx
        {
            public uint dwLength, dwMemoryLoad;
            public ulong ullTotalPhys, ullAvailPhys, ullTotalPageFile, ullAvailPageFile, ullTotalVirtual, ullAvailVirtual, ullAvailExtendedVirtual;
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", EntryPoint = "GlobalMemoryStatusEx", SetLastError = true)]
        [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
        private static extern bool CrashMemStatus(ref CrashMemStatusEx buffer);
    }
}
