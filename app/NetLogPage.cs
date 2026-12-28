using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Microsoft.Win32;

namespace Z3
{
    internal partial class Shell
    {
        NetLog netLog;
        string netLogQuery = "";
        NetLog.Kind netCategory;
        int netLogPage;
        const int NetPageSize = 25;
        static readonly string[] NetLabels = { "Все", "Ошибки", "Предупреждения", "Остальные" };

        void NetSetLog(NetLog log)
        {
            netLog = log;
            netCategory = NetLog.Kind.All;
            netLogPage = 0;
            netLogQuery = "";
        }

        void NetOpenLog()
        {
            if (preview) return;
            var picker = new OpenFileDialog { Title = "Журнал winws2", Filter = "Журнал (*.txt, *.log)|*.txt;*.log",
                Multiselect = false, CheckFileExists = true, DereferenceLinks = false };
            try
            {
                if (picker.ShowDialog(this) != true) return;
                var log = new NetLog(NetFiles.ReadLog(picker.FileName));
                if (log.Lines.Count == 0) { Notice("В файле нет записей. Выбери другой журнал."); return; }
                NetSetLog(log);
                RefreshPage();
            }
            catch (InvalidDataException e) { Notice(e.Message); }
            catch (Exception) { Notice("Не удалось прочитать журнал. Проверь доступ к локальному файлу."); }
        }

        FrameworkElement NetLogRow(NetLog.Entry line, bool showAdvice)
        {
            string key = line.Category == NetLog.Kind.Error ? "bad" : line.Category == NetLog.Kind.Warning ? "warn" : "sub";
            string level = line.Category == NetLog.Kind.Error ? "Ошибка" : line.Category == NetLog.Kind.Warning ? "Внимание" : "Запись";
            var number = Txt("№ " + line.Number, 12.5, "sub");
            number.Width = 65;
            var badge = Txt(level, 12, key, true);
            badge.Width = 85;
            var label = Line(number, badge);
            DockPanel.SetDock(label, Dock.Left);
            var row = new DockPanel();
            row.Children.Add(label);
            var text = Txt(line.Text, 13);
            if (line.Text.Length > 240)
            {
                string sample = line.Text.Substring(0, char.IsHighSurrogate(line.Text[239]) ? 239 : 240) + "…";
                text.Text = sample;
                var toggle = PButton(text, "Развернуть или свернуть строку " + line.Number,
                    () => text.Text = text.Text == sample ? line.Text : sample, padX: 0, padY: 0);
                row.Children.Add(toggle);
            }
            else row.Children.Add(text);
            var advice = showAdvice ? Gap(Txt(line.Advice, 13, "accent"), 0, 7) : null;
            return Gap(Box(Stack(row, advice), 12), 0, 0, 0, 4);
        }

        FrameworkElement NetworkLogPage()
        {
            var open = Btn(netLog == null ? "Открыть файл" : "Другой файл", NetOpenLog, true, "\uE8B7");
            var root = Stack(Row(Heading("Разбор журнала winws2"), open),
                Txt("Приложение ищет сообщения об ошибках и предупреждения по словам в строках. Номера строк соответствуют исходному файлу.", 14, "sub"));
            if (netLog == null)
            {
                root.Children.Add(Gap(Box(Stack(Txt("Выбери журнал на этом компьютере", 16, "ink", true),
                    Gap(Txt("TXT или LOG до 2 МБ и 50 000 непустых строк. Поддерживаются UTF-8, UTF-16 с BOM и Windows-1251.", 13, "sub"), 0, 5),
                    Gap(Txt("Адреса, имена и пути из журнала останутся в памяти окна. Приложение не отправляет файл и не сохраняет его копию.", 13, "sub"), 0, 6)),
                    17, "active"), 0, 18));
                root.Children.Add(Section("Что можно проверить"));
                root.Children.Add(Setting("\uE7BA", "Запуск WinDivert", "Проблемы с доступом, файлами драйвера и подписью.", null));
                root.Children.Add(Setting("\uE713", "Параметры запуска", "Неизвестные опции, ошибки в Lua и загрузке списков.", null));
                root.Children.Add(Setting("\uE839", "Подключение", "Сообщения о тайм-аутах и конфликтах с другими экземплярами.", null));
                return root;
            }

            var chips = new Border();
            var pager = new Border();
            var rows = new StackPanel();
            var searchBox = Field("Найти в журнале    Ctrl + F", null);
            searchBox.Text = netLogQuery;
            Action draw = null;
            draw = delegate
            {
                var log = netLog;
                chips.Child = PStrip(NetLabels.Select((label, index) =>
                {
                    var kind = (NetLog.Kind)index;
                    return (FrameworkElement)PChip(label + "  " + log.Counts[index], kind == netCategory, delegate
                    {
                        netCategory = kind;
                        netLogPage = 0;
                        draw();
                    });
                }).ToArray());
                var filtered = log.Filter(netCategory, netLogQuery).ToList();
                int start = NetPageSize * netLogPage;
                int end = Math.Min(filtered.Count, start + NetPageSize);
                var previous = Btn("Назад", () => { netLogPage--; draw(); });
                var next = Btn("Далее", () => { netLogPage++; draw(); });
                previous.IsEnabled = start > 0;
                next.IsEnabled = end < filtered.Count;
                string status = filtered.Count == 0 ? "Совпадений нет" : "Показаны " + (start + 1) + "–" + end + " из " + filtered.Count;
                pager.Child = Row(Txt(status, 13, "sub", true), Line(previous, Gap(next, 7)));
                rows.Children.Clear();
                if (filtered.Count == 0)
                    rows.Children.Add(PEmpty("Смени категорию или очисти строку поиска."));
                var seen = new HashSet<string>();
                for (int i = start; i < end; i++)
                {
                    var item = filtered[i];
                    rows.Children.Add(NetLogRow(item, item.Advice != null && seen.Add(item.Advice)));
                }
            };
            searchBox.TextChanged += delegate { netLogQuery = searchBox.Text; netLogPage = 0; draw(); };
            root.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
                { searchBox.Focus(); searchBox.SelectAll(); e.Handled = true; }
            };
            draw();
            root.Children.Add(Gap(chips, 0, 16, 0, 4));
            root.Children.Add(Row(searchBox, Gap(Btn("Убрать из окна", () => { NetSetLog(null); RefreshPage(); }), 8)));
            root.Children.Add(Gap(Txt("Копия только в памяти окна. Подсказка появляется у первого совпадения на странице. Длинные строки раскрываются по нажатию.", 12.5, "sub"), 0, 7));
            root.Children.Add(Gap(pager, 0, 10, 0, 10));
            root.Children.Add(rows);
            return root;
        }
    }
}
