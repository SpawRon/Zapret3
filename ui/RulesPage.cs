using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;

namespace Z3
{
    internal partial class Shell
    {
        const int PMaxRules = 12;

        sealed class PRuleDraft
        {
            public int Index, Strategy;
            public string Domains, Before;
            public readonly PStrategySearch Search = new PStrategySearch();
        }

        readonly ConditionalWeakTable<Preset, PRuleDraft> pRuleDrafts =
            new ConditionalWeakTable<Preset, PRuleDraft>();

        static List<string> PRuleRows(Preset p)
        {
            return Profiles.NormalizeRules(p.Rules).Split(new[] { '\n' }, StringSplitOptions.RemoveEmptyEntries).ToList();
        }

        static int PRuleStrategy(string line)
        {
            return Int32.Parse(line.Substring(0, line.IndexOf(' ')), CultureInfo.InvariantCulture);
        }

        static string PRuleDomains(string line)
        {
            return line.Substring(line.IndexOf(' ') + 1);
        }

        void PEditRule(Preset preset, int index)
        {
            if (preset != current || !PCanEdit()) return;
            PRuleDraft draft;
            if (pRuleDrafts.TryGetValue(preset, out draft))
            {
                if (draft.Index != index) Notice("Сначала сохрани или отмени открытый черновик.");
            }
            else
            {
                var lines = PRuleRows(preset);
                if (index < 0 || index > lines.Count || index >= PMaxRules) return;
                bool add = index == lines.Count;
                pRuleDrafts.Add(preset, new PRuleDraft {
                    Before = preset.Rules, Index = index,
                    Strategy = add ? preset.Strategy : PRuleStrategy(lines[index]),
                    Domains = add ? "" : PDomainText(PRuleDomains(lines[index]))
                });
            }
            Go("rules");
        }

        // All operations use a fresh list. Validate the entire candidate before assigning
        // the text, including when removing the last active group or moving an item.
        string PStoreRules(Preset preset, string before, List<string> lines)
        {
            if (Locked) return PLockedMessage;
            if (preset != current || preset.Rules != before) return "Пресет изменился. Открой профиль заново.";
            var candidate = preset.Copy();
            string value;
            try { value = Profiles.NormalizeRules(String.Join("\n", lines)); }
            catch (ArgumentException e) { return e.Message; }
            candidate.Rules = value.Length > 0 ? value : null;
            var problem = Profiles.Validate(candidate);
            if (problem != null) return problem;
            preset.Rules = candidate.Rules;
            pRuleDrafts.Remove(preset);
            Save();
            return null;
        }

        void PReorderRule(Preset preset, string before, int index, int delta)
        {
            if (!PCanEdit() || preset != current || preset.Rules != before) return;
            var lines = PRuleRows(preset);
            int next = index + delta;
            if (index < 0 || index >= lines.Count || next < 0 || next >= lines.Count) return;
            string line = lines[index];
            lines.RemoveAt(index);
            if (delta != 0) lines.Insert(next, line);
            string issue = PStoreRules(preset, before, lines);
            if (issue != null) Notice(issue);
            else RefreshPage();
        }

        FrameworkElement PRuleEditor(Preset preset, PRuleDraft draft, int count)
        {
            bool add = draft.Index == count;
            var root = PHeading((add ? "Новый профиль" : "Профиль №" + (draft.Index + 1)) + " · " + preset.Name);
            var domains = PDomainEditor("Домены профиля", draft.Domains);
            domains.Height = 108;
            var error = Txt("", 13, "bad");
            error.Visibility = Visibility.Collapsed;
            domains.TextChanged += delegate
            {
                draft.Domains = domains.Text;
                error.Visibility = Visibility.Collapsed;
            };
            var cancel = Btn("Отмена", delegate
            {
                if (preset != current || !PCanEdit()) return;
                pRuleDrafts.Remove(preset);
                Go("rules");
            });
            var save = Btn("Сохранить профиль", delegate
            {
                if (!PCanEdit() || preset != current || preset.Rules != draft.Before) return;
                try
                {
                    var names = Profiles.Normalize(PDomainLines(domains.Text));
                    if (names.Length == 0) throw new ArgumentException("Укажи хотя бы один домен.");
                    var lines = PRuleRows(preset);
                    string line = draft.Strategy.ToString(CultureInfo.InvariantCulture) + " " + names;
                    if (add) lines.Add(line);
                    else lines[draft.Index] = line;
                    string problem = PStoreRules(preset, draft.Before, lines);
                    if (problem == null) { Go("rules"); return; }
                    error.Text = problem;
                }
                catch (ArgumentException e) { error.Text = e.Message; domains.Focus(); }
                error.Visibility = Visibility.Visible;
            }, true, "\uE73E");
            root.Children.Add(PDomainCard("Домены", "По одному имени на строку, без адреса страницы. Поддомены входят в профиль.",
                domains, "ink"));
            root.Children.Add(PGap(error, top: 8));
            var selected = POne(Catalog.Names[draft.Strategy], 15, "accent", true);
            selected.ToolTip = Catalog.Tips[draft.Strategy];
            root.Children.Add(PGap(Row(PStack(POne("Стратегия HTTPS", 13, "sub"), selected),
                Line(PGap(cancel, 7), save)), top: 14, bottom: 12));
            root.Children.Add(PStrategyPicker(draft.Search, draft.Strategy, id =>
            {
                if (!PCanEdit() || preset != current) return;
                draft.Strategy = id;
                Go("rules");
            }));
            return root;
        }

