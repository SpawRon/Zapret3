using System;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Z3
{
    internal partial class Shell
    {
        sealed class PDomainDraft
        {
            public string Extra, Exclude;
        }
        // Keep edits across page navigation, in memory only, and never apply them to
        // another preset. Removing a preset releases its draft with the preset itself.
        readonly ConditionalWeakTable<Preset, PDomainDraft> pDrafts =
            new ConditionalWeakTable<Preset, PDomainDraft>();

        static string PDomainText(string raw)
        {
            return (raw ?? "").Replace(",", "\r\n");
        }

        static string PDomainLines(string input)
        {
            return input.Replace("\r\n", "\n");
        }

        TextBox PDomainEditor(string name, string text)
        {
            var field = Field("", null);
            field.ToolTip = name;
            AutomationProperties.SetName(field, name);
            field.Text = text;
            field.AcceptsReturn = true;
            field.TextWrapping = TextWrapping.Wrap;
            field.Height = 205;
            field.Padding = new Thickness(11, 8, 8, 8);
            field.VerticalContentAlignment = VerticalAlignment.Stretch;
            field.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            field.HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled;
            field.IsReadOnly = Locked;
            return field;
        }

        FrameworkElement PDomainCard(string label, string description, TextBox input, string color)
        {
            var meter = POne("", 12, "sub");
            var hint = PGap(POne("example.org", 14, "sub"), left: 13, top: 9);
            hint.IsHitTestVisible = false;
            hint.VerticalAlignment = VerticalAlignment.Top;
            var edit = new Grid();
            edit.Children.Add(input);
            edit.Children.Add(hint);
            Action count = delegate
            {
                string raw = PDomainLines(input.Text);
                hint.Visibility = raw.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                if (raw.Length > 4096)
                {
                    meter.Text = raw.Length + " / 4096";
                    meter.Foreground = B("bad");
                    meter.ToolTip = "Превышено число знаков с разделителями";
                    return;
                }
                int n = raw.Split(new[] { ',', ' ', '\n', '\r', '\t' }, StringSplitOptions.RemoveEmptyEntries).Length;
                meter.Text = n + " / 256";
                meter.Foreground = B(n > 256 ? "bad" : "sub");
                meter.ToolTip = "Знаков с разделителями  ·  " + raw.Length + " / 4096";
            };
            input.TextChanged += delegate { count(); };
            count();
            var heading = Row(POne(label, 15, color, true), meter);
            return Box(PStack(heading, PGap(Txt(description, 13, "sub"), bottom: 11, top: 5), edit), 14, "card", 9);
        }

        FrameworkElement DomainsPage()
        {
            Preset preset = current;
            string originalExtra = PDomainText(preset.Extra);
            string originalSkip = PDomainText(preset.Exclude);
            var root = PHeading("Списки сайтов");
            root.Children.Add(PGap(Row(POne(preset.Name, 16, "ink", true),
                Line(PGap(Btn("Свои профили", () => Go("rules"), false, "\uE710"), 8),
                     Btn("Режим DPI", () => Go("mode"), false, "\uE713"))), bottom: 14));
            PDomainDraft draft;
            bool pending = pDrafts.TryGetValue(preset, out draft);
            var extra = PDomainEditor("Свои сайты", pending && !Locked ? draft.Extra : originalExtra);
            var exclude = PDomainEditor("Исключения", pending && !Locked ? draft.Exclude : originalSkip);
            var columns = new PColumns(2, 336, 11);
            columns.Children.Add(PDomainCard("Свои сайты", preset.All ? "Уже включены в режиме «Все сайты»." :
                "Добавляются к включённым профилям.", extra, "accent"));
            columns.Children.Add(PDomainCard("Исключения", "Пропускаются в обоих режимах.", exclude, "ink"));
            root.Children.Add(columns);
            var state = Txt("", 13, "sub");
            var issue = Txt("", 13, "bad");
            issue.Visibility = Visibility.Collapsed;
            root.Children.Add(PGap(issue, top: 10));
            var apply = PEditable(Btn("Применить", delegate
            {
                if (!PCanEdit() || preset != current) return;
                var proposed = preset.Copy();
                string problem = null;
                TextBox target = extra;
                try
                {
                    proposed.Extra = Profiles.Normalize(PDomainLines(extra.Text));
                    target = exclude;
                    proposed.Exclude = Profiles.Normalize(PDomainLines(exclude.Text));
                    target = null;
                    problem = Profiles.Validate(proposed);
                }
                catch (ArgumentException e)
                {
                    problem = (target == extra ? "Свои сайты. " : "Исключения. ") + e.Message;
                }
                if (problem != null)
                {
                    issue.Text = problem;
                    issue.Visibility = Visibility.Visible;
                    if (target != null) target.Focus();
                    return;
                }
                preset.Extra = proposed.Extra;
                preset.Exclude = proposed.Exclude;
                pDrafts.Remove(preset);
                Save();
                RefreshPage();
            }, true, "\uE73E"));
            var undo = PEditable(Btn("Отменить правки", delegate
            {
                if (!PCanEdit()) return;
                pDrafts.Remove(preset);
                RefreshPage();
            }));
            root.Children.Add(PGap(Row(state, Line(PGap(undo, 8), apply)), top: 14));
            root.Children.Add(PGap(Txt("Как указать сайты", 17, "ink", true), top: 24, bottom: 7));
            root.Children.Add(Txt("Введи домены без https://, порта и пути. Разделяй их новой строкой, запятой или пробелом. " +
                "Каждое имя включает поддомены. Повторы убираются при сохранении.", 13, "sub"));
            root.Children.Add(PGap(Txt("В разделе «Свои профили» можно задать отдельную стратегию HTTPS для группы сайтов. " +
                "Исключения и выключенные профили имеют приоритет. " +
                "В каждом списке до 256 доменов и 4096 знаков.", 13, "sub"), top: 6));
            Action update = delegate
            {
                issue.Visibility = Visibility.Collapsed;
                bool dirty = extra.Text != originalExtra || exclude.Text != originalSkip;
                apply.IsEnabled = undo.IsEnabled = dirty && !Locked;
                if (Locked)
                {
                    state.Text = pending ? "Показаны применённые списки. Черновик сохранён в окне." : "";
                    return;
                }
                pDrafts.Remove(preset);
                if (dirty)
                    pDrafts.Add(preset, new PDomainDraft { Extra = extra.Text, Exclude = exclude.Text });
                state.Text = dirty ? "Черновик до закрытия окна" : "Правок нет";
            };
            extra.TextChanged += delegate { update(); };
            exclude.TextChanged += delegate { update(); };
            update();
            return root;
        }
    }
}
