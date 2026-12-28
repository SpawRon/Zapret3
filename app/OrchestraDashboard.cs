using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Z3
{
    internal partial class Shell
    {
        static readonly string[] OrchestraLabels = { "Ответ", "Сбой", "Смена", "Проба" };
        static readonly string[] OrchestraColors = { "green", "bad", "warn", "accent" };

        static Grid OrchestraCells(double[] widths, params FrameworkElement[] elements)
        {
            var grid = new Grid();
            for (int i = 0; i < widths.Length; i++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = widths[i] > 0 ?
                    new GridLength(widths[i]) : new GridLength(-widths[i], GridUnitType.Star) });
                Grid.SetColumn(elements[i], i);
                grid.Children.Add(elements[i]);
            }
            return grid;
        }

        void OrchestraDashboard(StackPanel root, OrchestraRun run, Action updateStatus)
        {
            var tiles = new UniformGrid { Columns = 4, Margin = new Thickness(0, 0, -7, 0) };
            string[] labels = { "Доля ответов", "Ответы", "Сбои", "Переключения" };
            string[] tones = { "accent", "green", "bad", "warn" };
            var numbers = new TextBlock[4];
            for (int i = 0; i < labels.Length; i++)
            {
                numbers[i] = POne("—", 22, "sub", true);
                var tile = Box(Stack(POne(labels[i], 12.5, "sub"), Gap(numbers[i], 0, 4)), 12);
                tiles.Children.Add(Gap(tile, 0, 0, 7));
            }
            var stamp = POne("", 12.5, "sub");
            var title = run == null ? "Статистика сеанса" : run.End.HasValue ? "Завершённый сеанс" : "Текущий сеанс";
            root.Children.Add(Gap(Row(Txt(title, 18, "ink", true), stamp), 0, 17, 0, 10));
            root.Children.Add(tiles);

            var columns = new PColumns(2, 330, 8);
            var chart = new OrchestraGraph(this);
            columns.Children.Add(chart.View);
            var top = new TextBlock[3];
            var amount = new TextBlock[3];
            var ranks = new FrameworkElement[3];
            var key = POne("События   ·   Доля ответов", 11.5, "sub");
            key.Visibility = Visibility.Collapsed;
            var group = Stack(Row(POne("Активность по профилям", 14, "ink", true),
                Line(key, Gap(PIcon("\uE76C", "accent", 12), 10))));
            for (int i = 0; i < top.Length; i++)
            {
                top[i] = POne("", 12.5);
                amount[i] = POne("", 12.5, "sub");
                ranks[i] = Gap(Row(top[i], Gap(amount[i], 8)), 0, 8);
                ranks[i].Visibility = Visibility.Collapsed;
                group.Children.Add(ranks[i]);
            }
            var empty = Gap(Txt("Здесь появятся три профиля с наибольшим числом событий. Нажми, чтобы посмотреть все сайты и стратегии.", 13, "sub"), 0, 8);
            group.Children.Add(empty);
            var details = Tap(group, () => Go("orchsites"), "Все сайты и стратегии");
            details.Padding = new Thickness(14);
            columns.Children.Add(details);
            root.Children.Add(Gap(columns, 0, 8));
            root.Children.Add(Gap(Txt("Ответ означает, что соединение передало данные. Код HTTP и содержимое страницы не проверяются. Доля учитывает только ответы и сбои.", 12.5, "sub"), 0, 8));

            var feed = OrchestraFeed(root, run);
            long lastEvents = -1;
            long lastMinute = -1;
            Action draw = delegate
            {
                DateTime until = run == null ? DateTime.UtcNow : run.End ?? DateTime.UtcNow;
                if (run != null)
                {
                    if (run.End.HasValue)
                    {
                        stamp.Text = orchestraHistory ? (run.Total.Events == 0 ? "" : "Всего событий   " + run.Total.Events) :
                            run.Name + "    ·    " + OrchestraTime(run);
                        stamp.MaxWidth = 308;
                        stamp.ToolTip = stamp.Text;
                    }
                    else
                    {
                        TimeSpan elapsed = until - run.Start;
                        stamp.Text = "С " + run.Start.ToLocalTime().ToString("HH:mm:ss") + "    ·    " +
                            Math.Max(0, (int)elapsed.TotalHours).ToString("00") + ":" + Math.Abs(elapsed.Minutes).ToString("00") +
                            ":" + Math.Abs(elapsed.Seconds).ToString("00");
                    }
                }
                long minute = until.Ticks / TimeSpan.TicksPerMinute;
                long events = run == null ? 0 : run.Total.Events;
                if (minute != lastMinute || events != lastEvents) chart.Draw(run, until);
                lastMinute = minute;
                if (lastEvents == events) return;
                lastEvents = events;
                updateStatus();
                if (run != null && events > 0)
                {
                    var total = run.Total;
                    string[] values = { total.Share, total.Replies.ToString("N0"), total.Misses.ToString("N0"), total.Changes.ToString("N0") };
                    for (int i = 0; i < numbers.Length; i++)
                    {
                        numbers[i].Text = values[i];
                        numbers[i].ToolTip = labels[i] + "   " + values[i];
                        numbers[i].Foreground = B(values[i] == "—" || values[i] == "0" ? "sub" : tones[i]);
                    }
                    empty.Visibility = Visibility.Collapsed;
                    key.Visibility = Visibility.Visible;
                    int pos = 0;
                    foreach (var service in run.Services.OrderByDescending(row => row.Value.Events).Take(3))
                    {
                        ranks[pos].Visibility = Visibility.Visible;
                        top[pos].Text = OrchestraName(service.Key);
                        amount[pos].Text = service.Value.Events + "    ·    " + service.Value.Share;
                        top[pos].ToolTip = amount[pos].ToolTip = top[pos].Text + "\nСобытий " + service.Value.Events +
                            "   ·   Доля ответов " + service.Value.Share;
                        pos++;
                    }
                }
                feed();
            };
            draw();
            OrchestraObserve(root, draw, true);
        }

        // Stable graph cells keep tooltips and layout intact as events arrive.
        sealed class OrchestraGraph
        {
            internal readonly FrameworkElement View;
            readonly Border[] good = new Border[60], bad = new Border[60];
            readonly StackPanel[] bars = new StackPanel[60];
            readonly TextBlock from, to, noData;
            internal OrchestraGraph(Shell shell)
            {
                var grid = new UniformGrid { Columns = 60, Height = 50 };
                for (int i = 0; i < 60; i++)
                {
                    good[i] = shell.Box(null, 0, "green", 1);
                    bad[i] = shell.Box(null, 0, "bad", 1);
                    var baseLine = shell.Box(null, 0, "line", 1);
                    baseLine.Height = 2;
                    bars[i] = shell.Stack(bad[i], good[i], baseLine);
                    bars[i].VerticalAlignment = VerticalAlignment.Bottom;
                    grid.Children.Add(shell.Gap(bars[i], 0, 0, 1));
                }
                noData = shell.POne("За час нет ответов или сбоев", 12.5, "sub");
                noData.HorizontalAlignment = HorizontalAlignment.Center;
                var layer = new Grid();
                layer.Children.Add(grid);
                layer.Children.Add(noData);
                from = shell.POne("", 11.5, "sub");
                to = shell.POne("", 11.5, "sub");
                var legend = shell.Line(shell.POne("●  Ответы", 11.5, "green"), shell.Gap(shell.POne("●  Сбои", 11.5, "bad"), 11));
                View = shell.Box(shell.Stack(shell.Row(shell.POne("Последний час", 14, "ink", true), legend),
                    shell.Gap(layer, 0, 8, 0, 4), shell.Row(from, to)), 14);
                AutomationProperties.SetName(View, "Ответы и сбои по минутам за последний час");
            }

            internal void Draw(OrchestraRun run, DateTime utc)
            {
                DateTime first = utc.AddMinutes(-59);
                long peak = 0;
                for (int i = 0; i < 60; i++)
                {
                    var cell = run == null ? null : run.At(first.AddMinutes(i));
                    if (cell != null) peak = Math.Max(peak, cell.Outcomes);
                }
                for (int i = 0; i < 60; i++)
                {
                    var time = first.AddMinutes(i);
                    var cell = run == null ? null : run.At(time);
                    bool visible = cell != null && cell.Outcomes > 0;
                    good[i].Height = !visible || cell.Replies == 0 ? 0 : Math.Max(2, 44.0 * cell.Replies / peak);
                    bad[i].Height = !visible || cell.Misses == 0 ? 0 : Math.Max(2, 44.0 * cell.Misses / peak);
                    bars[i].ToolTip = !visible ? null : time.ToLocalTime().ToString("HH:mm") +
                        "    ·    Ответы " + cell.Replies + "    ·    Сбои " + cell.Misses;
                }
                noData.Text = run == null ? "График появится после первых результатов" : "За час нет ответов или сбоев";
                noData.Visibility = peak == 0 ? Visibility.Visible : Visibility.Collapsed;
                from.Text = run == null ? "" : first.ToLocalTime().ToString("HH:mm");
                to.Text = run == null ? "" : utc.ToLocalTime().ToString("HH:mm");
            }
        }

        static string OrchestraLine(OrchestraRun.Entry item)
        {
            return item.Utc.ToLocalTime().ToString("HH:mm:ss") + "    " + OrchestraLabels[item.Result] +
                "    " + OrchestraName(item.Profile) + "    " + Catalog.Names[item.Strategy];
        }

        Action OrchestraFeed(StackPanel root, OrchestraRun run)
        {
            const int perPage = 12;
            int pageIndex = 0;
            var count = POne("", 12.5, "sub");
            var header = Txt("Лента событий", 18, "ink", true);
            var list = Stack();
            var important = Stack();
            var pageInfo = POne("", 12.5, "sub");
            var matches = new List<OrchestraRun.Entry>();
            Action draw = null;
            var newer = PButton(PIcon("\uE76B", "ink"), "Более новые события", delegate { pageIndex--; draw(); });
            var older = PButton(PIcon("\uE76C", "ink"), "Более ранние события", delegate { pageIndex++; draw(); });
            var copy = Btn("Копировать", delegate
            {
                if (preview || matches.Count == 0) return;
                try
                {
                    Clipboard.SetText(String.Join(Environment.NewLine, matches.Select(OrchestraLine)));
                    Notice("Скопировано событий   ·   " + matches.Count);
                }
                catch (Exception) { Notice("Буфер обмена занят. Повтори попытку."); }
            }, false, "\uE8C8");
            copy.ToolTip = "Копировать все события по фильтру, до 500 строк";
            var paging = Line(newer, Gap(pageInfo, 6, 0, 6), older);
            var field = PSearch("Сайт, стратегия или событие", value =>
            {
                pageIndex = 0;
                orchestraFeedQuery = value;
                draw();
            }, orchestraFeedQuery);
            root.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
                {
                    field.Focus();
                    field.SelectAll();
                    e.Handled = true;
                }
            };
            Action filter = null;
            filter = delegate
            {
                important.Children.Clear();
                var toggle = PChip("Сбои и смены", orchestraImportant, delegate
                {
                    orchestraImportant = !orchestraImportant;
                    pageIndex = 0;
                    filter();
                    draw();
                });
                important.Children.Add(toggle);
            };
            filter();
            root.Children.Add(Gap(Row(header, Line(important, Gap(copy, 8))), 0, 15, 0, 8));
            root.Children.Add(Gap(Row(field, Gap(paging, 15)), 0, 0, 0, 8));
            root.Children.Add(list);
            root.Children.Add(Gap(count, 0, 6));
            draw = delegate
            {
                matches.Clear();
                if (run != null)
                {
                    foreach (var item in run.Feed.Reverse())
                    {
                        if (orchestraImportant && item.Result != 1 && item.Result != 2) continue;
                        if (orchestraFeedQuery.Length == 0 || PMatches(OrchestraLine(item), orchestraFeedQuery)) matches.Add(item);
                    }
                }
                list.Children.Clear();
                int pages = Math.Max(1, (matches.Count + perPage - 1) / perPage);
                pageIndex = Math.Max(0, Math.Min(pageIndex, pages - 1));
                pageInfo.Text = (pageIndex + 1) + " из " + pages;
                newer.IsEnabled = pageIndex > 0;
                older.IsEnabled = pageIndex + 1 < pages;
                paging.Visibility = pages > 1 ? Visibility.Visible : Visibility.Collapsed;
                copy.IsEnabled = matches.Count > 0 && !preview;
                count.Text = run == null || run.Feed.Count == 0 ? "" : "По фильтру " + matches.Count +
                    "   ·   В ленте " + run.Feed.Count + " из " + run.Total.Events + "   ·   Новые сверху";
                if (matches.Count == 0)
                {
                    string note = run != null && run.Feed.Count != 0 ? "По этим условиям событий нет." :
                        run == null ? "Запусти оркестратор и открой сайт. Здесь будут видны пробы, ответы, сбои и смены стратегий." :
                        run.End.HasValue ? "За этот запуск событий не поступило." :
                        "Ждём события от ядра. Открой сайт по HTTPS в приложении, которое входит в пресет.";
                    list.Children.Add(Box(Txt(note, 13, "sub")));
                    return;
                }
                double[] widths = { 76, 80, -1.12, -1 };
                list.Children.Add(Gap(OrchestraCells(widths, POne("Время", 12, "sub"), POne("Событие", 12, "sub"),
                    POne("Профиль", 12, "sub"), POne("Стратегия", 12, "sub")), 10, 4, 10, 5));
                foreach (var item in matches.Skip(pageIndex * perPage).Take(perPage))
                {
                    var row = OrchestraCells(widths, POne(item.Utc.ToLocalTime().ToString("HH:mm:ss"), 12.5, "sub"),
                        POne(OrchestraLabels[item.Result], 13, OrchestraColors[item.Result], true),
                        Gap(POne(OrchestraName(item.Profile), 13), 0, 0, 10),
                        POne(Catalog.Names[item.Strategy], 13, "sub"));
                    var box = Box(row, 10);
                    box.ToolTip = OrchestraLine(item);
                    list.Children.Add(Gap(box, 0, 0, 0, 3));
                }
            };
            return draw;
        }
    }
}
