using System;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Z3
{
    internal partial class Shell
    {
        sealed class PAppsDraft
        {
            public bool Only;
            public string Text;
        }

        readonly ConditionalWeakTable<Preset, PAppsDraft> pAppsDrafts =
            new ConditionalWeakTable<Preset, PAppsDraft>();

        static string PFileName(string name)
        {
            // A single selection must never turn into several entries, even if a
            // Windows filename contains a separator accepted by the list editor.
            if (String.IsNullOrEmpty(name) || name.IndexOfAny(new[] { ',', ' ', '\t', '\n', '\r' }) >= 0)
                throw new ArgumentException("Выбери EXE с именем без пробелов и запятых.");
            return Profiles.NormalizeApps(name);
        }

        void PPickExe(Preset preset, TextBox input, TextBlock error)
        {
            if (preset != current || !PCanEdit()) return;
            var dialog = new OpenFileDialog {
                Title = "Добавить имя программы", Filter = "Программа (*.exe)|*.exe",
                CheckFileExists = true, DereferenceLinks = false, Multiselect = false
            };
            try
            {
                if (dialog.ShowDialog(this) != true || preset != current || !PCanEdit()) return;
                // Do not open the file, store its full path or inspect its contents.
                string name = PFileName(dialog.SafeFileName);
                input.AppendText((input.Text.Length == 0 ? "" : "\r\n") + name);
                input.CaretIndex = input.Text.Length;
                input.ScrollToEnd();
                input.Focus();
                error.Visibility = Visibility.Collapsed;
                return;
            }
            catch (ArgumentException e) { error.Text = e.Message; }
            catch (Exception) { error.Text = "Не удалось выбрать файл. Введи имя программы вручную."; }
            error.Visibility = Visibility.Visible;
        }

        FrameworkElement AppsPage()
        {
            var preset = current;
            string original = PDomainText(Profiles.NormalizeApps(preset.Apps));
            PAppsDraft saved;
            bool pending = pAppsDrafts.TryGetValue(preset, out saved);
            var draft = !Locked && pending ? saved : new PAppsDraft { Text = original, Only = preset.OnlyApps };

            var root = PHeading("Программы");
            root.Children.Add(PGap(Row(POne(preset.Name, 16, "ink", true),
                Line(PGap(Btn("Профили", () => Go("profiles"), false, "\uE768"), 8),
                    Btn("Режим DPI", () => Go("mode"), false, "\uE713"))), bottom: 14));
            var mode = new PColumns(2, 255, 9);
            root.Children.Add(PGap(mode, bottom: 10));

            var list = PDomainEditor("Имена файлов .exe", draft.Text);
            var error = Txt("", 13, "bad");
            error.Visibility = Visibility.Collapsed;
            var count = POne("", 13, "sub");
            var browse = PEditable(Btn("Выбрать EXE", () => PPickExe(preset, list, error), false, "\uE8B7"));
            var hint = PGap(POne("firefox.exe", 14, "sub"), left: 13, top: 9);
            hint.VerticalAlignment = VerticalAlignment.Top;
            hint.IsHitTestVisible = false;
            var editor = new Grid();
            editor.Children.Add(list);
            editor.Children.Add(hint);
            root.Children.Add(Box(PStack(Row(POne("Имена файлов", 15, "ink", true), browse),
                PGap(Txt("По одному имени с расширением .exe на строку или через запятую. " +
                    "Разрешены латинские буквы, цифры, дефис, точка и подчёркивание.", 13, "sub"), top: 6, bottom: 10),
                editor, PGap(count, top: 7))));
            root.Children.Add(PGap(error, top: 9));

            var state = Txt("", 13, "sub");
            var apply = PEditable(Btn("Применить", delegate
            {
                if (current != preset || !PCanEdit()) return;
                var proposed = preset.Copy();
                try
                {
                    string names = Profiles.NormalizeApps(PDomainLines(list.Text));
                    proposed.Apps = names.Length > 0 ? names : null;
                    proposed.OnlyApps = draft.Only;
                    string problem = Profiles.Validate(proposed);
                    if (problem != null) throw new ArgumentException(problem);
                }
                catch (ArgumentException e)
                {
                    error.Text = e.Message;
                    error.Visibility = Visibility.Visible;
                    list.Focus();
                    return;
                }
                preset.Apps = proposed.Apps;
                preset.OnlyApps = proposed.OnlyApps;
                pAppsDrafts.Remove(preset);
                Save();
                RefreshPage();
            }, true, "\uE73E"));
            var undo = PEditable(Btn("Отменить правки", delegate
            {
                if (current != preset || !PCanEdit()) return;
                pAppsDrafts.Remove(preset);
                RefreshPage();
            }));
            root.Children.Add(PGap(Row(state, Line(PGap(undo, 8), apply)), top: 14));
            root.Children.Add(PGap(Txt("Выбор файла добавляет только имя. Программа не запускается. " +
                "Правило действует для всех процессов с таким именем, независимо от папки.", 13, "sub"), top: 20));
            root.Children.Add(PGap(Txt("Встроенные исключения для VPN сохраняются. " +
                "Процессы, которые не удалось определить, пропускаются.", 13, "sub"), top: 6));

            Action update = delegate
            {
                error.Visibility = Visibility.Collapsed;
                hint.Visibility = list.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                int length = PDomainLines(list.Text).Length;
                count.Text = length + " / 4096";
                count.Foreground = B(length > 4096 ? "bad" : "sub");
                bool dirty = draft.Only != preset.OnlyApps || list.Text != original;
                apply.IsEnabled = undo.IsEnabled = !Locked && dirty;
                if (Locked || preset != current)
                {
                    state.Text = pending ? "Показаны сохранённые настройки. Черновик остался в окне." : "";
                    return;
                }
                draft.Text = list.Text;
                pAppsDrafts.Remove(preset);
                if (dirty) pAppsDrafts.Add(preset, draft);
                state.Text = dirty ? "Черновик до закрытия окна" : "Правок нет";
            };
            Action drawMode = null;
            drawMode = delegate
            {
                mode.Children.Clear();
                foreach (bool only in new[] { false, true })
                    mode.Children.Add(PChoice(only ? "Только из списка" : "Исключить из обработки",
                        only ? "Обрабатывать только выбранные программы." :
                            "Пропускать выбранные программы. Список можно оставить пустым.", draft.Only == only,
                        delegate
                        {
                            if (current != preset || !PCanEdit()) return;
                            draft.Only = only;
                            drawMode();
                            update();
                        }));
            };
            list.TextChanged += delegate { update(); };
            drawMode();
            update();
            return root;
        }
    }
}
