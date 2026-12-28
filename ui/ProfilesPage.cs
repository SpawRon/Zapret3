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
            var root = PHeading("Настройка пресета: " + current.Name);
            var results = new StackPanel();
            var filters = new WrapPanel();
            var fold = new StackPanel();
            var names = Catalog.Items.Select(s => s.Group).Distinct().ToList();
            var rules = PRuleRows(current);
            const string own = "Свои профили";
            if (rules.Count != 0) names.Add(own);
            const string voice = "Голосовые звонки", quic = "Быстрый протокол QUIC";
            names.Add(voice);
            names.Add(quic);
            var states = new[] { "Все", "TCP", "UDP", "Discord", "Voice", "Games", "Включены", "Своя стратегия", "Выключены" };
            Func<int, bool> match = i =>
            {
                char c = current.Map[i];
                var s = Catalog.Items[i];
                bool pass = pFilter == 0 || pFilter == 1 || pFilter == 3 && s.Group == "Discord" ||
                    pFilter == 5 && s.Group == "Игры" || pFilter == 6 && c != '-' ||
                    pFilter == 7 && Catalog.Decode(c) >= 0 || pFilter == 8 && c == '-';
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
                var custom = Enumerable.Range(0, rules.Count).Where(i => (pFilter == 0 || pFilter == 1 || pFilter == 6 || pFilter == 7) &&
                    PMatches(own + " " + PRuleDomains(rules[i]) + " " + Catalog.Names[PRuleStrategy(rules[i])], pQuery)).ToList();
                bool showVoice = (pFilter == 0 || pFilter == 2 || pFilter == 3 || pFilter == 4 ||
                    pFilter == 6 && current.Voice > 0 || pFilter == 8 && current.Voice == 0) &&
                    PMatches(voice + " Discord Voice UDP STUN " + current.VoiceApps, pQuery);
                bool hasWeb = current.All || current.Count > 0 || !String.IsNullOrEmpty(current.Extra) || rules.Count > 0;
                bool udpEnabled = current.Quic && hasWeb;
                bool showQuic = (pFilter == 0 || pFilter == 2 || pFilter == 6 && udpEnabled || pFilter == 8 && !udpEnabled)
                    && PMatches(quic + " UDP 443", pQuery);
                bool any = visible.Count + custom.Count > 0 || showVoice || showQuic;
                bool closed = any && groups.All(g => pFoldedGroups.Contains(g.Key)) &&
                    (custom.Count == 0 || pFoldedGroups.Contains(own)) && (!showVoice || pFoldedGroups.Contains(voice)) &&
                    (!showQuic || pFoldedGroups.Contains(quic));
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
                    columns.Children.Add(Box(card, 7, "tile", 10));
                }
                foreach (var group in groups.Take(2))
                    columns.Children.Add(PGroup(group.Key, group.ToList(), draw));
                if (showVoice)
                    columns.Children.Add(PProtocol(voice, "Голосовые звонки/чаты", "\uE720",
                        Catalog.VoiceNames[current.Voice], current.Voice != 0, "discord", draw));
                if (showQuic)
                    columns.Children.Add(PProtocol(quic, "UDP 443 · Весь пресет", "\uE774",
                        !hasWeb ? "Нет веб-профилей" : current.Quic ? Catalog.UdpNames[current.Udp] : "Выключен",
                        udpEnabled, "mode", draw));
                foreach (var group in groups.Skip(2))
                    columns.Children.Add(PGroup(group.Key, group.ToList(), draw));
                results.Children.Add(columns);
            };
            var searchBox = PSearch("Поиск профиля по имени, домену...", text =>
            {
                pQuery = text;
                pFoldedGroups.Clear();
                draw();
            }, pQuery);
            var add = PEditable(PTool("\uE710", "Добавить профиль", () => PEditRule(current, rules.Count), true));
            add.Width = add.Height = 36;
            if (rules.Count >= PMaxRules && !Locked)
            {
                add.IsEnabled = false;
                add.ToolTip = "В пресете уже 12 своих профилей";
                ToolTipService.SetShowOnDisabled(add, true);
            }
            var toolbar = PStrip(add, Btn("Свои профили", () => Go("rules"), true, "\uE8C8"),
                Btn("Списки сайтов", () => Go("domains"), false, "\uE774"),
                Btn("Программы", () => Go("apps"), false, "\uE7F4"),
                Btn("Режим DPI", () => Go("mode"), false, "\uE713"),
                Btn("Что это такое?", () => Go("help"), false, "\uE897"));
            root.Children.Add(PGap(new PToolbar(toolbar, searchBox, 280), bottom: 9));
            root.Children.Add(PGap(Row(filters, fold), bottom: 9));
            root.Children.Add(results);
            draw();
            return root;
        }

        // These are preset-wide settings. Do not present them as per-host
        // strategies or create synthetic catalog entries in the saved map.
        FrameworkElement PProtocol(string group, string title, string glyph, string value,
                                   bool enabled, string pageName, Action draw)
        {
            var card = PStack(PGroupHeader(group, enabled ? 1 : 0, 1, draw));
            if (!pFoldedGroups.Contains(group))
            {
                var label = Line(PGap(PIcon(glyph, enabled ? "accent" : "sub"), 12), POne(title, 12));
                var row = PButton(Row(label, POne(value, 12, "sub")), title + " · " + value,
                    () => Go(pageName), padX: 9, padY: 6);
                row.MinHeight = 32;
                card.Children.Add(row);
            }
            return Box(card, 7, "tile", 10);
        }

        FrameworkElement PGroup(string title, List<int> visible, Action draw)
        {
            var services = Enumerable.Range(0, Catalog.Items.Length)
                .Where(i => Catalog.Items[i].Group == title).ToList();
            var card = PStack(PGroupHeader(title, services.Count(i => current.Map[i] != '-'), services.Count, draw));
            if (!pFoldedGroups.Contains(title))
                foreach (int i in visible) card.Children.Add(PService(i));
            return Box(card, 7, "tile", 10);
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
            var label = new DockPanel();
            if (title == "YouTube" || title == "Discord" || title == "GitHub")
                label.Children.Add(PGap(PGroupIcon(title), 9));
            label.Children.Add(POne(title, 13, "ink", true));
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
                icon.Children.Add(new Ellipse { Width = 18, Height = 18, Fill = B("ink") });
                icon.Children.Add(new Path { Fill = B("tile"), Data = Geometry.Parse(
                    "M3.3,4 Q4.7,4 6.1,5 Q9,4.2 11.9,5 Q13.5,4 14.7,4 L14.4,6.6 Q16,11.8 10.8,12.4 L11.3,13.8 V18 H7 V15 Q4,16 3,12 Q4,12.2 5,13.5 Q6,14 7.3,13 L7.8,12.4 Q2.1,12 3.6,6.6 Z") });
            }
            return icon;
        }

        // Small, local vectors for mixed-service groups. Dedicated groups
        // retain the same on/off dots as the original profile list.
        FrameworkElement PServiceMark(string title, bool enabled)
        {
            string path, color;
            switch (title)
            {
                case "Telegram Web":
                    color = "#35A7E8";
                    path = "M1,7 L15,1 L12,15 L7,11 L5,13 L5,9 L12,4 L4,8 Z";
                    break;
                case "WhatsApp Web":
                    color = "#25D366";
                    path = "M1,15 L2,11 A7,7 0 1 1 5,14 Z M4,4 L6,4 L7,6 L6,8 L8,10 L10,9 L12,10 L12,12 Q5,13 4,4 Z";
                    break;
                case "Signal":
                    color = "#4984FF";
                    path = "M1,15 L2,11 A7,7 0 1 1 5,14 Z";
                    break;
                case "X / Twitter":
                    color = "ink";
                    path = "M1,1 H5 L9,6 L14,1 H16 L10,7 L16,15 H12 L7,9 L2,15 H0 L6,8 Z M3,2 H5 L14,14 H12 Z";
                    break;
                case "Instagram":
                    color = "#DF69AF";
                    path = "M5,0 H11 Q16,0 16,5 V11 Q16,16 11,16 H5 Q0,16 0,11 V5 Q0,0 5,0 M5,2 H11 Q14,2 14,5 V11 Q14,14 11,14 H5 Q2,14 2,11 V5 Q2,2 5,2 M4,8 A4,4 0 1 1 12,8 A4,4 0 1 1 4,8 M6,8 A2,2 0 1 1 10,8 A2,2 0 1 1 6,8 M11,4 A1,1 0 1 1 13,4 A1,1 0 1 1 11,4";
                    break;
                case "Facebook":
                    color = "#2787FF";
                    path = "M7,16 A8,8 0 1 1 10,15.8 V10 H12 L12.5,8 H10 V6 Q10,5 12,5 V3 Q7,2 7,6 V8 H5 V10 H7 Z";
                    break;
                case "TikTok":
                    color = "ink";
                    path = "M8,0 H11 Q11,4 15,4 V7 L11,6 V11 A5,5 0 1 1 6,6 V9 A2,2 0 1 0 8,11 Z";
                    break;
                case "Roblox":
                    color = "#F5352D";
                    path = "M3,0 L16,3 L13,16 L0,13 Z M6.5,5.5 L10.5,6.5 L9.5,10.5 L5.5,9.5 Z";
                    break;
                case "Steam":
                    color = "#58B9E6";
                    path = "M0,8 A8,8 0 1 1 0,8.5 L5,11 L9,5 A3,3 0 1 1 12,9 L6,13 Z";
                    break;
                default:
                    return null;
            }
            return new Path { Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center,
                Fill = B(enabled ? color : "sub"), Opacity = enabled ? 1 : .65, Data = Geometry.Parse(path) };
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
            var mark = PServiceMark(s.Title, !off);
            left.Children.Add(mark == null ? PGap(dot, 15, left: 4) : PGap(mark, 11));
            left.Children.Add(POne(text, 12, off ? "sub" : "ink"));
            var caption = PGap(POne(mode, 12, off || code == 'x' ? "sub" : "accent"), left: 8);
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
