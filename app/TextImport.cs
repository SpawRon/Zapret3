using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using Microsoft.Win32;

namespace Z3
{
    // A scan returns catalog indices only. In particular no names, arguments,
    // paths or assignments from the file are retained in the proposed preset.
    internal sealed class TextImport
    {
        internal const int Limit = 256 * 1024;
        internal readonly SortedSet<int> Services = new SortedSet<int>();
        internal readonly SortedSet<int> Strategies = new SortedSet<int>();
        internal int Skipped { get; private set; }

        // Match a whole line to a catalog entry by its primary domain.
        // Never resolve the text after "--hostlist=" as a file name.
        static readonly Dictionary<string, string> Known = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            { "googlevideo", "googlevideo.com" }, { "youtube", "youtube.com" },
            { "discord", "discord.com" }, { "discord-media", "discord.media" },
            { "telegram", "telegram.org" }, { "whatsapp", "whatsapp.com" },
            { "signal", "signal.org" }, { "instagram", "instagram.com" },
            { "facebook", "facebook.com" }, { "roblox", "roblox.com" },
            { "github", "github.com" }, { "reddit", "reddit.com" },
            { "twitch", "twitch.tv" }, { "tiktok", "tiktok.com" },
            { "steam", "steampowered.com" }, { "spotify", "spotify.com" },
            { "chatgpt", "chatgpt.com" }, { "notion", "notion.so" }
        };

