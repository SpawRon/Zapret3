using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Z3
{
    internal partial class Shell
    {
        // Validate the entire prospective preset, e.g. switching off its last active service
        // is only valid if a custom domain or the all-sites mode is still present.
        void PChange(Action<Preset> change)
        {
            if (!PCanEdit()) { RefreshPage(); return; }
            var p = current.Copy();
            change(p);
            string issue = Profiles.Validate(p);
            if (issue != null)
            {
                RefreshPage();
                Notice(issue);
                return;
            }
            change(current);
            Save();
            RefreshPage();
        }

        FrameworkElement StrategyPage()
        {
            var service = Catalog.Items[pItem];
            char code = current.Map[pItem];
            var home = PButton(POne("Управление", 13, "sub"), "Управление", () => Go("home"), padX: 0);
            var back = PButton(POne("Настройка пресета", 13, "sub"), "К профилям пресета", () => Go("profiles"), padX: 0);
            back.ToolTip = current.Name;
            var trail = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
            trail.Children.Add(home);
            trail.Children.Add(PGap(PIcon("\uE76C", "sub", 10), 7, left: 7));
            trail.Children.Add(back);
            trail.Children.Add(PGap(PIcon("\uE76C", "sub", 10), 7, left: 7));
            var title = POne(service.Group + " · " + service.Title + " (" + service.Hosts.Split(',')[0] + ")");
            title.ToolTip = service.Hosts.Replace(",", "\n");
            trail.Children.Add(title);

            bool enabled = code != '-';
            var check = Box(enabled ? PIcon("\uE73E", "contrast", 13) : null, 0, enabled ? "accent" : "card", 5);
            check.Width = check.Height = 21;
            check.BorderThickness = new Thickness(1);
            check.BorderBrush = B(enabled ? "accent" : "sub");
            var on = PEditable(PButton(Line(PGap(check, 8), POne(enabled ? "Включён" : "Выключен")),
                (enabled ? "Выключить " : "Включить ") + service.Title,
                () => PChange(p => p.Set(pItem, enabled ? '-' : 'x')), padX: 0));
            string name = !string.IsNullOrEmpty(current.Orchestra) ? "Оркестратор" : Catalog.Names[current.Strategy];
            var inherit = PEditable(PTool("\uE943", "Наследовать стратегию пресета", () => PChange(p => p.Set(pItem, 'x'))));
            if (!Locked) inherit.ToolTip = "Как в пресете  ·  " + name;
            var domains = PTool("\uE7C3", "Списки сайтов", () => Go("domains"));
            var details = PTool("\uE71C", "Режим DPI", () => Go("mode"));
            details.ToolTip = "Режим DPI\nHTTP  ·  " + Catalog.HttpNames[current.Http] + "\nQUIC  ·  " +
                (current.Quic ? Catalog.UdpNames[current.Udp] : "выкл.") + "\nИсходящие пакеты с данными  ·  " +
                (current.Limit == 0 ? "без лимита" : current.Limit.ToString());
            var summary = POne((Catalog.HttpSetting(current.Http) == null ? "TCP 443" : "TCP 80,443") + " · " +
                (code == '-' ? "Выключен" : code == 'x' ? "Как в пресете · " + name : Catalog.Names[Catalog.Decode(code)]) +
                (current.Limit == 0 ? "" : " · Лимит " + current.Limit));
            summary.ToolTip = summary.Text;
            var menu = Row(PGap(summary, 10), Line(domains, PGap(inherit, left: 10), PGap(details, left: 10), PGap(on, left: 12)));
            var root = PStack(PGap(new PToolbar(trail, menu, 500), bottom: 14));
            if (Locked) root.Children.Add(PGap(PLock(), bottom: 12));
            root.Children.Add(PStrategyPicker(pServiceSearch, Catalog.Decode(code),
                id => PChange(p => p.Set(pItem, Catalog.Encode(id))), pItem));
            return root;
        }

        sealed class PStrategySearch
        {
            public int Tab;
            public int? LastSelection;
            public string Text = "";
        }
        PStrategySearch pServiceSearch = new PStrategySearch(), pModeSearch = new PStrategySearch();

        // Suggestions reflect the local library, without assigning untested "working" marks.
        int[] PSuggestions(int service)
        {
            var usages = new int[Catalog.Names.Length];
            foreach (var p in data.Presets)
            {
                char code = service < 0 ? 'x' : p.Map[service];
                if (code != '-') usages[code == 'x' ? p.Strategy : Catalog.Decode(code)]++;
            }
            return usages;
        }

        FrameworkElement PStrategyPicker(PStrategySearch search, int selected, Action<int> choose, int service = -1)
        {
            var cards = new StackPanel();
            var tabs = new WrapPanel();
            var tabFrame = Box(tabs, 0, "bg", 6);
            tabFrame.BorderThickness = new Thickness(1);
            tabFrame.BorderBrush = B("line");
            tabFrame.HorizontalAlignment = HorizontalAlignment.Left;
            int? previous = search.LastSelection;
            search.LastSelection = selected;
            var counter = POne("", 13, "sub");
            int[] used = PSuggestions(service);
            int[] all = Enumerable.Range(0, Catalog.Names.Length).ToArray();
            int[] suggested = all.Where(i => used[i] > 0).OrderByDescending(i => used[i]).ToArray();
            string[] labels = { "Все", "Советуемые", "Работают у меня", "Избранное" };
            Action draw = null;
            draw = delegate
            {
                tabs.Children.Clear();
                cards.Children.Clear();
                int[][] lists = { all, suggested, data.Working.ToArray(), data.Favorites.ToArray() };
                foreach (int j in new[] { 1, 2, 3, 0 })
                {
                    int key = j;
                    var caption = labels[j] + "   " + lists[j].Length;
                    var marked = new Grid { Height = 28 };
                    marked.Children.Add(POne(caption));
                    if (key == search.Tab)
                    {
                        var marker = Box(null, 0, "accent", 2);
                        marker.Width = 16;
                        marker.Height = 3;
                        marker.VerticalAlignment = VerticalAlignment.Bottom;
                        marked.Children.Add(marker);
                    }
                    var chip = PButton(marked, caption, () =>
                    {
                        search.Tab = key;
                        draw();
                    }, key == search.Tab ? "control" : "Transparent", 5, 11, 0);
                    if (j == 1) chip.ToolTip = service < 0 ? "Чаще выбраны в твоих пресетах по умолчанию" :
                        "Чаще выбраны в твоих пресетах для этого сервиса";
                    tabs.Children.Add(chip);
                }
                var tiles = new PColumns(3, 297, 7);
                foreach (int id in lists[search.Tab].OrderByDescending(i =>
                    string.Equals(Catalog.Names[i],(search.Text??"").Trim(),StringComparison.OrdinalIgnoreCase)))
                {
                    if (!PMatches(Catalog.Names[id] + " " + Catalog.Tips[id] + " " + Catalog.TlsSetting(id), search.Text)) continue;
                    tiles.Children.Add(PStrategyCard(id, selected == id, choose, search.Tab == 1 ? used[id] : 0,
                        previous.HasValue && previous != selected && (previous == id || selected == id)));
                }
                previous = selected;
                counter.Text = tiles.Children.Count + " из " + all.Length;
                if (tiles.Children.Count == 0)
                    cards.Children.Add(PEmpty(lists[search.Tab].Length > 0 ? "Нет совпадений. Попробуй другое название." :
                        search.Tab == 3 ? "Нажми звезду рядом со стратегией, чтобы добавить её в избранное." :
                        search.Tab == 2 ? "Отметь галочкой стратегии, которые работают у тебя." :
                        "В твоих пресетах для этого сервиса пока нет стратегий."));
                else cards.Children.Add(Box(tiles, 7, "tile", 6));
            };
            var searchBox = PSearch("Поиск: название, способ обхода, параметр", text =>
            {
                search.Text = text;
                draw();
            }, search.Text);
            draw();
            return PStack(PGap(Row(searchBox, PGap(counter, left: 11)), bottom: 8), PGap(tabFrame, bottom: 10), cards,
                PGap(PStrip(Line(PGap(PIcon("\uE734", "accent"), 7), POne("Избранное", 12.5, "sub")),
                    Line(PGap(PIcon("\uE73E", "green"), 7, left: 12), POne("Работает у меня", 12.5, "sub")),
                    POne("  ·  Отметки общие для всех профилей", 12.5, "sub")), top: 16));
        }

        Button PMark(List<int> list, int id, bool favorite)
        {
            bool yes = list.Contains(id);
            string hint = favorite ? yes ? "Убрать из избранного" : "Добавить в избранное" :
                yes ? "Снять отметку «Работает у меня»" : "Отметить «Работает у меня»";
            var symbol = PIcon(favorite ? yes ? "\uE735" : "\uE734" : "\uE73E",
                yes ? favorite ? "accent" : "green" : "sub", 15);
            var button = PButton(symbol, hint + " · " + Catalog.Names[id], delegate
            {
                if (!PCanEdit()) return;
                if (list.Contains(id)) list.RemoveAll(value => value == id);
                else list.Add(id);
                Save();
                RefreshPage();
            }, yes ? "active" : "Transparent", 5, 0, 0);
            button.Width = 25;
            button.Height = 30;
            return PEditable(button);
        }

        FrameworkElement PStrategyCard(int id, bool selected, Action<int> choose, int usage, bool changed)
        {
            bool disorder = Catalog.TlsSetting(id).StartsWith("multidisorder", StringComparison.Ordinal);
            var icon = Box(PIcon(selected ? "\uE73E" : disorder ? "\uE8AB" : "\uE712",
                selected ? "accent" : disorder ? "green" : data.Light ? "#0070B0" : "#62C4FA", 14),
                0, selected ? "bg" : data.Light ? "raised" : "#525252", 7);
            icon.Height = icon.Width = 28;
            var content = new DockPanel();
            content.Children.Add(PGap(icon, 10));
            string hint = (usage > 0 ? "В пресетах  ·  " + usage + "   ·   " : "") + Catalog.Tips[id];
            content.Children.Add(PStack(POne(Catalog.Names[id], 12, "ink", true), POne(hint, 11.5, "sub")));
            var main = PButton(content, Catalog.Names[id], () => choose(id), "Transparent", 9, 12, 3);
            main.ToolTip = Catalog.Names[id] + "\n" + hint + "\n" + Catalog.TlsSetting(id);
            main.MinHeight = 40;
            var marks = PGap(Line(PMark(data.Favorites, id, true), PMark(data.Working, id, false)), 4);
            return PTile(PEditable(main), marks, data.Favorites.Contains(id) || data.Working.Contains(id),
                "variant", selected, changed);
        }

    }
}
