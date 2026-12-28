using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Z3
{
    internal partial class Shell
    {
        const int PMax = 80;
        const int PNameLength = 48;
        readonly HashSet<string> pFoldedSets = new HashSet<string>();

        FrameworkElement PresetsPage()
        {
            var results = new StackPanel();
            var own = new StackPanel();
            var page = new StackPanel();
            Action<string> render = query =>
            {
                results.Children.Clear();
                var matches = data.Presets.Where(p => p != current && PMatches(p.Name, query)).ToList();
                const string pins = "Закреплённые", all = "Все сайты", some = "Только профили и свои сайты";
                foreach (string group in new[] { pins, all, some })
                {
                    var items = matches.Where(p => (data.Pinned.Contains(data.Presets.IndexOf(p))
                        ? pins : p.All ? all : some) == group).ToList();
                    if (items.Count == 0) continue;
                    bool folded = pFoldedSets.Contains(group) && String.IsNullOrWhiteSpace(query);
                    var tiles = new PColumns(3, 247, 6);
                    foreach (var item in items) tiles.Children.Add(PPresetTile(item));
                    var arrow = PIcon(folded ? "\uE76C" : "\uE70D", "sub", 11);
                    var line = new Border { Background = B("line"), Height = 1 };
                    var head = new DockPanel();
                    head.Children.Add(PGap(arrow, 9));
                    head.Children.Add(PGap(POne(group, 13, "ink", true), 8));
                    head.Children.Add(PGap(POne(items.Count.ToString(), 12, "sub"), 12));
                    head.Children.Add(line);
                    var toggle = PButton(head, group, delegate
                    {
                        folded = !folded;
                        tiles.Visibility = folded ? Visibility.Collapsed : Visibility.Visible;
                        arrow.Text = folded ? "\uE76C" : "\uE70D";
                        if (folded) pFoldedSets.Add(group);
                        else pFoldedSets.Remove(group);
                    }, padX: 2);
                    tiles.Visibility = folded ? Visibility.Collapsed : Visibility.Visible;
                    results.Children.Add(PGap(toggle, bottom: 3, top: 5));
                    results.Children.Add(tiles);
                }
                if (matches.Count == 0 && !PMatches(current.Name, query))
                    results.Children.Add(PGap(PEmpty("Пресеты не найдены. Проверь название или очисти поиск."), top: 12));
            };
            var search = PSearch("Поиск по названию", text => { pPresetQuery = text; render(text); }, pPresetQuery);
            var add = PEditable(Btn("", () => PAddPreset(false), true, "\uE710"));
            add.Width = add.Height = 36;
            add.Padding = new Thickness(0);
            AutomationProperties.SetName(add, "Создать пресет");
            if (!Locked) add.ToolTip = "Создать пресет";
            var title = POne("Мои пресеты", 28, "ink", true);
            var actions = PStrip(Line(PGap(title, 18), add),
                 PEditable(Btn("Импорт JSON", PImport, false, "\uE896")),
                 PEditable(Btn("Перенос TXT", ()=>Go("import"), false, "\uE8B5")),
                 Btn("Папка пресетов", OpenFolder, false, "\uE8B7"),
                 PEditable(Btn("Вернуть встроенные", PRestore, false, "\uE7A7")));
            page.Children.Add(PGap(new PToolbar(actions, search, 228), bottom: 11));
            if (Locked) page.Children.Add(PGap(PLock(), bottom: 12));
            var selected = PPresetTile(current);
            var remove = PEditable(Btn("", PRemove, false, "\uE74D"));
            AutomationProperties.SetName(remove, "Удалить пресет");
            if (!Locked) remove.ToolTip = "Удалить пресет";
            if (data.Presets.Count <= 1)
            {
                remove.IsEnabled = false;
                remove.ToolTip = "Должен остаться хотя бы один пресет.";
                ToolTipService.SetShowOnDisabled(remove, true);
            }
            var edit = PStrip(Btn("Профили", () => Go("profiles"), false, "\uE768"),
                              PEditable(Btn("Переименовать", PRename, false, "\uE8AC")),
                              PEditable(Btn("Копия", () => PAddPreset(true), false, "\uE8C8")),
                              Btn("Экспорт", PExport, false, "\uE898"), remove);
            own.Children.Add(PGap(POne("Выбранный пресет", 13, "ink", true), bottom: 7));
            var selectedRow = new WrapPanel();
            selected.Width = 362;
            selectedRow.Children.Add(PGap(selected, 10, 7));
            selectedRow.Children.Add(edit);
            own.Children.Add(selectedRow);
            page.Children.Add(own);
            page.Children.Add(results);
            render(pPresetQuery);
            return page;
        }

        FrameworkElement PPresetTile(Preset p)
        {
            bool selected = p == current;
            var content = new DockPanel();
            var icon = PIcon(selected ? "\uE73E" : "\uE7C3", selected ? "accent" : "#47A9E8", 15);
            content.Children.Add(PGap(icon, 9));
            if (selected)
            {
                var more = PGap(PIcon("\uE76C", "accent", 12), left: 8);
                DockPanel.SetDock(more, Dock.Right);
                content.Children.Add(more);
            }
            content.Children.Add(POne(p.Name, 13, "ink", selected));
            int index = data.Presets.IndexOf(p);
            var b = PButton(content, p.Name, delegate
            {
                if (p == current) { Go("profiles"); return; }
                if (!PCanEdit()) return;
                if (index < 0 || data.Presets.IndexOf(p) != index) return;
                data.Index = index;
                PSelected();
            }, selected ? "active" : "card", 8, 10, 5);
            b.MinHeight = selected ? 33 : 30;
            b.ToolTip = (selected ? "Открыть профили" : "Выбрать пресет") + " «" + p.Name + "»\n" +
                (p.All ? "Все сайты" : "Включено профилей " + p.Count + " из " + p.Map.Length) +
                "  ·  " + Catalog.Names[p.Strategy] + (p.Quic ? "  ·  QUIC" : "");
            bool pinned = data.Pinned.Contains(index);
            var pin = PButton(PIcon(pinned ? "\uE77A" : "\uE718", pinned ? "accent" : "sub", 13),
                (pinned ? "Открепить " : "Закрепить ") + p.Name, delegate
                {
                    if (!PCanEdit() || data.Presets.IndexOf(p) != index) return;
                    if (!data.Pinned.Remove(index)) data.Pinned.Add(index);
                    pFoldedSets.Clear();
                    Save();
                    RefreshPage();
                }, padX: 8, padY: 3);
            return Box(Row(selected ? b : PEditable(b), PEditable(pin)), 0, selected ? "active" : "card", 8);
        }

        void PSelected()
        {
            PResetSearch();
            Notice("Пресет выбран.");
            Save();
            RefreshPage();
        }

        bool PRoom(int needed)
        {
            if (data.Presets.Count + needed <= PMax) return true;
            int shortage = data.Presets.Count + needed - PMax;
            Notice(shortage == 1 ? "В библиотеке до 80 пресетов. Освободи одно место." :
                "Для восстановления нужны свободные места. Не хватает ещё " + shortage + ".");
            return false;
        }

        bool PNameUsed(string name, Preset except = null)
        {
            return data.Presets.Any(p => p != except && String.Equals(p.Name, name, StringComparison.OrdinalIgnoreCase));
        }

        string PFreeName(string name, string suffix = "")
        {
            for (int i = 1; ; ++i)
            {
                string end = suffix + (i == 1 ? "" : " (" + i + ")");
                int len = Math.Min(name.Length, PNameLength - end.Length);
                if (len > 0 && Char.IsHighSurrogate(name[len - 1])) --len;
                string result = name.Substring(0, len).TrimEnd() + end;
                if (!PNameUsed(result)) return result;
            }
        }

        bool PAskName(Preset p, string title, string description, Preset except = null)
        {
            string hint = description;
            while (PCanEdit())
            {
                string value = Prompt(title, hint, p.Name);
                if (value == null || !PCanEdit()) return false;
                p.Name = value.Trim();
                string issue = Profiles.Validate(p);
                if (issue == null && PNameUsed(p.Name, except)) issue = "Это название занято. Укажи другое.";
                if (issue == null) return true;
                hint = issue;
            }
            return false;
        }

        void PInsert(Preset p)
        {
            if (!PCanEdit() || !PRoom(1)) return;
            data.Presets.Add(p);
            data.Index = data.Presets.Count - 1;
            PSelected();
        }

        void PAddPreset(bool copy)
        {
            if (!PCanEdit() || !PRoom(1)) return;
            var p = copy ? current.Copy() : new Preset("", false, true, 0);
            p.Name = copy ? PFreeName(current.Name, " — копия") : PFreeName("Новый пресет");
            if (PAskName(p, copy ? "Копия пресета" : "Новый пресет",
                copy ? "Укажи название для независимой копии." :
                "Будут включены профили из каталога и QUIC. После создания можно изменить режим и выбрать сайты."))
                PInsert(p);
        }

        void PRename()
        {
            var p = current.Copy();
            if (!PAskName(p, "Переименовать пресет", "Название до 48 знаков.", current)) return;
            current.Name = p.Name;
            Save();
            RefreshPage();
        }

        void PRemove()
        {
            if (!PCanEdit() || data.Presets.Count <= 1) return;
            if (!Confirm("Удалить пресет?", "«" + current.Name + "» и его настройки будут удалены.") || !PCanEdit()) return;
            PDeleteSelected();
        }

        void PDeleteSelected()
        {
            if (!PCanEdit() || data.Presets.Count <= 1) return;
            data.Pinned = data.Pinned.Where(i => i != data.Index).Select(i => i > data.Index ? i - 1 : i).ToList();
            data.Presets.RemoveAt(data.Index);
            data.Index = Math.Min(data.Index, data.Presets.Count - 1);
            PSelected();
        }

        static bool PEqual(Preset a, Preset b)
        {
            return a.Name == b.Name && a.All == b.All && a.Quic == b.Quic && a.Strategy == b.Strategy &&
                a.Map == b.Map && a.Extra == b.Extra && a.Exclude == b.Exclude &&
                (a.Apps ?? "") == (b.Apps ?? "") && a.OnlyApps == b.OnlyApps && (a.Rules ?? "") == (b.Rules ?? "") &&
                a.Http == b.Http && a.Udp == b.Udp && a.Limit == b.Limit &&
                a.Voice == b.Voice && (a.VoiceApps ?? "") == (b.VoiceApps ?? "") &&
                (a.Orchestra ?? "") == (b.Orchestra ?? "") && a.Threshold == b.Threshold;
        }

        void PRestore()
        {
            if (!PCanEdit()) return;
            var missing = Library.Defaults().Where(d => !data.Presets.Any(p => PEqual(p, d))).ToList();
            if (missing.Count == 0) { Notice("Все встроенные пресеты уже на месте."); return; }
            if (!PRoom(missing.Count)) return;
            if (!Confirm("Вернуть встроенные пресеты?",
                "Добавим пресеты с исходными настройками. Если название занято, сохраним твою версию с пометкой «копия».") ||
                !PCanEdit()) return;
            PInsertDefaults(missing);
            Notice("Встроенные пресеты восстановлены.");
            Save();
            RefreshPage();
        }

        void PInsertDefaults(List<Preset> missing)
        {
            foreach (var p in missing)
            {
                foreach (var collision in data.Presets.Where(item =>
                    String.Equals(item.Name, p.Name, StringComparison.OrdinalIgnoreCase)).ToList())
                    collision.Name = PFreeName(collision.Name, " — копия");
                data.Presets.Add(p);
            }
        }

        void PImport()
        {
            if (!PCanEdit() || !PRoom(1)) return;
            var dialog = new OpenFileDialog { Title = "Импорт пресета", Filter = "Пресет Запрет 3 (*.json)|*.json",
                CheckFileExists = true, DereferenceLinks = false, Multiselect = false };
            if (dialog.ShowDialog(this) != true) return;
            Preset p;
            try { p = PresetFile.Read(dialog.FileName); }
            catch (InvalidDataException e) { Notice(e.Message); return; }
            catch (ArgumentException) { Notice("Проверь кодировку и поля JSON. Нужен файл в UTF-8."); return; }
            catch (Exception) { Notice("Не удалось прочитать файл пресета."); return; }
            p.Name = PFreeName(p.Name.Trim());
            string summary = (p.All ? "Все сайты" : "Только профили и свои сайты") +
                "  ·  " + Catalog.Names[p.Strategy] + "\nHTTP  ·  " + Catalog.HttpNames[p.Http] +
                "     QUIC  ·  " + (p.Quic ? Catalog.UdpNames[p.Udp] : "выкл.");
            if (p.Limit > 0) summary += "\nИсходящие пакеты с данными  ·  " + p.Limit;
            if (!String.IsNullOrEmpty(p.Rules)) summary += "\nСвои профили  ·  " + p.Rules.Split('\n').Length;
            if (!String.IsNullOrEmpty(p.Apps)) summary += "\n" +
                (p.OnlyApps ? "Только выбранные программы" : "Исключённые программы") + "  ·  " + p.Apps.Split(',').Length;
            if (PAskName(p, "Импорт пресета", summary +
                "\nСохраним новый пресет и выберем его.")) PInsert(p);
        }

        void PExport()
        {
            var dialog = new SaveFileDialog { Title = "Экспорт выбранного пресета", FileName = "Zapret3.json",
                Filter = "Пресет Запрет 3 (*.json)|*.json", DefaultExt = ".json",
                AddExtension = true, OverwritePrompt = true, DereferenceLinks = false };
            if (dialog.ShowDialog(this) != true) return;
            try
            {
                if (String.Equals(Path.GetFullPath(dialog.FileName), Path.GetFullPath(configPath), StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Выбери другое имя файла, чтобы сохранить библиотеку пресетов.");
                PresetFile.Write(dialog.FileName, current);
            }
            catch (InvalidDataException e) { Notice(e.Message); return; }
            catch (Exception) { Notice("Не удалось сохранить пресет. Проверь права на запись."); return; }
            Notice("Пресет экспортирован в JSON.");
        }
    }
}
