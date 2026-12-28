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
            var root = PStack(PGap(Row(trail, POne("HTTP / HTTPS" + (current.Quic ? "  ·  QUIC" : ""), 12.5, "sub")), bottom: 8),
                Row(title, on), PGap(Txt(service.Hosts.Replace(",", "   ·   "), 13, "sub"), bottom: 14, top: 4));
            if (Locked) root.Children.Add(PGap(PLock(), bottom: 12));
            string name = Catalog.Names[current.Strategy];
            var inherit = PButton(Line(PGap(PIcon("\uE8B7", "accent"), 9), POne("Как в пресете  ·  " + name, 13, "ink", true)),
                "Наследовать стратегию пресета", () => PChange(p => p.Set(pItem, 'x')),
                code == 'x' ? "active" : "card", 7, 12, 8);
            inherit.ToolTip = "Использовать общую стратегию, даже если она изменится";
            var state = code == '-' ? "Выбери стратегию, чтобы включить профиль." :
                code == 'x' ? "Включена стратегия по умолчанию." : "Своя стратегия HTTPS  ·  " + Catalog.Names[code - '0'];
            root.Children.Add(PGap(PStrip(PEditable(inherit), POne(state, 13, "sub")), bottom: 9));

            var cards = new StackPanel();
            var tabs = new WrapPanel();
            var counter = POne("", 13, "sub");
            string[] labels = { "Все", "Работают у меня", "Избранное" };
            int n = Catalog.Names.Length;
            int[] counts = { n, data.Working.Count, data.Favorites.Count };
            Action draw = null;
            draw = delegate
            {
                tabs.Children.Clear();
                cards.Children.Clear();
                for (int j = 0; j < labels.Length; j++)
                {
                    int key = j;
                    tabs.Children.Add(PGap(PChip(labels[j] + "   " + counts[j], key == pStrategyFilter, () =>
                    {
                        pStrategyFilter = key;
                        draw();
                    }), 6, 6));
                }
                var tiles = new PColumns(3, 303, 7);
                for (int j = 0; j < n; j++)
                {
                    if (pStrategyFilter == 1 && !data.Working.Contains(j) ||
                        pStrategyFilter == 2 && !data.Favorites.Contains(j)) continue;
                    if (!PMatches(Catalog.Names[j] + " " + Catalog.Tips[j], pStrategyQuery)) continue;
                    tiles.Children.Add(PStrategyCard(j, false));
                }
                counter.Text = tiles.Children.Count + " из " + n;
                if (tiles.Children.Count == 0)
                    cards.Children.Add(PEmpty(counts[pStrategyFilter] > 0 ? "Нет совпадений. Попробуй другое название." :
                        pStrategyFilter == 2 ? "Нажми звезду рядом со стратегией, чтобы добавить её в избранное." :
                        "Отметь галочкой стратегии, которые работают у тебя."));
                else cards.Children.Add(tiles);
            };
            var searchBox = PSearch("Поиск по названию или описанию стратегии", text =>
            {
                pStrategyQuery = text;
                draw();
            }, pStrategyQuery);
            root.Children.Add(PGap(Row(searchBox, PGap(counter, left: 11)), bottom: 9));
            root.Children.Add(PGap(tabs, bottom: 6));
            root.Children.Add(cards);
            root.Children.Add(PGap(PStrip(
                Line(PGap(PIcon("\uE734", "accent"), 7), POne("Избранное", 12.5, "sub")),
                Line(PGap(PIcon("\uE73E", "green"), 7, left: 12), POne("Работает у меня", 12.5, "sub")),
                POne("  ·  Отметки общие для всех профилей", 12.5, "sub")), top: 16));
            draw();
            return root;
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
                if (list.Contains(id)) list.RemoveAll(value => value == id);
                else list.Add(id);
                Save();
                RefreshPage();
            }, yes ? "active" : "Transparent", 5, 0, 0);
            button.Width = 29;
            button.Height = 30;
            return button;
        }

        FrameworkElement PStrategyCard(int id, bool global)
        {
            bool selected = global ? current.Strategy == id : current.Map[pItem] == (char)('0' + id);
            bool disorder = Catalog.Names[id].IndexOf("Disorder", StringComparison.OrdinalIgnoreCase) >= 0;
            var icon = Box(PIcon(selected ? "\uE73E" : disorder ? "\uE8AB" : "\uE8B5",
                selected ? "accent" : disorder ? "green" : "accent", 15), 0, selected ? "bg" : "raised", 7);
            icon.Height = icon.Width = 30;
            var content = new DockPanel();
            content.Children.Add(PGap(icon, 10));
            content.Children.Add(PStack(POne(Catalog.Names[id], 13, "ink", true), POne(Catalog.Tips[id], 12, "sub")));
            var main = PButton(content, Catalog.Names[id], () => PChange(p =>
            {
                if (global) p.Strategy = id;
                else p.Set(pItem, (char)('0' + id));
            }), "Transparent", 7, 8, 7);
            main.ToolTip = Catalog.Names[id] + "\n" + Catalog.Tips[id];
            PEditable(main);
            var strip = global ? (FrameworkElement)main :
                Row(main, PGap(Line(PMark(data.Favorites, id, true), PMark(data.Working, id, false)), 6));
            return Box(strip, 1, selected ? "active" : "card", 8);
        }

        FrameworkElement ModePage()
        {
            var root = PHeading("Режим DPI");
            root.Children.Add(PGap(Row(POne(current.Name, 16, "ink", true),
                Line(PGap(Btn("Профили", () => Go("profiles"), false, "\uE768"), 8),
                     Btn("Списки сайтов", () => Go("domains"), false, "\uE774"))), bottom: 16));
            var modes = new PColumns(2, 255, 9);
            foreach (bool all in new[] { false, true })
            {
                bool active = current.All == all;
                string heading = all ? "Все сайты" : "Только профили и свои сайты";
                string sub = all ? "Все домены, кроме исключений и выключенных профилей." :
                    "Включённые профили и дополнительные домены из списка.";
                var text = PStack(POne(heading, 14, "ink", true), PGap(Txt(sub, 13, "sub"), top: 4));
                var choice = PButton(Row(text, PGap(PIcon(active ? "\uE73E" : "\uECCA", active ? "accent" : "sub", 18), left: 9)),
                    heading, () => PChange(p => p.All = all), active ? "active" : "card", 8, 14, 14);
                modes.Children.Add(PEditable(choice));
            }
            root.Children.Add(PGap(modes, bottom: 9));
            var quic = PEditable(Switch(current.Quic, enabled => PChange(p => p.Quic = enabled)));
            AutomationProperties.SetName(quic, (current.Quic ? "Выключить" : "Включить") + " QUIC");
            root.Children.Add(Box(Row(PGap(PStack(POne("QUIC  ·  UDP 443", 14, "ink", true),
                PGap(Txt("Обрабатывать начальные пакеты QUIC для тех же доменов.", 13, "sub"), top: 4)), 12), quic)));
            root.Children.Add(PGap(POne("Стратегия HTTPS по умолчанию", 19, "ink", true), top: 24, bottom: 6));
            root.Children.Add(PGap(Txt("Действует для сайтов без собственной стратегии. Для HTTP и QUIC стратегия фиксирована.", 13, "sub"), bottom: 13));
            var choices = new PColumns(3, 295, 7);
            for (int id = 0; id < Catalog.Names.Length; id++) choices.Children.Add(PStrategyCard(id, true));
            root.Children.Add(choices);
            return root;
        }
    }
}