        FrameworkElement PRuleRow(Preset preset, string line, int index, int count)
        {
            string before = preset.Rules;
            string number = (index + 1).ToString();
            var numeral = POne(number, 14, "accent", true);
            numeral.HorizontalAlignment = HorizontalAlignment.Center;
            var badge = Box(numeral, 0, "active", 8);
            badge.Height = badge.Width = 32;
            string names = PRuleDomains(line).Replace(",", ", ");
            var text = PStack(POne(names, 14, "ink", true),
                POne(Catalog.Names[PRuleStrategy(line)], 13, "sub"));
            var item = new DockPanel();
            item.Children.Add(PGap(badge, 12));
            item.Children.Add(text);
            var edit = PButton(item, "Изменить профиль " + number, () => PEditRule(preset, index), padX: 8, padY: 6);
            edit.ToolTip = new ToolTip { Content = names, MaxWidth = 390 };
            var up = PButton(PIcon("\uE74A"), "Поднять профиль " + number, () => PReorderRule(preset, before, index, -1));
            var down = PButton(PIcon("\uE74B"), "Опустить профиль " + number, () => PReorderRule(preset, before, index, 1));
            up.IsEnabled = index > 0;
            down.IsEnabled = index < count - 1;
            var pencil = PButton(PIcon("\uE70F"), "Редактировать профиль " + number, () => PEditRule(preset, index));
            var remove = PButton(PIcon("\uE74D", "bad"), "Удалить профиль " + number, delegate
            {
                if (!PCanEdit() || !Confirm("Удалить профиль?", "Из пресета будет удалён профиль №" +
                    number + " со стратегией " + Catalog.Names[PRuleStrategy(line)] + ".")) return;
                PReorderRule(preset, before, index, 0);
            });
            return Box(Row(PEditable(edit), Line(PEditable(up), PEditable(down), PEditable(pencil), PEditable(remove))), 5);
        }

        FrameworkElement RulesPage()
        {
            var preset = current;
            var lines = PRuleRows(preset);
            PRuleDraft draft;
            if (pRuleDrafts.TryGetValue(preset, out draft) && !Locked)
                return PRuleEditor(preset, draft, lines.Count);

            var root = PHeading("Свои профили · " + preset.Name);
            var add = Btn("Добавить профиль", () => PEditRule(preset, lines.Count), true, "\uE710");
            if (lines.Count >= PMaxRules)
            {
                add.IsEnabled = false;
                add.ToolTip = "В одном пресете до 12 своих профилей.";
                ToolTipService.SetShowOnDisabled(add, true);
            }
            root.Children.Add(PGap(PStrip(PEditable(add),
                Btn("Профили пресета", () => Go("profiles"), false, "\uE768"),
                Btn("Списки сайтов", () => Go("domains"), false, "\uE774")), bottom: 8));
            root.Children.Add(PGap(Txt("Выбери стратегию HTTPS для группы сайтов. Первым действует верхний подходящий профиль. " +
                "Исключения и выключенные сервисы имеют приоритет, включённые сервисы идут после своих профилей.", 13, "sub"), bottom: 16));
            if (draft != null)
                root.Children.Add(PGap(Txt("Показаны сохранённые профили. Черновик останется в окне до остановки обработки.", 13, "sub"), bottom: 10));
            root.Children.Add(PGap(Row(POne("Порядок в пресете", 16, "ink", true),
                POne(lines.Count + " из " + PMaxRules, 13, "sub")), bottom: 9));
            if (lines.Count == 0)
                root.Children.Add(Box(Line(PGap(PIcon("\uE774", "accent", 18), 12),
                    PStack(POne("Своих профилей пока нет", 14, "ink", true),
                           POne("Добавь домены и выбери для них стратегию.", 13, "sub"))), 18));
            for (int i = 0; i < lines.Count; ++i)
                root.Children.Add(PGap(PRuleRow(preset, lines[i], i, lines.Count), bottom: 6));
            return root;
        }
    }
}
