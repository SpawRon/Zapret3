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
        int pItem, pFilter, pStrategyFilter;
        string pQuery = "", pStrategyQuery = "", pPresetQuery = "";
        readonly HashSet<string> pFoldedGroups = new HashSet<string>();

        void PResetSearch()
        {
            pItem = pFilter = pStrategyFilter = 0;
            pQuery = pStrategyQuery = pPresetQuery = "";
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
                if (next == "profiles" && !PMatches("Профили пресета", query) && Catalog.Items.Any(s => PMatches(s.Group + " " + s.Title + " " + s.Hosts, query)))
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
            var states = new[] { "Все", "Включены", "Своя стратегия", "Выключены" };
            Func<int, bool> match = i =>
            {
                char c = current.Map[i];
                var s = Catalog.Items[i];
                bool pass = pFilter == 0 || pFilter == 1 && c != '-' ||
                    pFilter == 2 && Char.IsDigit(c) || pFilter == 3 && c == '-';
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
                bool closed = groups.Count > 0 && groups.All(g => pFoldedGroups.Contains(g.Key));
                fold.Children.Clear();
                var all = Btn(closed ? "Развернуть все" : "Свернуть все", delegate
                {
                    pFoldedGroups.Clear();
                    if (!closed) pFoldedGroups.UnionWith(names);
                    draw();
                }, false, closed ? "\uE70D" : "\uE70E");
                all.IsEnabled = groups.Count > 0;
                fold.Children.Add(all);
                results.Children.Clear();
                if (visible.Count == 0)
                {
                    results.Children.Add(PEmpty("По этим условиям профилей нет. Измени фильтр или очисти поиск."));
                    return;
                }
                var columns = new PColumns(2, 382, 12, true);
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
            var toolbar = PStrip(Btn("Свои сайты", () => Go("domains"), true, "\uE710"),
                Btn("Режим DPI", () => Go("mode"), false, "\uE713"), fold,
                Btn("Пресеты", () => Go("presets"), false, "\uE8B7"));
            root.Children.Add(PGap(new PToolbar(toolbar, searchBox), bottom: 9));
            root.Children.Add(PGap(filters, bottom: 9));
            root.Children.Add(results);
            draw();
            return root;
        }

        FrameworkElement PGroup(string title, List<int> visible, Action draw)
        {
            var services = Enumerable.Range(0, Catalog.Items.Length)
                .Where(i => Catalog.Items[i].Group == title).ToList();
            bool folded = pFoldedGroups.Contains(title);
            int count = services.Count(i => current.Map[i] != '-');
            var progress = Line(PGap(POne(count + " из " + services.Count, 12, "sub"), 8));
            foreach (int i in services)
            {
                var lane = Box(null, 0, current.Map[i] == '-' ? "line" : "accent", 2);
                lane.Height = 4;
                lane.Width = 10;
                progress.Children.Add(PGap(lane, 2));
            }
            progress.Children.Add(PGap(PIcon(folded ? "\uE76C" : "\uE70D", "sub", 11), left: 8));
            var label = Line(PGap(PGroupIcon(title), 9), POne(title, 14, "ink", true));
            var header = PButton(Row(label, progress), (folded ? "Развернуть " : "Свернуть ") + title, () =>
            {
                if (folded) pFoldedGroups.Remove(title);
                else pFoldedGroups.Add(title);
                draw();
            }, padX: 9, padY: 7);
            var card = PStack(header);
            if (!folded)
                foreach (int i in visible) card.Children.Add(PService(i));
            return Box(card, 7, "card", 10);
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
            string mode = off ? "Выключен" : Catalog.Names[code == 'x' ? current.Strategy : code - '0'];
            string text = s.Title + (i == 0 ? " (" + s.Hosts + ")" : "");
            var dot = new Ellipse { Width = 8, Height = 8, Fill = off ? Brushes.Transparent : B("accent"),
                Stroke = B(off ? "sub" : "accent"), StrokeThickness = 1.4 };
            var left = new DockPanel();
            left.Children.Add(PGap(dot, 15, left: 4));
            left.Children.Add(POne(text, 13, off ? "sub" : "ink"));
            var caption = PGap(POne(mode, 12.5, off || code == 'x' ? "sub" : "accent"), left: 8);
            var row = PButton(Row(left, caption), s.Group + " · " + s.Title + " · " + mode, delegate
            {
                pItem = i;
                pStrategyQuery = "";
                pStrategyFilter = 0;
                Go("strategy");
            }, padX: 9, padY: 6);
            row.ToolTip = s.Hosts.Replace(",", ", ") + "\n" +
                (off ? "Выключен во всех режимах" : (code == 'x' ? "По умолчанию · " : "Своя стратегия · ") + mode);
            row.MinHeight = 32;
            return row;
        }
    }
}
