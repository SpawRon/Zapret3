using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Z3
{
    internal partial class Shell
    {
        int pItem, pFilter;
        string pQuery = "", pPresetQuery = "";
        readonly HashSet<string> pFoldedGroups = new HashSet<string>();

        void PResetSearch()
        {
            pItem = pFilter = 0;
            pQuery = pPresetQuery = "";
            pServiceSearch = new PStrategySearch();
            pModeSearch = new PStrategySearch();
            pFoldedGroups.Clear();
            pFoldedSets.Clear();
        }

        // The global search can hand off its text to the page that matched it.
        void PFind(string next, string query)
        {
            if (next == "presets" || next == "profiles")
            {
                PResetSearch();
                if (next == "presets" && !PMatches("Мои пресеты", query) && data.Presets.Any(p => PMatches(p.Name, query)))
                    pPresetQuery = query;
                if (next == "profiles" && !PMatches("Профили пресета", query) &&
                    (Catalog.Items.Any(s => PMatches(s.Group + " " + s.Title + " " + s.Hosts, query)) ||
                    PRuleRows(current).Any(line => PMatches(PRuleDomains(line), query))))
                    pQuery = query;
            }
            Go(next);
        }

        FrameworkElement ProfilesPage()
        {
            var root = PHeading("Настройка пресета · " + current.Name);
            var results = new StackPanel();
            var filters = new WrapPanel();
            var fold = new StackPanel();
            var names = Catalog.Items.Select(s => s.Group).Distinct().ToList();
            var rules = PRuleRows(current);
            const string own = "Свои профили";
            if (rules.Count != 0) names.Add(own);
            var states = new[] { "Все", "Включены", "Своя стратегия", "Выключены" };
            Func<int, bool> match = i =>
            {
                char c = current.Map[i];
                var s = Catalog.Items[i];
                bool pass = pFilter == 0 || pFilter == 1 && c != '-' ||
                    pFilter == 2 && Catalog.Decode(c) >= 0 || pFilter == 3 && c == '-';
                return pass && PMatches(s.Group + " " + s.Title + " " + s.Hosts, pQuery);
            };
            Action draw = null;
            draw = delegate
            {
                filters.Children.Clear();
                for (int i = 0; i < states.Length; ++i)
                {
                    int id = i;
                    filters.Children.Add(PGap(PChip(states[id], id == pFilter, () =>
                    {
                        pFilter = id;
                        pFoldedGroups.Clear();
                        draw();
                    }), 6, 6));
                }
                var visible = Enumerable.Range(0, Catalog.Items.Length).Where(match).ToList();
                var groups = visible.GroupBy(i => Catalog.Items[i].Group).ToList();
                var custom = Enumerable.Range(0, rules.Count).Where(i => pFilter != 3 &&
                    PMatches(own + " " + PRuleDomains(rules[i]) + " " + Catalog.Names[PRuleStrategy(rules[i])], pQuery)).ToList();
                bool any = visible.Count + custom.Count > 0;
                bool closed = any && groups.All(g => pFoldedGroups.Contains(g.Key)) &&
                    (custom.Count == 0 || pFoldedGroups.Contains(own));
                fold.Children.Clear();
                var all = Btn(closed ? "Развернуть все" : "Свернуть все", delegate
                {
                    pFoldedGroups.Clear();
                    if (!closed) pFoldedGroups.UnionWith(names);
                    draw();
                }, false, closed ? "\uE70D" : "\uE70E");
                all.IsEnabled = any;
                fold.Children.Add(all);
                results.Children.Clear();
                if (!any)
                {
                    results.Children.Add(PEmpty("По этим условиям профилей нет. Измени фильтр или очисти поиск."));
                    return;
                }
                var columns = new PColumns(2, 382, 12, true);
                if (custom.Count != 0)
                {
                    var card = PStack(PGroupHeader(own, custom.Count, rules.Count, draw));
                    if (!pFoldedGroups.Contains(own))
                        foreach (int i in custom)
                        {
                            string domains = PRuleDomains(rules[i]).Replace(",", ", ");
                            string name = Catalog.Names[PRuleStrategy(rules[i])];
                            var label = POne((i + 1) + "     " + domains, 13);
                            var caption = PGap(POne(name, 12.5, "accent"), left: 8);
                            caption.MaxWidth = 160;
                            var row = PButton(Row(label, caption), "Свой профиль " + (i + 1) + " · " + domains,
                                () => { if (Locked) Go("rules"); else PEditRule(current, i); }, padX: 9, padY: 6);
                            row.ToolTip = domains + "\n" + name;
                            card.Children.Add(row);
                        }
                    columns.Children.Add(Box(card, 7, "card", 10));
                }
                foreach (var group in groups)
                    columns.Children.Add(PGroup(group.Key, group.ToList(), draw));
                results.Children.Add(columns);
            };
            var searchBox = PSearch("Поиск по профилю или домену", text =>
            {
                pQuery = text;
                pFoldedGroups.Clear();
                draw();
            }, pQuery);
            var toolbar = PStrip(Btn("Свои профили", () => Go("rules"), true, "\uE710"),
                Btn("Списки сайтов", () => Go("domains"), false, "\uE774"),
                Btn("Программы", () => Go("apps"), false, "\uE7F4"),
                Btn("Режим DPI", () => Go("mode"), false, "\uE713"));
            root.Children.Add(PGap(new PToolbar(toolbar, searchBox), bottom: 9));
            root.Children.Add(PGap(Row(filters, fold), bottom: 9));
            root.Children.Add(results);
            draw();
            return root;
        }

        FrameworkElement PGroup(string title, List<int> visible, Action draw)
        {
            var services = Enumerable.Range(0, Catalog.Items.Length)
                .Where(i => Catalog.Items[i].Group == title).ToList();
            var card = PStack(PGroupHeader(title, services.Count(i => current.Map[i] != '-'), services.Count, draw));
            if (!pFoldedGroups.Contains(title))
                foreach (int i in visible) card.Children.Add(PService(i));
            return Box(card, 7, "card", 10);
        }

        Button PGroupHeader(string title, int count, int total, Action draw)
        {
            bool folded = pFoldedGroups.Contains(title);
            var progress = Line(PGap(POne(count + " из " + total, 12, "sub"), 8));
            for (int i = 0; i < total; ++i)
            {
                var lane = Box(null, 0, i < count ? "accent" : "line", 2);
                lane.Height = 4;
                lane.Width = Math.Min(10, Math.Floor(94.0 / total) - 2);
                progress.Children.Add(PGap(lane, 2));
            }
            progress.Children.Add(PGap(PIcon(folded ? "\uE76C" : "\uE70D", "sub", 11), left: 8));
            var label = Line(PGap(PGroupIcon(title), 9), POne(title, 14, "ink", true));
            return PButton(Row(label, progress), (folded ? "Развернуть " : "Свернуть ") + title, () =>
            {
                if (folded) pFoldedGroups.Remove(title);
                else pFoldedGroups.Add(title);
                draw();
            }, padX: 9, padY: 7);
        }

        FrameworkElement PGroupIcon(string title)
        {
            var icon = new Grid { Width = 18, Height = 18 };
            if (title == "YouTube")
            {
                icon.Children.Add(new Border { Background = B("#F42121"), Height = 13, CornerRadius = new CornerRadius(4) });
                icon.Children.Add(new Path { Data = Geometry.Parse("M7,6 L12,9 7,12 Z"), Fill = Brushes.White });
            }
            else if (title == "Discord")
            {
                icon.Children.Add(new Path { Fill = B("#6879FF"), Data = Geometry.Parse(
                    "M1,14 Q1,8 4,4 L7,3 8,5 10,5 11,3 14,4 Q17,8 17,14 L13,16 12,14 6,14 5,16Z") });
                foreach (int x in new[] { 6, 12 })
                    icon.Children.Add(new Ellipse { Width = 2.8, Height = 3.5, Fill = Brushes.White,
                        Margin = new Thickness(x - 1.4, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Left,
                        VerticalAlignment = VerticalAlignment.Top });
            }
            else
            {
                string symbol = title == "GitHub" ? "\uE943" : title == "Игры" ? "\uE7FC" :
                    title == "Видео" ? "\uE8B2" : title == "Мессенджеры" ? "\uE8BD" :
                    title == "Соцсети" ? "\uE716" : title == "Сервисы" ? "\uECAA" : "\uE774";
                icon.Children.Add(PIcon(symbol, title == "GitHub" ? "ink" : "accent", 16));
            }
            return icon;
        }

        FrameworkElement PService(int i)
        {
            Service s = Catalog.Items[i];
            char code = current.Map[i];
            bool off = code == '-';
            string mode = off ? "Выключен" : code=='x' && !string.IsNullOrEmpty(current.Orchestra) ?
                "Оркестратор" : Catalog.Names[code == 'x' ? current.Strategy : Catalog.Decode(code)];
            string text = s.Title + (i == 0 ? " (" + s.Hosts + ")" : "");
            var dot = new Ellipse { Width = 8, Height = 8, Fill = off ? Brushes.Transparent : B("accent"),
                Stroke = B(off ? "sub" : "accent"), StrokeThickness = 1.4 };
            var left = new DockPanel();
            left.Children.Add(PGap(dot, 15, left: 4));
            left.Children.Add(POne(text, 13, off ? "sub" : "ink"));
            var caption = PGap(POne(mode, 12.5, off || code == 'x' ? "sub" : "accent"), left: 8);
            caption.MaxWidth = 160;
            var row = PButton(Row(left, caption), s.Group + " · " + s.Title + " · " + mode, delegate
            {
                pItem = i;
                pServiceSearch = new PStrategySearch();
                Go("strategy");
            }, padX: 9, padY: 6);
            row.ToolTip = s.Hosts.Replace(",", ", ") + "\n" +
                (off ? "Выключен во всех режимах" : (code == 'x' ? "По умолчанию · " : "Своя стратегия · ") + mode);
            row.MinHeight = 32;
            return row;
        }
    }
}
