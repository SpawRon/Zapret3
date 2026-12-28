using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace Z3
{
    internal partial class Shell
    {
        string orchestraSiteQuery = "";
        int orchestraFilter, orchestraOpen = -1;

        // Explicit exclusions (including subdomains), then custom rules, then
        // profile choices. Do not claim every domain in a mixed profile is adaptive.
        sealed class OrchestraScope
        {
            internal readonly int Id;
            internal readonly char Code;
            internal readonly string Name, Mode, Detail;
            internal readonly bool Available, Partial;
            internal bool Inherits { get { return Available && Code == 'x'; } }
            internal bool Pinned { get { return Catalog.Decode(Code) >= 0; } }

            internal static bool Covers(string rule, string host)
            {
                return host == rule || host.EndsWith("." + rule, StringComparison.Ordinal);
            }

            internal OrchestraScope(Preset p, int id, string[] exclusions, string[] rules)
            {
                Id = id;
                Name = OrchestraName(id);
                Code = p.Map[id];
                string[] hosts = Catalog.Items[id].Hosts.Split(',');
                int excluded = hosts.Count(host => exclusions.Any(value => Covers(value, host)));
                var covered = rules.Concat(exclusions).ToArray();
                int remaining = hosts.Count(host => !covered.Any(value => Covers(value, host)));
                Partial = remaining > 0 && (remaining != hosts.Length || hosts.Any(host => covered.Any(value => Covers(host, value))));
                Available = Code != '-' && remaining > 0;
                if (Code == '-') Mode = "Выключен";
                else if (excluded == hosts.Length) Mode = "Исключение";
                else if (!Available) Mode = "Свои правила";
                else if (Pinned) Mode = "Закреплено";
                else Mode = String.IsNullOrEmpty(p.Orchestra) ? "Общая" : "Авто";
                Detail = !Available ? Mode : Pinned ? "Закреплено   ·   " + Catalog.Names[Catalog.Decode(Code)] :
                    String.IsNullOrEmpty(p.Orchestra) ? "Как в пресете   ·   " + Catalog.Names[p.Strategy] : "Автоподбор для каждого сайта";
                if (Partial && Available) Detail += ". Часть адресов попадает под свои правила или исключения.";
            }

            internal static string[] Excluded(Preset preset)
            {
                return Profiles.Normalize(preset.Exclude).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                    .Concat(Enumerable.Range(0, Catalog.Items.Length).Where(i => preset.Map[i] == '-')
                        .SelectMany(i => Catalog.Items[i].Hosts.Split(','))).ToArray();
            }

            internal static string[] Rules(Preset preset)
            {
                return PRuleRows(preset).SelectMany(line => PRuleDomains(line).Split(',')).ToArray();
            }

            internal static OrchestraScope[] All(Preset preset)
            {
                string[] exclusions = Excluded(preset);
                string[] rules = Rules(preset);
                return Enumerable.Range(0, Catalog.Items.Length)
                    .Select(index => new OrchestraScope(preset, index, exclusions, rules)).ToArray();
            }
        }

        static bool OrchestraHasSites(Preset preset)
        {
            if (preset.All) return true;
            var inherited = Enumerable.Range(0, Catalog.Items.Length).Where(i => preset.Map[i] == 'x')
                .SelectMany(i => Catalog.Items[i].Hosts.Split(','));
            var extra = Profiles.Normalize(preset.Extra).Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries);
            var prior = OrchestraScope.Excluded(preset).Concat(OrchestraScope.Rules(preset)).ToArray();
            return inherited.Concat(extra).Any(host => !prior.Any(rule => OrchestraScope.Covers(rule, host)));
        }

        internal static bool OrchestraApplies(Preset preset)
        {
            return !String.IsNullOrEmpty(preset.Orchestra) && OrchestraHasSites(preset);
        }

        FrameworkElement OrchestraSitesPage()
        {
            var owner = current;
            var root = OrchestraHead("orchsites");
            var book = OrchestraData;
            var scope = OrchestraScope.All(owner);
            bool enabled = !String.IsNullOrEmpty(owner.Orchestra);
            int inherited = scope.Count(item => item.Inherits);
            string summary = (enabled ? "Автоподбор" : "Общая стратегия") + "   " + inherited +
                "    ·    Закреплено   " + scope.Count(item => item.Available && item.Pinned) +
                "    ·    Вне подбора   " + scope.Count(item => !item.Available);
            var main = Txt("Пресет «" + owner.Name + "»", 16, "ink", true);
            var subtitle = Txt(summary, 13, "sub");
            var subtitle2 = Txt((owner.All ? "Все сайты" : "Только включённые профили и добавленные сайты") +
                (!String.IsNullOrEmpty(owner.Apps) ? "   ·   Действует фильтр программ" : "") +
                (enabled ? "" : "   ·   Автоподбор выключен"), 12.5, "sub");
            root.Children.Add(Box(Row(Stack(main, Gap(subtitle, 0, 5), Gap(subtitle2, 0, 3)),
                Gap(Btn("Настройки", () => Go("orchsettings"), false, "\uE713"), 9))));
            root.Children.Add(Gap(PStrip(Btn("Свои профили", () => Go("rules"), false, "\uE8C8"),
                Btn("Исключения", () => Go("domains"), false, "\uE774"),
                Btn("Программы", () => Go("apps"), false, "\uECAA"),
                Btn("Все профили", () => PFind("profiles", ""), false, "\uE768")), 0, 10));
            if (!OrchestraEditable) root.Children.Add(Gap(Txt(OrchestraLock, 13, "warn"), 0, 4));
            root.Children.Add(Gap(Txt("Результаты по профилям", 18, "ink", true), 0, 12, 0, 6));
            root.Children.Add(Gap(Txt("По всем пресетам. Рекомендация появляется после трёх ответов при доле успеха от ⅔. Открой строку, чтобы сравнить стратегии и закрепить одну для профиля.", 13, "sub"), 0, 0, 0, 12));

            var table = Stack();
            var tabs = new WrapPanel();
            var count = POne("", 13, "sub");
            string[] filters = { "Все", "С результатами", "С рекомендацией", "Закреплены", "Выключены" };
            int[] visible = null;
            var refresh = new List<Action>();
            Action<bool> draw = delegate(bool rebuild)
            {
                int[] ids = scope.Where(item =>
                {
                    if (orchestraFilter == 1 && !book.Results(item.Id).Any()) return false;
                    if (orchestraFilter == 2 && book.Best(item.Id) < 0) return false;
                    if (orchestraFilter == 3 && !item.Pinned) return false;
                    if (orchestraFilter == 4 && item.Code != '-') return false;
                    var service = Catalog.Items[item.Id];
                    return PMatches(service.Group + " " + service.Title + " " + service.Hosts, orchestraSiteQuery);
                }).Select(item => item.Id).ToArray();
                if (rebuild || visible == null || !visible.SequenceEqual(ids))
                {
                    table.Children.Clear();
                    refresh.Clear();
                    count.Text = ids.Length + " из " + scope.Length;
                    visible = ids;
                    if (ids.Length == 0) table.Children.Add(PEmpty("Здесь пока нет профилей. Измени фильтр или поиск."));
                    else
                    {
                        double[] widths = { -1.35, 101, 96, -1, 24 };
                        table.Children.Add(Gap(OrchestraCells(widths, POne("Профиль", 12, "sub"), POne("В пресете", 12, "sub"),
                            POne("Ответ / сбой", 12, "sub"), POne("Рекомендация", 12, "sub"), POne("")), 12, 2, 12, 6));
                        foreach (int i in ids) table.Children.Add(OrchestraSiteRow(owner, scope[i], widths, refresh));
                    }
                }
                foreach (var update in refresh) update();
            };

            Action filtersView = null;
            filtersView = delegate
            {
                tabs.Children.Clear();
                for (int i = 0; i < filters.Length; i++)
                {
                    int ix = i;
                    tabs.Children.Add(Gap(PChip(filters[i], ix == orchestraFilter, delegate
                    {
                        orchestraFilter = ix;
                        filtersView();
                        draw(true);
                    }), 0, 0, 6, 6));
                }
            };
            var field = PSearch("Найти профиль, группу или домен", value => { orchestraSiteQuery = value; draw(true); }, orchestraSiteQuery);
            root.Children.Add(Gap(Row(field, Gap(count, 12)), 0, 0, 0, 8));
            root.Children.Add(Gap(tabs, 0, 0, 0, 5));
            root.Children.Add(table);
            filtersView();
            draw(true);
            OrchestraObserve(root, () => draw(false));
            root.Children.Add(Gap(Txt("Свои правила действуют раньше профилей. Исключения имеют высший приоритет. Для прочих сайтов статистика по адресам не ведётся.", 13, "sub"), 0, 10));
            return root;
        }

        FrameworkElement OrchestraSiteRow(Preset owner, OrchestraScope item, double[] widths, List<Action> refresh)
        {
            int id = item.Id;
            bool open = id == orchestraOpen;
            var logo = new DockPanel();
            logo.Children.Add(Gap(PGroupIcon(Catalog.Items[id].Group), 0, 0, 9));
            logo.Children.Add(Gap(POne(item.Name, 13.5, item.Available ? "ink" : "sub", true), 0, 0, 8));
            var stats = POne("—", 13, "sub");
            var recommendation = POne("—", 13, "sub");
            var mode = POne(item.Mode + (item.Partial && item.Available ? " *" : ""), 12.5, item.Available ? "accent" : "sub");
            mode.ToolTip = item.Detail;
            var cells = OrchestraCells(widths, logo, mode, Gap(stats, 0, 0, 8), Gap(recommendation, 0, 0, 8),
                PIcon(open ? "\uE70E" : "\uE70D", "sub", 12));
            var header = Tap(cells, () => { orchestraOpen = open ? -1 : id; RefreshPage(); },
                item.Name + "   ·   " + item.Detail, open ? "active" : "card");
            header.Padding = new Thickness(12, 11, 12, 11);
            header.ToolTip = item.Name + "\n" + item.Detail + "\n" + Catalog.Items[id].Hosts.Replace(",", ", ");
            var section = Stack(header);
            var detail = Stack();
            if (open) section.Children.Add(Box(detail, 14));
            long prior = -1;
            refresh.Add(delegate
            {
                var results = OrchestraData.Results(id).ToArray();
                long replies = results.Sum(pair => pair.Value.Replies);
                long misses = results.Sum(pair => pair.Value.Misses);
                long total = replies + misses;
                if (total == prior) return;
                prior = total;
                int best = OrchestraData.Best(id);
                stats.Text = total == 0 ? "—" : replies + " / " + misses;
                stats.ToolTip = stats.Text;
                recommendation.Text = best < 0 ? "—" : Catalog.Names[best];
                recommendation.Foreground = B(best < 0 ? "sub" : "green");
                recommendation.ToolTip = best < 0 ? "Пока нет устойчивого результата" : Catalog.Names[best];
                if (!open) return;
                detail.Children.Clear();
                detail.Children.Add(OrchestraSiteInfo(owner, item, results, best));
            });
            return Gap(section, 0, 0, 0, 5);
        }

        void OrchestraSet(Preset owner, int id, char code)
        {
            if (owner != current || !OrchestraEditable) return;
            if (code == '-' && !preview && !Confirm("Выключить профиль «" + OrchestraName(id) + "»?",
                "Весь профиль попадёт в исключения этого пресета. Это затронет и другие протоколы. Включить его снова можно в этой же строке.")) return;
            if (OrchestraChange(owner, p => p.Set(id, code))) RefreshPage();
        }

        FrameworkElement OrchestraSiteInfo(Preset owner, OrchestraScope item,
            KeyValuePair<int, OrchestraCounts>[] results, int best)
        {
            int id = item.Id;
            var root = Stack(Txt(item.Detail, 14, "ink", true),
                Gap(Txt(Catalog.Items[id].Hosts.Replace(",", "   ·   "), 12.5, "sub"), 0, 4, 0, 10));
            var actions = new WrapPanel();
            if (item.Code != 'x')
            {
                var clear = Btn(item.Code == '-' ? "Включить профиль" : "Снять закрепление",
                    () => OrchestraSet(owner, id, 'x'), item.Code == '-', "\uE72C");
                actions.Children.Add(Gap(OrchestraEdit(clear), 0, 0, 8, 6));
            }
            var pick = Btn("Выбрать вручную", delegate
            {
                if (owner != current || !OrchestraEditable) return;
                pItem = id;
                pServiceSearch = new PStrategySearch();
                Go("strategy");
            }, false, "\uE70F");
            actions.Children.Add(Gap(OrchestraEdit(pick), 0, 0, 8, 6));
            if (item.Code != '-')
            {
                var exclude = Btn("Выключить профиль", () => OrchestraSet(owner, id, '-'), false, "\uE711");
                actions.Children.Add(Gap(OrchestraEdit(exclude), 0, 0, 8, 6));
            }
            root.Children.Add(actions);
            if (item.Code != '-' && !item.Available)
                root.Children.Add(Gap(Txt("На все адреса уже действуют свои правила или исключения. Изменить их можно в «Своих профилях» и «Списках сайтов».", 13, "warn"), 0, 5));
            if (results.Length == 0)
            {
                root.Children.Add(Gap(Txt("Ядро ещё не сообщало об ответах или сбоях для этого профиля.", 13, "sub"), 0, 8));
                return root;
            }
            root.Children.Add(Gap(Txt(best < 0 ? "Для рекомендации пока недостаточно успешных ответов." :
                "Рекомендуем " + Catalog.Names[best] + ". Рейтинг учитывает долю ответов и число наблюдений.", 13, best < 0 ? "sub" : "green", true), 0, 9, 0, 3));
            foreach (var pair in results)
            {
                int key = pair.Key;
                var scores = pair.Value;
                var summary = Stack(POne(Catalog.Names[key], 13.5, "ink", true),
                    Gap(POne("Ответов " + scores.Replies + " из " + scores.Outcomes + "   ·   " + scores.Share, 12.5, "sub"), 0, 3));
                summary.ToolTip = Catalog.Names[key] + "\n" + Catalog.Tips[key];
                bool pinned = Catalog.Decode(item.Code) == key;
                var pin = Btn(pinned ? "Закреплено" : "Закрепить", () => OrchestraSet(owner, id, Catalog.Encode(key)),
                    key == best && !pinned, pinned ? "\uE73E" : "\uE718");
                pin.IsEnabled = !pinned && item.Available && scores.Replies > 0;
                System.Windows.Automation.AutomationProperties.SetName(pin, (pinned ? "Закреплено " : "Закрепить ") + Catalog.Names[key]);
                root.Children.Add(Gap(Row(summary, OrchestraEdit(pin)), 0, 9));
            }
            return root;
        }
    }
}
