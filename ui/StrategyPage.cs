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
            var back = PButton(Line(PGap(PIcon("\uE72B", "accent", 14), 9),
                POne("Профили пресета", 13, "accent")), "К профилям пресета", () => Go("profiles"), padX: 4);
            var trail = new DockPanel();
            trail.Children.Add(back);
            trail.Children.Add(PGap(PIcon("\uE76C", "sub", 11), 10, left: 7));
            trail.Children.Add(POne(current.Name, 13, "sub"));
            var on = PEditable(Switch(code != '-', value => PChange(p => p.Set(pItem, value ? 'x' : '-'))));
            AutomationProperties.SetName(on, (code == '-' ? "Включить " : "Выключить ") + service.Title);
            var title = POne(service.Group + " · " + service.Title, 28, "ink", true);
            var details = PButton(Line(PGap(PIcon("\uE713", "accent", 14), 7),
                POne("Режим DPI", 13, "accent")), "Режим DPI", () => Go("mode"));
            details.ToolTip = "HTTP  ·  " + Catalog.HttpNames[current.Http] + "\nQUIC  ·  " +
                (current.Quic ? Catalog.UdpNames[current.Udp] : "выкл.") + "\nИсходящие пакеты с данными  ·  " +
                (current.Limit == 0 ? "без лимита" : current.Limit.ToString());
            var root = PStack(PGap(Row(trail, details), bottom: 8),
                Row(title, on), PGap(Txt(service.Hosts.Replace(",", "   ·   "), 13, "sub"), bottom: 14, top: 4));
            if (Locked) root.Children.Add(PGap(PLock(), bottom: 12));
            bool dynamicPool = !string.IsNullOrEmpty(current.Orchestra);
            string name = dynamicPool ? "Оркестратор" : Catalog.Names[current.Strategy];
            var inherit = PButton(Line(PGap(PIcon("\uE8B7", "accent"), 9), POne("Как в пресете  ·  " + name, 13, "ink", true)),
                "Наследовать стратегию пресета", () => PChange(p => p.Set(pItem, 'x')),
                code == 'x' ? "active" : "card", 7, 12, 8);
            inherit.ToolTip = "Использовать общую стратегию, даже если она изменится";
            var state = code == '-' ? "Выбери стратегию, чтобы включить профиль." :
                code == 'x' ? (dynamicPool?"Автовыбор по хосту.":"Включена стратегия по умолчанию.") : "Своя стратегия HTTPS  ·  " + Catalog.Names[Catalog.Decode(code)];
            root.Children.Add(PGap(PStrip(PEditable(inherit), POne(state, 13, "sub")), bottom: 9));

            root.Children.Add(PStrategyPicker(pServiceSearch, Catalog.Decode(code),
                id => PChange(p => p.Set(pItem, Catalog.Encode(id))), pItem));
            return root;
        }

        sealed class PStrategySearch
        {
            public int Tab;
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
                for (int j = 0; j < labels.Length; j++)
                {
                    int key = j;
                    var chip = PChip(labels[j] + "   " + lists[j].Length, key == search.Tab, () =>
                    {
                        search.Tab = key;
                        draw();
                    });
                    if (j == 1) chip.ToolTip = service < 0 ? "Чаще выбраны в твоих пресетах по умолчанию" :
                        "Чаще выбраны в твоих пресетах для этого сервиса";
                    tabs.Children.Add(PGap(chip, 6, 6));
                }
                var tiles = new PColumns(3, 300, 6);
                foreach (int id in lists[search.Tab].OrderByDescending(i =>
                    string.Equals(Catalog.Names[i],(search.Text??"").Trim(),StringComparison.OrdinalIgnoreCase)))
                {
                    if (!PMatches(Catalog.Names[id] + " " + Catalog.Tips[id], search.Text)) continue;
                    tiles.Children.Add(PStrategyCard(id, selected == id, choose, search.Tab == 1 ? used[id] : 0));
                }
                counter.Text = tiles.Children.Count + " из " + all.Length;
                if (tiles.Children.Count == 0)
                    cards.Children.Add(PEmpty(lists[search.Tab].Length > 0 ? "Нет совпадений. Попробуй другое название." :
                        search.Tab == 3 ? "Нажми звезду рядом со стратегией, чтобы добавить её в избранное." :
                        search.Tab == 2 ? "Отметь галочкой стратегии, которые работают у тебя." :
                        "В твоих пресетах для этого сервиса пока нет стратегий."));
                else cards.Children.Add(tiles);
            };
            var searchBox = PSearch("Поиск по названию или описанию стратегии", text =>
            {
                search.Text = text;
                draw();
            }, search.Text);
            draw();
            return PStack(PGap(Row(searchBox, PGap(counter, left: 11)), bottom: 9), PGap(tabs, bottom: 6), cards,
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
            button.Width = 29;
            button.Height = 30;
            return PEditable(button);
        }

        FrameworkElement PStrategyCard(int id, bool selected, Action<int> choose, int usage)
        {
            bool disorder = Catalog.Names[id].IndexOf("Disorder", StringComparison.OrdinalIgnoreCase) >= 0;
            var icon = Box(PIcon(selected ? "\uE73E" : disorder ? "\uE8AB" : "\uE8B5",
                selected ? "accent" : disorder ? "green" : "accent", 15), 0, selected ? "bg" : "raised", 7);
            icon.Height = icon.Width = 30;
            var content = new DockPanel();
            content.Children.Add(PGap(icon, 10));
            string hint = (usage > 0 ? "В пресетах  ·  " + usage + "   ·   " : "") + Catalog.Tips[id];
            content.Children.Add(PStack(POne(Catalog.Names[id], 13, "ink", true), POne(hint, 12, "sub")));
            var main = PButton(content, Catalog.Names[id], () => choose(id), "Transparent", 7, 8, 5);
            main.ToolTip = Catalog.Names[id] + "\n" + hint;
            var strip = Row(PEditable(main), PGap(Line(PMark(data.Favorites, id, true), PMark(data.Working, id, false)), 6));
            return Box(strip, 1, selected ? "active" : "card", 8);
        }

    }
}
