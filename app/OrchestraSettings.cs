using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Z3
{
    internal partial class Shell
    {
        bool orchestraStorageOpen;

        sealed class OrchestraDraft
        {
            internal int[] Pool = OrchestraPool.Parse(OrchestraPool.Default);
            internal int Threshold = 2;
            internal string Query = "";
            internal int Filter;
        }

        // A disabled preset has no serialized pool. Keep its edited order until
        // the user turns it on, even after navigating to another preset and back.
        readonly ConditionalWeakTable<Preset, OrchestraDraft> orchestraDrafts =
            new ConditionalWeakTable<Preset, OrchestraDraft>();

        OrchestraDraft OrchestraDraftFor(Preset owner)
        {
            var draft = orchestraDrafts.GetValue(owner, key => new OrchestraDraft());
            if (!String.IsNullOrEmpty(owner.Orchestra))
            {
                var ids = OrchestraPool.Parse(owner.Orchestra);
                if (ids.Length > 0) draft.Pool = ids;
                draft.Threshold = owner.Threshold == 0 ? 2 : owner.Threshold;
            }
            return draft;
        }

        bool OrchestraEnable(Preset owner, bool enabled)
        {
            var draft = OrchestraDraftFor(owner);
            return OrchestraChange(owner, p =>
            {
                p.Orchestra = enabled ? OrchestraPool.Encode(draft.Pool) : null;
                p.Threshold = enabled ? draft.Threshold : 0;
            });
        }

        void OrchestraConfigure(Preset owner, IEnumerable<int> ids, int threshold)
        {
            if (owner != current || !OrchestraEditable || threshold < 1 || threshold > 5) return;
            string encoded = OrchestraPool.Encode(ids);
            int[] next = OrchestraPool.Parse(encoded);
            if (next.Length == 0) return;
            var draft = OrchestraDraftFor(owner);
            if (!String.IsNullOrEmpty(owner.Orchestra) &&
                !OrchestraChange(owner, p => { p.Orchestra = encoded; p.Threshold = threshold; })) return;
            draft.Pool = next;
            draft.Threshold = threshold;
            RefreshPage();
        }

        FrameworkElement OrchestraSettingsPage()
        {
            var owner = current;
            var draft = OrchestraDraftFor(owner);
            var active = !String.IsNullOrEmpty(owner.Orchestra);
            var root = OrchestraHead("orchsettings");
            if (!OrchestraEditable)
                root.Children.Add(Setting("\uE72E", "Пресет доступен для просмотра", OrchestraLock, Btn("К обзору", () => Go("orchestra"))));

            var turn = OrchestraEdit(Switch(active, enabled =>
            {
                if (OrchestraEnable(owner, enabled)) RefreshPage();
            }));
            AutomationProperties.SetName(turn, (active ? "Выключить" : "Включить") + " оркестратор для пресета " + owner.Name);
            root.Children.Add(Setting("\uE9D9", "Автоподбор для «" + owner.Name + "»", !OrchestraHasSites(owner) ?
                "Чтобы запустить подбор, включи хотя бы один профиль с общей стратегией на вкладке «Сайты и стратегии»." : active ?
                phase == Phase.Running ? "Ядро меняет стратегию для каждого сайта по результатам соединений." :
                "Порядок и порог сохраняются в пресете. Запусти модуль с вкладки «Обзор»." :
                "Пока автоподбор выключен, изменения остаются в окне. Включи его, чтобы сохранить набор в пресете.", turn));

            var choices = new WrapPanel();
            for (int i = 1; i <= 5; i++)
            {
                int threshold = i;
                var pick = Btn(i.ToString(), () => OrchestraConfigure(owner, draft.Pool, threshold), threshold == draft.Threshold);
                pick.Width = 36;
                pick.Padding = new Thickness(0);
                AutomationProperties.SetName(pick, "Порог сбоев " + threshold);
                choices.Children.Add(Gap(OrchestraEdit(pick), 5));
            }
            root.Children.Add(Setting("\uE8AB", "Сколько сбоев ждать", "При достижении порога ядро пробует следующую стратегию для этого сайта.", choices));

            var book = OrchestraData;
            bool expanded = orchestraStorageOpen || book.Issue != null;
            var storage = PButton(Row(Line(Gap(PIcon("\uE74E", "accent"), 0, 0, 16), POne("История и рекомендации", 14, "ink", true)),
                Line(POne(book.Issue != null ? "Ошибка хранения" : book.Remember ? "Сохраняются результаты" : "Только в этом окне",
                    12.5, book.Issue == null ? "sub" : "warn"), Gap(PIcon(expanded ? "\uE70E" : "\uE70D", "accent", 12), 12))),
                "Запоминание результатов и сброс статистики",
                delegate { orchestraStorageOpen = !expanded; RefreshPage(); }, "card", 7, 15, 11);
            root.Children.Add(Gap(storage, 0, 0, 0, 5));
            if (expanded) root.Children.Add(OrchestraStorage());

            var reset = Btn("По умолчанию", () => OrchestraConfigure(owner, OrchestraPool.Parse(OrchestraPool.Default), 2), false, "\uE72C");
            reset.IsEnabled = draft.Threshold != 2 || OrchestraPool.Encode(draft.Pool) != OrchestraPool.Default;
            root.Children.Add(Gap(Row(Txt("Порядок стратегий   ·   " + draft.Pool.Length + " из 12", 19, "ink", true),
                OrchestraEdit(reset)), 0, 19, 0, 8));
            root.Children.Add(Gap(Txt("Для нового сайта ядро начинает с первой строки. В наборе может быть от 2 до 12 разных стратегий HTTPS.", 13, "sub"), 0, 0, 0, 10));
            for (int i = 0; i < draft.Pool.Length; i++)
                root.Children.Add(Gap(OrchestraOrderRow(owner, draft, i), 0, 0, 0, 4));
            root.Children.Add(OrchestraCatalog(owner, draft));
            OrchestraObserve(root, delegate { });
            return root;
        }

        FrameworkElement OrchestraOrderRow(Preset owner, OrchestraDraft draft, int index)
        {
            int id = draft.Pool[index];
            string name = Catalog.Names[id];
            Action<int> change = offset =>
            {
                var next = draft.Pool.ToList();
                next.RemoveAt(index);
                if (offset != 0) next.Insert(index + offset, id);
                OrchestraConfigure(owner, next, draft.Threshold);
            };
            var up = PButton(PIcon("\uE74A", "ink"), "Поднять " + name, () => change(-1));
            var down = PButton(PIcon("\uE74B", "ink"), "Опустить " + name, () => change(1));
            var remove = PButton(PIcon("\uE74D", "bad"), "Убрать " + name, () => change(0));
            up.IsEnabled = index > 0;
            down.IsEnabled = index + 1 < draft.Pool.Length;
            remove.IsEnabled = draft.Pool.Length > OrchestraPool.Min;
            if (!remove.IsEnabled)
            {
                remove.ToolTip = "Оставь две стратегии. Чтобы заменить одну, сначала добавь новую.";
                ToolTipService.SetShowOnDisabled(remove, true);
            }
            var number = POne((index + 1).ToString(), 13, "accent", true);
            number.HorizontalAlignment = HorizontalAlignment.Center;
            var badge = Box(number, 0, "active");
            badge.Width = badge.Height = 30;
            var details = new DockPanel();
            details.Children.Add(Gap(badge, 4, 0, 12));
            details.Children.Add(Stack(POne(name, 13.5, "ink", true), POne(Catalog.Tips[id], 12.5, "sub")));
            details.ToolTip = Catalog.Tips[id];
            return Box(Row(details, Line(OrchestraEdit(up), OrchestraEdit(down), OrchestraEdit(remove))), 9);
        }

        FrameworkElement OrchestraCatalog(Preset owner, OrchestraDraft draft)
        {
            var rows = Stack();
            var tabs = new WrapPanel();
            var counter = POne("", 13, "sub");
            string[] filters = { "Все", "Избранное", "Работают у меня" };
            Action draw = null;
            draw = delegate
            {
                tabs.Children.Clear();
                for (int i = 0; i < filters.Length; i++)
                {
                    int filter = i;
                    tabs.Children.Add(Gap(PChip(filters[i], filter == draft.Filter, delegate { draft.Filter = filter; draw(); }), 0, 0, 6, 6));
                }
                var list = new PColumns(3, 250, 6);
                for (int i = 0; i < Catalog.Names.Length; i++)
                {
                    int id = i;
                    if ((draft.Filter == 1 && !data.Favorites.Contains(id)) || (draft.Filter == 2 && !data.Working.Contains(id)) ||
                        !PMatches(Catalog.Names[id] + " " + Catalog.Tips[id], draft.Query)) continue;
                    bool added = draft.Pool.Contains(id);
                    var label = Stack(POne(Catalog.Names[id], 13.5, "ink", true), Gap(POne(Catalog.Tips[id], 12.5, "sub"), 0, 3));
                    var icon = PIcon(added ? "\uE73E" : "\uE710", "accent", 15);
                    var item = PButton(Row(label, Gap(icon, 8)), (added ? "В наборе " : "Добавить ") + Catalog.Names[id],
                        () => OrchestraConfigure(owner, draft.Pool.Concat(new[] { id }), draft.Threshold),
                        added ? "active" : "card", 7, 11, 10);
                    item.ToolTip = Catalog.Names[id] + "\n" + Catalog.Tips[id] + (added ? "\nУже в наборе" :
                        draft.Pool.Length == OrchestraPool.Max ? "\nВ наборе уже 12 стратегий. Удали одну выше." : "");
                    item.IsEnabled = !added && draft.Pool.Length < OrchestraPool.Max;
                    ToolTipService.SetShowOnDisabled(item, true);
                    list.Children.Add(OrchestraEdit(item));
                }
                counter.Text = list.Children.Count + " из " + Catalog.Names.Length;
                rows.Children.Clear();
                if (list.Children.Count == 0) rows.Children.Add(PEmpty("Нет стратегий по этим условиям. Измени поиск или фильтр."));
                else rows.Children.Add(list);
            };
            var field = PSearch("Найти по названию или описанию", text => { draft.Query = text; draw(); }, draft.Query);
            draw();
            return Stack(Section("Добавить стратегию"), Gap(Row(field, Gap(counter, 12)), 0, 0, 0, 9), Gap(tabs, 0, 0, 0, 4), rows);
        }

        FrameworkElement OrchestraStorage()
        {
            var book = OrchestraData;
            var keep = Switch(book.Remember, value =>
            {
                if (value || preview || Confirm("Удалить сохранённые результаты?",
                    "На диске не останется статистики оркестратора. В этом окне рекомендации будут доступны до закрытия."))
                    book.Storage(value);
                RefreshPage();
            });
            AutomationProperties.SetName(keep, "Запоминать результаты на этом компьютере");
            var clear = Btn("Сбросить", delegate
            {
                if (!preview && !Confirm("Сбросить статистику?", "История и рекомендации всех пресетов будут удалены из окна и с диска. Закреплённые стратегии сохранятся.")) return;
                book.Clear();
                orchestraPicked = null;
                orchestraFeedQuery = "";
                orchestraImportant = false;
                RefreshPage();
            }, false, "\uE74D");
            clear.IsEnabled = book.Known > 0 || book.Runs.Count > 0 || book.Issue != null;
            return Stack(Setting("\uE74E", "Запоминать результаты", "Для всех пресетов сохраняются только номера известных профилей и стратегий, число ответов и сбоев. Запись при включении, остановке и закрытии. Отключение удалит файл.", keep),
                Setting("\uE74D", "Сброс статистики", "Очистить историю запусков и рекомендации. Закрепления в пресетах останутся.", clear),
                book.Issue == null ? null : Gap(Txt(book.Issue, 13, "warn"), 0, 6));
        }
    }
}