        internal static TextImport Read(string path)
        {
            const string local = "Выбери обычный TXT на локальном диске без ссылок.";
            if (path.Length < 4 || path[1] != ':' || path[2] != '\\' || path.IndexOf(':', 2) >= 0 ||
                !String.Equals(Path.GetExtension(path), ".txt", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException(local);
            string full = Path.GetFullPath(path);
            DriveType drive = new DriveInfo(Path.GetPathRoot(full)).DriveType;
            if (drive != DriveType.Fixed && drive != DriveType.Removable) throw new InvalidDataException(local);
            string item = Path.GetPathRoot(full);
            foreach (string part in full.Substring(item.Length).Split('\\'))
            {
                item = Path.Combine(item, part);
                if ((File.GetAttributes(item) & (FileAttributes.ReparsePoint | FileAttributes.Offline)) != 0)
                    throw new InvalidDataException(local);
            }
            using (var stream = new FileStream(full, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (var reader = new BinaryReader(stream))
                return Parse(reader.ReadBytes(Limit + 1));
        }

        internal static TextImport Parse(byte[] bytes)
        {
            if (bytes.Length > Limit) throw new InvalidDataException("Выбери TXT размером до 256 КБ.");
            string text;
            try { text = new UTF8Encoding(false, true).GetString(bytes); }
            catch (DecoderFallbackException) { throw new InvalidDataException("Сохрани TXT в кодировке UTF-8."); }
            if (text.Any(c => Char.IsControl(c) && c != '\r' && c != '\n' && c != '\t'))
                throw new InvalidDataException("Нужен текстовый файл в UTF-8 без управляющих символов.");

            var services = new Dictionary<string, int>(StringComparer.Ordinal);
            foreach (var pair in Known)
            {
                int index = Array.FindIndex(Catalog.Items, s => s.Hosts.Split(',')[0] == pair.Value);
                if (index >= 0) services.Add("--hostlist=lists/" + pair.Key + ".txt", index);
            }
            var strategies = new Dictionary<string, int>(StringComparer.Ordinal);
            for (int i = 0; i < Catalog.Names.Length; ++i)
                strategies["--lua-desync=" + Catalog.TlsSetting(i)] = i;

            var result = new TextImport();
            using (var input = new StringReader(text.Length > 0 && text[0] == '\uFEFF' ? text.Substring(1) : text))
            {
                string line;
                while ((line = input.ReadLine()) != null)
                {
                    line = line.Trim(' ', '\t');
                    if (line.Length == 0 || line[0] == '#') continue;
                    int index;
                    if (services.TryGetValue(line, out index)) result.Services.Add(index);
                    else if (strategies.TryGetValue(line, out index)) result.Strategies.Add(index);
                    else ++result.Skipped;
                }
            }
            return result;
        }

        internal Preset Create(IEnumerable<int> selected, int strategy)
        {
            if (!(Strategies.Count == 0 ? strategy == 0 : Strategies.Contains(strategy)))
                throw new ArgumentException("Выбери одну из предложенных стратегий.");
            var preset = new Preset("Импорт из TXT", false, false, strategy)
            {
                Http = Enumerable.Range(0, Catalog.HttpNames.Length).First(i => Catalog.HttpSetting(i) == null),
                Map = new string('-', Catalog.Items.Length)
            };
            foreach (int i in selected)
            {
                if (!Services.Contains(i)) throw new ArgumentException("Выбери сервисы из найденных.");
                preset.Set(i, 'x');
            }
            if (preset.Count == 0) throw new ArgumentException("Выбери хотя бы один профиль.");
            var error = Profiles.Validate(preset);
            if (error != null) throw new ArgumentException(error);
            return preset;
        }
    }

    internal partial class Shell
    {
        FrameworkElement TextImportPage()
        {
            var root = PHeading("Импорт из TXT");
            var preview = new StackPanel();
            root.Children.Add(Setting("\uE896", "Пресет Запрет 2 GUI",
                "Локальный TXT в UTF-8 до 256 КБ. Читаем только текст. Команды не выполняем, ссылки не открываем.",
                PEditable(Btn("Выбрать TXT", delegate
                {
                    if (!PCanEdit() || !PRoom(1)) return;
                    var dialog = new OpenFileDialog { Filter = "Текстовый пресет (*.txt)|*.txt",
                        Title = "Выбери пресет", CheckFileExists = true, DereferenceLinks = false };
                    if (dialog.ShowDialog(this) != true || !PCanEdit()) return;
                    preview.Children.Clear();
                    TextImport scan;
                    try { scan = TextImport.Read(dialog.FileName); }
                    catch (InvalidDataException e) { preview.Children.Add(PEmpty(e.Message)); return; }
                    catch (Exception) { preview.Children.Add(PEmpty("Не удалось прочитать TXT. Проверь доступ к файлу.")); return; }
                    preview.Children.Add(TextImportPreview(scan));
                }, true, "\uE8B7"))));
            root.Children.Add(Setting("\uE8A5", "Пресет Запрет 3",
                "Для переноса всех настроек используй JSON из раздела «Мои пресеты».",
                PEditable(Btn("Выбрать JSON", PImport))));
            root.Children.Add(preview);
            return root;
        }

        FrameworkElement TextImportPreview(TextImport scan)
        {
            var root = PStack(Section("Частичный импорт"),
                Txt("Профилей по имени списка  ·  " + scan.Services.Count + "     Совпадений HTTPS  ·  " +
                    scan.Strategies.Count + "     Пропущено строк  ·  " + scan.Skipped, 13, "sub"));
            if (scan.Services.Count == 0)
            {
                root.Children.Add(PGap(PEmpty("Не найдено знакомых списков сервисов. Без них нельзя определить сайты. " +
                    "Пресет не создан."), top: 12));
                return root;
            }

            root.Children.Add(PGap(Box(Txt("Возьмём домены из каталога Запрет 3 и одну общую стратегию HTTPS. " +
                "Привязки, исключения, параметры и содержимое внешних списков не переносятся. " +
                "HTTP и QUIC выключены.", 13, "warn")), top: 12, bottom: 12));
            var selected = new SortedSet<int>();
            int strategy = -1;
            var save = Btn("Создать новый пресет", delegate
            {
                if (!PCanEdit() || !PRoom(1)) return;
                Preset preset;
                try { preset = scan.Create(selected, strategy); }
                catch (ArgumentException e) { Notice(e.Message); return; }
                preset.Name = PFreeName(preset.Name);
                if (!PAskName(preset, "Частичный импорт из TXT", "Только выбранные профили (" + preset.Count +
                    ")  ·  HTTPS  ·  " + Catalog.Names[preset.Strategy] +
                    "\nСохраним новый пресет и выберем его. Исходные исключения не переносятся.")) return;
                PInsert(preset);
                if (current == preset) Go("profiles");
            }, true, "\uE710");
            Action update = () => save.IsEnabled = selected.Count != 0 && strategy >= 0 && !Locked;
            var choices = new WrapPanel();
            bool fallback = scan.Strategies.Count == 0;
            root.Children.Add(PGap(Txt(fallback ? "Точных совпадений HTTPS нет. Можно выбрать встроенную стратегию." :
                "Выбери одну стратегию HTTPS для всех отмеченных профилей", 14, "ink", true), bottom: 8));
            foreach (int index in fallback ? new[] { 0 } : scan.Strategies.ToArray())
            {
                var radio = new RadioButton { Content = Catalog.Names[index], Foreground = B("ink"), FontSize = 14 };
                radio.Checked += delegate { strategy = index; update(); };
                choices.Children.Add(PGap(radio, 18, 8));
            }
            root.Children.Add(choices);
            root.Children.Add(PGap(Txt("Какие профили включить", 14, "ink", true), top: 10, bottom: 8));
            var grid = new PColumns(2, 315, 6);
            foreach (int index in scan.Services)
            {
                Service service = Catalog.Items[index];
                var check = new CheckBox { Content = service.Group + "  ·  " + service.Title,
                    Foreground = B("ink"), FontSize = 14 };
                check.Checked += delegate { selected.Add(index); update(); };
                check.Unchecked += delegate { selected.Remove(index); update(); };
                grid.Children.Add(Box(PStack(check, PGap(Txt(service.Hosts.Replace(",", ", "), 12, "sub"), left: 20, top: 4))));
            }
            root.Children.Add(grid);
            update();
            root.Children.Add(PGap(PStrip(save), top: 14));
            return root;
        }
    }
}
