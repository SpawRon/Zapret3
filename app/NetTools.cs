using System;
using System.IO;
using System.Linq;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace Z3
{
    internal partial class Shell
    {
        int netSite;
        bool netComparing;
        readonly NetDns.Answer[][] netDnsResults = new NetDns.Answer[NetDns.Sites.Length][];
        readonly string[] netDnsTimes = new string[NetDns.Sites.Length];

        void NetCopy(string value)
        {
            if (preview || string.IsNullOrEmpty(value)) return;
            try { Clipboard.SetText(value); Notice("Адрес скопирован."); }
            catch (Exception) { Notice("Буфер обмена занят. Повтори попытку."); }
        }

        Button NetCopyButton(string value, string name)
        {
            var copy = Btn("", () => NetCopy(value), false, "\uE8C8");
            copy.ToolTip = "Скопировать " + name;
            copy.Padding = new Thickness(10, 4, 10, 4);
            AutomationProperties.SetName(copy, (string)copy.ToolTip);
            return copy;
        }

        async void NetCompare()
        {
            if (preview || netComparing) return;
            int index = netSite;
            if (!Confirm("Сравнить ответы для " + NetDns.Sites[index] + "?",
                "Windows и три публичных сервера получат запрос имени. Cloudflare, Google и Quad9 увидят домен и IP подключения. " +
                "Прямые запросы идут без шифрования по UDP на порт 53, в обход HTTP-прокси. Сайт не открывается.\n\n" +
                "Настройки сети останутся прежними. Результат останется в окне до закрытия.")) return;
            netComparing = true;
            RefreshPage();
            try
            {
                netDnsResults[index] = await NetDns.Compare(index);
                netDnsTimes[index] = DateTime.Now.ToString("HH:mm:ss");
            }
            catch (Exception) { if (!shut) Notice("Проверка DNS прервалась. Попробуй ещё раз."); }
            finally
            {
                netComparing = false;
                if (!shut && page == "dns") RefreshPage();
            }
        }

        FrameworkElement NetDnsRow(int i, NetDns.Answer answer)
        {
            string ip = NetDns.Servers[i];
            var source = Stack(Txt(NetDns.Sources[i], 14, "ink", true),
                Gap(Txt(ip == "" ? "Кэш, hosts и DNS" : ip, 12.5, "sub"), 0, 3));
            source.Width = 132;
            var leading = Line(source, ip == "" ? null : NetCopyButton(ip, "DNS " + ip));
            leading.Width = 190;
            var grid = new DockPanel();
            DockPanel.SetDock(leading, Dock.Left);
            grid.Children.Add(leading);
            string time = answer == null ? "" : (answer.Milliseconds < 1 ? "<1" : answer.Milliseconds.ToString()) + " мс";
            var timing = Txt(time, 13, "sub");
            timing.TextAlignment = TextAlignment.Right;
            timing.Width = 82;
            DockPanel.SetDock(timing, Dock.Right);
            grid.Children.Add(timing);
            var result = answer == null ? Txt(netComparing ? "Ожидание…" : "—", 13, "sub") :
                answer.Error.Length != 0 ? Txt(answer.Error, 13, "warn", true) :
                    Txt(string.Join("    ", answer.Addresses), 13.5, "green");
            grid.Children.Add(result);
            return Gap(Box(grid, 13), 0, 0, 0, 5);
        }

        FrameworkElement NetworkDnsPage()
        {
            var start = Btn(netComparing ? "Проверяем…" : "Сравнить DNS", NetCompare, true, "\uE9D9");
            start.IsEnabled = !netComparing;
            var choices = NetDns.Sites.Select((name, i) =>
            {
                var choice = PChip(name, netSite == i, () => { netSite = i; RefreshPage(); });
                choice.IsEnabled = !netComparing;
                return (FrameworkElement)choice;
            }).ToArray();
            var answers = netComparing ? null : netDnsResults[netSite];
            var p = Stack(Row(Heading("Настройка DNS"), start),
                Txt("Выбери сайт и сравни адреса IPv4, которые возвращают Windows и публичные DNS.", 14, "sub"),
                Gap(PStrip(choices), 0, 16, 0, 6));
            if (answers == null)
            {
                p.Children.Add(Gap(Box(Stack(Txt(netComparing ? "Запросы отправлены" : "Перед проверкой", 14, "ink", true),
                    Gap(Txt("Публичные серверы увидят выбранный домен и IP подключения. Запросы отправляются по UDP без шифрования только после подтверждения.", 13, "sub"), 0, 4)),
                    15, "active"), 0, 0, 0, 14));
            }
            else
            {
                var summary = Stack(Txt(NetDns.Summary(answers), 15, "ink", true),
                    Gap(Txt(netDnsTimes[netSite] + "    ·    Источников с IPv4 — " + answers.Count(r => r.Addresses.Length > 0) +
                        " из " + answers.Length, 13, "sub"), 0, 4));
                p.Children.Add(Gap(Box(Row(summary, Btn("Очистить", () => { netDnsResults[netSite] = null; RefreshPage(); })),
                    15, "active"), 0, 0, 0, 14));
            }
            var column = Txt("Источник", 12.5, "sub", true);
            column.Width = 190;
            p.Children.Add(Gap(Row(Line(column, Txt("Ответ IPv4", 12.5, "sub", true)), Txt("Время", 12.5, "sub", true)), 13, 0, 13, 7));
            for (int i = 0; i < NetDns.Sources.Length; ++i)
                p.Children.Add(NetDnsRow(i, answers == null ? null : answers[i]));
            p.Children.Add(Gap(Txt("У сайта может быть несколько адресов. На результат влияют регион, кэш и hosts. Разные IP сами по себе не доказывают подмену.", 13, "sub"), 0, 7));
            p.Children.Add(Row(Section("Активные адаптеры"), Gap(Btn("Обновить", RefreshPage, false, "\uE72C"), 0, 15, 0, 6)));
            if (!preview)
            {
                try
                {
                    var adapters = NetworkInterface.GetAllNetworkInterfaces().Where(a => a.OperationalStatus == OperationalStatus.Up &&
                        a.NetworkInterfaceType != NetworkInterfaceType.Loopback).ToArray();
                    foreach (var adapter in adapters)
                    {
                        var ips = adapter.GetIPProperties().DnsAddresses.Select(a => a.ToString()).ToArray();
                        p.Children.Add(Setting("\uE839", adapter.Name, ips.Length == 0 ? "DNS не указан" : string.Join("    ·    ", ips),
                            ips.Length == 0 ? null : NetCopyButton(string.Join(Environment.NewLine, ips), "DNS адаптера " + adapter.Name)));
                    }
                    if (adapters.Length == 0) p.Children.Add(Txt("Активные адаптеры не найдены.", 13, "sub"));
                }
                catch (Exception) { p.Children.Add(Txt("Windows не вернула сведения об адаптерах.", 13, "warn")); }
            }
            p.Children.Add(Setting("\uE713", "Назначение DNS", "Скопируй адрес нужного сервера и открой свойства подключения в Windows.",
                Btn("Параметры сети ↗", () => Open("ms-settings:network-status"))));
            return p;
        }

        string netDraft, netOriginal, netHostSearch = "", netHostIssue = "";
        NetHosts netReport;

        void NetReadHosts()
        {
            if (preview) return;
            try
            {
                string text = NetFiles.ReadHosts();
                netReport = new NetHosts(text);
                netDraft = netOriginal = text;
                netHostIssue = "";
            }
            catch (Exception)
            {
                if (netDraft == null) netDraft = netOriginal = "";
                netHostIssue = "Не удалось прочитать hosts. Проверь доступ, кодировку и размер файла до 2 МБ. Черновик можно редактировать.";
            }
        }

        void NetExport()
        {
            if (preview || string.IsNullOrEmpty(netDraft)) return;
            var save = new SaveFileDialog { Title = "Сохранить новую копию черновика", FileName = "hosts-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + ".txt",
                Filter = "Текст (*.txt)|*.txt", DefaultExt = ".txt", AddExtension = true, OverwritePrompt = false };
            try
            {
                if (save.ShowDialog(this) != true) return;
                NetFiles.Export(save.FileName, netDraft);
                Notice("Копия сохранена в UTF-8. Системный hosts не изменён.");
            }
            catch (InvalidDataException e) { Notice(e.Message); }
            catch (Exception) { Notice("Укажи новое имя .txt в доступной локальной папке. Перезапись отключена."); }
        }

        static void NetSelectLine(TextBox editor, int number)
        {
            editor.Focus();
            int start = editor.GetCharacterIndexFromLineIndex(number - 1);
            if (start < 0) return;
            int length = editor.GetLineLength(number - 1);
            editor.Select(start, Math.Max(0, length));
            editor.ScrollToLine(number - 1);
        }

        FrameworkElement NetFindings(TextBox editor)
        {
            if (netReport == null)
                return Box(Txt("Нажми «Проверить», чтобы найти ошибки и совпадения с каталогом в черновике.", 13, "sub"));
            var report = netReport;
            var p = Stack(Txt("Записей   " + report.Entries + "      Повторов   " + report.Duplicates +
                "      Строк с ошибками   " + report.Problems.Count + "      В каталоге   " + report.Matches.Count, 14, "ink", true));
            foreach (var items in new[] { report.Problems, report.Matches })
            {
                if (items.Count == 0) continue;
                bool error = items == report.Problems;
                var note = Txt("", 13, error ? "bad" : "warn");
                int index = 0;
                Action show = () => note.Text = (items.Count > 1 ? (index + 1) + "/" + items.Count + "    " : "") +
                    "Строка " + items[index].Number + "  ·  " + items[index].Note;
                show();
                var go = Btn("К строке", () => NetSelectLine(editor, items[index].Number));
                var next = items.Count == 1 ? null : Gap(Btn("Следующая", () =>
                {
                    index = (index + 1) % items.Count;
                    show();
                    NetSelectLine(editor, items[index].Number);
                }), 7);
                p.Children.Add(Gap(Row(Gap(note, 0, 0, 12), Line(go, next)), 0, 9));
            }
            if (report.Problems.Count == 0 && report.Entries > 0)
                p.Children.Add(Gap(Txt("Формат записей верный. Проверяй назначение каждого адреса отдельно.", 13, "sub"), 0, 6));
            return Box(p);
        }

        FrameworkElement NetworkHostsPage()
        {
            if (!preview && netDraft == null) NetReadHosts();
            var editor = Field("IP-адрес, затем одно или несколько имён через пробел", null);
            editor.AcceptsReturn = editor.AcceptsTab = true;
            editor.TextWrapping = TextWrapping.NoWrap;
            editor.VerticalContentAlignment = VerticalAlignment.Stretch;
            editor.HorizontalScrollBarVisibility = editor.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            editor.FontFamily = new FontFamily("Consolas");
            editor.Height = 232;
            editor.MaxLength = NetFiles.Limit;
            editor.Text = netDraft ?? "";
            editor.IsInactiveSelectionHighlightEnabled = true;
            AutomationProperties.SetName(editor, "Черновик hosts");
            var status = Txt("", 13, "sub");
            var export = Btn("Сохранить .txt", NetExport, false, "\uE74E");
            var report = new Border { Child = NetFindings(editor) };
            var validate = Btn("Проверить", () => { netReport = new NetHosts(editor.Text); report.Child = NetFindings(editor); }, true, "\uE73E");
            var read = Btn("Прочитать hosts", delegate
            {
                if (preview || netDraft != netOriginal && !Confirm("Заменить черновик?", "Правки в окне будут заменены содержимым системного hosts.")) return;
                NetReadHosts();
                RefreshPage();
            }, false, "\uE72C");
            var query = Field("Найти в черновике    Ctrl + F", null);
            query.Text = netHostSearch;
            var found = Txt("", 12.5, "sub");
            Action<bool> find = backwards =>
            {
                var word = query.Text;
                if (word.Length == 0) { query.Focus(); return; }
                int from = editor.SelectionStart;
                var text = editor.Text;
                int at = backwards ? (from == 0 ? -1 : text.LastIndexOf(word, from - 1, from, StringComparison.OrdinalIgnoreCase)) :
                    text.IndexOf(word, from + editor.SelectionLength, StringComparison.OrdinalIgnoreCase);
                if (at < 0) at = backwards ? text.LastIndexOf(word, StringComparison.OrdinalIgnoreCase) :
                    text.IndexOf(word, StringComparison.OrdinalIgnoreCase);
                if (at < 0) { found.Text = "Нет совпадений"; return; }
                editor.Select(at, word.Length);
                int line = editor.GetLineIndexFromCharacterIndex(at);
                if (line >= 0) editor.ScrollToLine(line);
                found.Text = "Строка " + (line + 1);
            };
            query.TextChanged += delegate { netHostSearch = query.Text; found.Text = ""; };
            var previous = Btn("Назад", () => find(true));
            var next = Btn("Далее", () => find(false));
            Action update = delegate
            {
                export.IsEnabled = editor.Text.Length > 0;
                status.Text = netDraft != netOriginal ? "Есть правки" : "Черновик";
                status.Foreground = B(netDraft != netOriginal ? "accent" : "sub");
            };
            update();
            editor.TextChanged += delegate
            {
                netDraft = editor.Text;
                if (netReport != null) { netReport = null; report.Child = NetFindings(editor); }
                found.Text = "";
                update();
            };
            var root = Stack(Heading("Редактор hosts"),
                Txt("Редактируй копию в этом окне. При закрытии черновик исчезнет. Системный файл Windows останется без изменений.", 14, "sub"),
                netHostIssue.Length == 0 ? null : Gap(Txt(netHostIssue, 13, "warn"), 0, 12),
                Gap(Row(status, Line(read, Gap(export, 8), Gap(validate, 8))), 0, 17, 0, 10),
                Row(query, Line(Gap(found, 9), Gap(previous, 8), Gap(next, 7))), Gap(editor, 0, 8, 0, 10), report,
                Section("Формат строки"),
                Txt("Сначала IPv4 или IPv6, затем имена через пробел или табуляцию. Текст после # считается комментарием. В списке совпадений учитываются поддомены.", 13, "sub"));
            root.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
            {
                if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control)
                { query.Focus(); query.SelectAll(); e.Handled = true; }
                if (e.Key == Key.F3 || e.Key == Key.Enter && query.IsKeyboardFocused)
                { find((Keyboard.Modifiers & ModifierKeys.Shift) != 0); e.Handled = true; }
            };
            return root;
        }
    }
}
