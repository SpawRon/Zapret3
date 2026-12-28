using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Z3
{
    internal partial class Shell : Window
    {
        Library data = new Library();
        readonly string configPath = "ui/test/config.json";
        Preset current { get { return data.Presets[data.Index]; } }
        bool Locked;
        string nextPage, notice;
        int saves, asserts;
        void Save() { Assert(data.Valid(), "valid save"); saves++; }
        void Go(string page) { nextPage = page; }
        void RefreshPage() { }
        void Notice(string msg) { notice = msg; }
        void Log(string msg) {}
        void OpenFolder() { throw new Exception("Folder should never open in tests"); }

        void Assert(bool condition, string name)
        {
            if (!condition) throw new Exception("Failed: " + name);
            asserts++;
        }

        static IEnumerable<T> Walk<T>(DependencyObject node) where T : DependencyObject
        {
            T item = node as T;
            if (item != null) yield return item;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); ++i)
                foreach (var nested in Walk<T>(VisualTreeHelper.GetChild(node, i))) yield return nested;
        }

        static Button ButtonBy(UIElement root, string caption)
        {
            var b = Walk<Button>(root).FirstOrDefault(t => AutomationProperties.GetName(t)==caption) ??
                Walk<Button>(root).FirstOrDefault(t => AutomationProperties.GetName(t).StartsWith(caption));
            if (b == null) throw new Exception("Missing button " + caption);
            return b;
        }

        static void Click(UIElement root, string caption)
        {
            var b = ButtonBy(root, caption);
            if (!b.IsEnabled) throw new Exception("Disabled " + caption);
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        static void Layout(FrameworkElement frame, int width = 1030)
        {
            frame.Measure(new Size(width + 36, Double.PositiveInfinity));
            frame.Arrange(new Rect(0, 0, width + 36, frame.DesiredSize.Height));
            frame.UpdateLayout();
            if (frame.DesiredSize.Width > width + 37)
                throw new Exception("Width exceeded " + frame.DesiredSize.Width);
        }

        Border Show(FrameworkElement page, int width = 1030, string file = "")
        {
            var frame = new Border { Background = B("bg"), Child = page, Padding = new Thickness(18),
                UseLayoutRounding = true, SnapsToDevicePixels = true };
            TextOptions.SetTextFormattingMode(frame, TextFormattingMode.Display);
            frame.SetValue(TextBlock.FontFamilyProperty, new FontFamily("Segoe UI"));
            Layout(frame, width);
            if (file != "")
            {
                var png = new RenderTargetBitmap(width + 36, (int)Math.Ceiling(frame.ActualHeight), 96, 96, PixelFormats.Pbgra32);
                png.Render(frame);
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(png));
                using (var stream = File.Create("ui/test/" + file + "-" + width + ".png")) encoder.Save(stream);
            }
            return frame;
        }

        void Reject(byte[] bytes, string name)
        {
            bool failed = false;
            try { PresetFile.Parse(bytes); }
            catch (InvalidDataException) { failed = true; }
            catch (ArgumentException) { failed = true; }
            Assert(failed, "reject " + name);
        }
        void Codec()
        {
            foreach (var example in data.Presets)
            {
                var copy = PresetFile.Parse(PresetFile.Serialize(example));
                Assert(PEqual(copy, example), "preset round trip");
            }
            var p = current.Copy();
            p.Name = "Свой \"тест\" \\ 🎬";
            p.Extra = "example.org,example.net";
            p.Exclude = "sample.org";
            byte[] raw = PresetFile.Serialize(p);
            var result = PresetFile.Parse(raw);
            Assert(PEqual(result, p), "special characters");
            string json = Encoding.UTF8.GetString(raw);
            Assert(PEqual(p, PresetFile.Parse(Encoding.UTF8.GetBytes("\uFEFF\n" + json + " "))), "bom");
            Reject(new byte[32769], "over limit");
            Reject(new byte[] { 0xFF, 0x80 }, "encoding");
            var filename = "ui/test/round-trip.json";
            PresetFile.Write(filename, p);
            Assert(PEqual(p, PresetFile.Read(filename)), "disk round trip");
            bool blocked = false;
            try { PresetFile.Read(filename + ".txt"); }
            catch (InvalidDataException) { blocked = true; }
            Assert(blocked, "non-JSON extension");
            string padded = json.PadRight(json.Length + PresetFile.Limit - raw.Length);
            Assert(PEqual(p, PresetFile.Parse(Encoding.UTF8.GetBytes(padded))), "exactly 32 KiB");
            Reject(Encoding.UTF8.GetBytes(padded + " "), "32 KiB plus one");
            foreach (var bad in new[] {
                "", "{}", "[]", json + json, json + "x", json + "\0", json.Substring(0, json.Length - 1),
                json.Replace("true", "1"), json.Replace("\"Strategy\":0", "\"Strategy\":" + Catalog.Names.Length),
                json.Replace("\"Strategy\":0", "\"Strategy\":\"0\""),
                json.Replace("\"Strategy\":0", "\"Strategy\":00"),
                json.Replace("\"Strategy\":0", "\"Strategy\":1e0"),
                json.Replace("All", "Name"), json.Replace("All", "__type"),
                json.Replace("example.net","https://example.net"),
                json.Replace("example.net","example.net/invalid"),
                json.Replace("sample.org","\\ud800"),
                json.Replace("sample.org","\\u0000"),
                json.Replace("sample.org","*"),
                json.Replace("example.org","--unsupported"),
                json.Replace("xxxxxxxxx", "aaaaaaaaa"),
                json.Replace("{","{\"extra\":true,")
            }) Reject(Encoding.UTF8.GetBytes(bad), bad);
        }

        void Changes()
        {
            var selected = current;
            int n = data.Presets.Count;
            current.Quic = !current.Quic;
            data.Presets.RemoveAt(1);
            var missing = Library.Defaults().Where(d => !data.Presets.Any(p => PEqual(p, d))).ToList();
            Assert(missing.Count == 2, "edited and deleted builtin");
            PInsertDefaults(missing);
            Assert(current == selected && selected.Name.EndsWith("копия") && !selected.Quic,
                "restored defaults preserve selected draft");
            Assert(data.Presets.Count == n + 1 && data.Valid(), "restored size and validity");
            PRestore();
            Assert(data.Presets.Count == n + 1 && notice.Contains("на месте"), "idempotent restore");
            string longName = new String('Я', 39) + "🎬" + "1234567";
            string first = PFreeName(longName, " — копия");
            Assert(first.Length <= 48 && !first.Any(Char.IsSurrogate), "do not split surrogate pair");
            var copy = current.Copy();
            copy.Name = first;
            PInsert(copy);
            Assert(current == copy && PFreeName(longName, " — копия") != first, "duplicate names");
            while (data.Presets.Count < 80) data.Presets.Add(new Preset("Test " + data.Presets.Count, false, false, 1));
            PInsert(new Preset("Too many", false, false, 1));
            Assert(data.Presets.Count == 80 && current == copy && data.Valid(), "max library size");
            data = new Library();
            data.Presets.RemoveRange(1, data.Presets.Count - 1);
            Assert(!ButtonBy(Show(PresetsPage()), "Удалить пресет").IsEnabled, "cannot delete last preset");
            data = new Library();
            PResetSearch();
        }


        void NewCodec()
        {
            var p = new Preset("Legacy", false, true, 0);
            string old = "{\"Name\":\"Legacy\",\"All\":false,\"Quic\":true,\"Strategy\":0,\"Map\":\"" +
                p.Map + "\",\"Extra\":\"\",\"Exclude\":\"\"}";
            Assert(PEqual(p, PresetFile.Parse(Encoding.UTF8.GetBytes(old))), "legacy import");
            string basic = Encoding.UTF8.GetString(PresetFile.Serialize(p));
            Assert(!basic.Contains("Http") && !basic.Contains("Apps") && !basic.Contains("Rules"), "default export stays small");
            foreach (string field in new[] {
                "\"Limit\":8", "\"Rules\":\"0 example.org\"", "\"OnlyApps\":false", "\"Apps\":\"firefox.exe\"",
                "\"Http\":2", "\"Udp\":1"
            })
                Assert(Profiles.Validate(PresetFile.Parse(Encoding.UTF8.GetBytes(old.Insert(1, field + ",")))) == null, field);
            foreach (string field in new[] {
                "\"Limit\":0.0", "\"Limit\":1e1", "\"Limit\":-1", "\"Limit\":+1", "\"Limit\":33", "\"Limit\":005",
                "\"Limit\":2147483648", "\"Limit\":true", "\"Limit\":\"8\"", "\"Limit\":null",
                "\"Rules\":false", "\"Rules\":[]", "\"Rules\":null", "\"Rules\":\"4 https://example.org\"",
                "\"Apps\":null", "\"Apps\":{}", "\"Apps\":\"x.cmd\"", "\"Apps\":\"C:\\\\x.exe\"",
                "\"OnlyApps\":1", "\"OnlyApps\":\"true\"", "\"OnlyApps\":true", "\"OnlyApps\":null",
                "\"Http\":false", "\"Http\":" + Catalog.HttpNames.Length, "\"Udp\":\"2\"", "\"Udp\":" + Catalog.UdpNames.Length,
                "\"Limit\":1,\"\\u004cimit\":2", "\"limit\":1", "\"Pinned\":[1]", "\"cmd\":\"x\""
            }) Reject(Encoding.UTF8.GetBytes(old.Insert(1, field + ",")), field);
            Reject(Encoding.UTF8.GetBytes(old.Replace("\"Strategy\":0", "\"Http\":0")), "missing required integer");
            Reject(Encoding.UTF8.GetBytes(old.Replace("\"Extra\"", "\"Apps\"")), "missing required string");
            Reject(Encoding.UTF8.GetBytes(old.Replace("\"Quic\":true", "\"OnlyApps\":false")), "missing required flag");
            Reject(Encoding.UTF8.GetBytes(old.Replace("}", ",}")), "trailing comma");

            int last = Catalog.Names.Length - 1;
            p.Strategy = last;
            p.Set(0, Catalog.Encode(last));
            p.OnlyApps = true;
            p.Apps = "opera.exe,firefox.exe";
            p.Rules = last + " cdn.example.org,example.net\n0 example.org";
            p.Http = Catalog.HttpNames.Length - 1;
            p.Udp = Catalog.UdpNames.Length - 1;
            p.Limit = 32;
            var roundtrip = PresetFile.Parse(PresetFile.Serialize(p));
            Assert(PEqual(p, roundtrip), "extended JSON roundtrip");
            Assert(Catalog.Decode(roundtrip.Map[0]) == last, "extended strategy code");
            p.Apps = "OPERA.EXE, opera.exe\nfirefox.exe";
            p.Rules = last + "\tCDN.example.org example.net\r\n0 example.org";
            Assert(PEqual(roundtrip, PresetFile.Parse(PresetFile.Serialize(p))), "canonical export");
            Assert(p.Apps.StartsWith("OPERA") && p.Rules.Contains("\t"), "export leaves source alone");
            foreach (var modify in new Action<Preset>[] {
                x => x.Rules = null, x => x.Apps = "other.exe", x => x.OnlyApps = false,
                x => x.Http = 0, x => x.Udp = 0, x => x.Limit = 0
            })
            {
                var changed = roundtrip.Copy();
                modify(changed);
                Assert(!PEqual(changed, roundtrip), "restore detects each additional field");
            }
        }

        void Pins()
        {
            var sets = Show(PresetsPage());
            Click(sets, "Закрепить Бережный");
            Click(sets, "Закрепить Универсальный");
            Assert(data.Pinned.SequenceEqual(new[] { 1, 0 }) && data.Index == 0, "pins independent of selection");
            Assert(Walk<TextBlock>(Show(PresetsPage())).Any(t => t.Text == "Закреплённые"), "pin group");
            Click(Show(PresetsPage()), "Открепить Бережный");
            Click(Show(PresetsPage()), "Закрепить Бережный");
            PDeleteSelected();
            Assert(data.Pinned.SequenceEqual(new[] { 0 }) && current.Name == "Бережный", "pins follow deletion");
            var file = "ui/test/pins.json";
            using (var stream = File.Create(file))
                new System.Runtime.Serialization.Json.DataContractJsonSerializer(typeof(Library)).WriteObject(stream, data);
            string message;
            var read = Library.Read(file, out message);
            Assert(message == "" && read.Pinned.SequenceEqual(data.Pinned), "pins persist");
            var json = File.ReadAllText(file);
            File.WriteAllText(file, json.Replace("\"Pinned\":[0],", ""));
            read = Library.Read(file, out message);
            Assert(message == "" && read.Pinned.Count == 0 && read.Presets[0].Name == "Бережный", "pins in legacy library");
            data = new Library();
        }

        void Apps()
        {
            var page = Show(AppsPage());
            var field = Walk<TextBox>(page).Single();
            int start = saves;
            Assert(PFileName("Browser-1_2.ExE") == "browser-1_2.exe", "file picker normalizes name");
            foreach (string invalid in new[] {
                "other.exe,browser.exe", "browser.exe another.exe", "my browser.exe", "evil.lnk", @"C:\folder\app.exe", "app.bat", "app.exe --flag"
            })
            {
                bool bad = false;
                try { PFileName(invalid); }
                catch (ArgumentException) { bad = true; }
                Assert(bad, "invalid individual selection " + invalid);
            }
            Click(page, "Только из списка");
            Click(page, "Применить");
            Assert(saves == start && !current.OnlyApps, "no empty allowlist");
            field.Text = "browser.exe\napp.cmd";
            Click(page, "Применить");
            Assert(saves == start && current.Apps == null, "apps atomic failure");
            data.Index = 1;
            Assert(Walk<TextBox>(Show(AppsPage())).Single().Text == "", "app draft isolated");
            data.Index = 0;
            page = Show(AppsPage());
            field = Walk<TextBox>(page).Single();
            Assert(field.Text.Contains("app.cmd"), "apps draft survives");
            field.Text = "FIREFOX.EXE\nbrowser.exe,firefox.exe";
            Click(page, "Применить");
            Assert(current.Apps == "firefox.exe,browser.exe" && current.OnlyApps, "normalize apps and mode");
            page = Show(AppsPage(), 1030, "allowlist");
            Click(page, "Исключить из обработки");
            Click(page, "Применить");
            Assert(!current.OnlyApps && current.Apps == "firefox.exe,browser.exe", "exclude apps");
            page = Show(AppsPage());
            Walk<TextBox>(page).Single().Clear();
            Click(page, "Отменить правки");
            Assert(Walk<TextBox>(Show(AppsPage())).Single().Text.Contains("browser.exe"), "cancel restores apps");
            page = Show(AppsPage());
            Walk<TextBox>(page).Single().Clear();
            Locked = true;
            Click(page, "Применить");
            Assert(current.Apps != null && notice == PLockedMessage, "stale apply guard");
            page = Show(AppsPage());
            Assert(!ButtonBy(page, "Выбрать EXE").IsEnabled && !ButtonBy(page, "Только из списка").IsEnabled &&
                Walk<TextBox>(page).Single().IsReadOnly, "locked apps");
            Locked = false;
            Click(Show(AppsPage()), "Применить");
            Assert(current.Apps == null, "clear exclusion list");
        }

        void NewRules()
        {
            int last = Catalog.Names.Length - 1;
            var page = Show(RulesPage());
            Click(page, "Добавить профиль");
            var editor = Show(RulesPage());
            var fields = Walk<TextBox>(editor).ToArray();
            Assert(fields.Length == 2, "editor has domains and strategy search");
            fields[0].Text = "example.org/path";
            Click(editor, "Сохранить профиль");
            Assert(current.Rules == null, "reject invalid custom domain");
            fields[0].Text = "IMG.Example.org example.net\nexample.net";
            fields[1].Text = Catalog.Names[last];
            Layout(editor);
            Assert(!Walk<TextBlock>(editor).Any(t => t.Text == "Split SNI"), "search strategies");
            Click(editor, Catalog.Names[last]);
            Assert(current.Rules == null, "strategy selection is a draft");
            editor = Show(RulesPage(), 1030, "rule-editor");
            Assert(Walk<TextBox>(editor).First().Text.Contains("IMG"), "domain draft survives selection");
            Click(editor, "Сохранить профиль");
            var first = last + " img.example.org,example.net";
            Assert(current.Rules == first, "first rule");
            Click(Show(RulesPage()), "Добавить профиль");
            editor = Show(RulesPage());
            Walk<TextBox>(editor).First().Text = "example.org";
            Click(editor, "Сохранить профиль");
            string both = first + "\n0 example.org";
            Assert(current.Rules == both, "append second rule");
            page = Show(RulesPage(), 1030, "rules-active");
            Assert(!ButtonBy(page, "Поднять профиль 1").IsEnabled && !ButtonBy(page, "Опустить профиль 2").IsEnabled, "order bounds");
            Click(page, "Опустить профиль 1");
            Assert(current.Rules == "0 example.org\n" + first, "move down");
            Click(Show(RulesPage()), "Поднять профиль 2");
            Assert(current.Rules == both, "move up");
            PFind("profiles", "IMG.example.org");
            var results = Show(ProfilesPage());
            Assert(pQuery.Length > 0 && !Walk<TextBlock>(results).Any(t => t.Text == "YouTube"), "custom group filter");
            Click(results, "Свой профиль 1");
            editor = Show(RulesPage());
            Walk<TextBox>(editor).First().Text = "new.example.org";
            Click(editor, "Отмена");
            Assert(current.Rules == both, "cancel rule");
            Click(Show(RulesPage()), "Редактировать профиль 1");
            editor = Show(RulesPage());
            Walk<TextBox>(editor).First().Text = "new.example.org";
            Locked = true;
            Click(editor, "Сохранить профиль");
            Assert(current.Rules == both && notice == PLockedMessage, "stale rule guard");
            page = Show(RulesPage());
            Assert(!ButtonBy(page, "Добавить профиль").IsEnabled && !ButtonBy(page, "Удалить профиль 1").IsEnabled &&
                !ButtonBy(page, "Опустить профиль 1").IsEnabled && !ButtonBy(page, "Изменить профиль 1").IsEnabled, "locked rules");
            Locked = false;
            Click(Show(RulesPage()), "Сохранить профиль");
            Assert(current.Rules == last + " new.example.org\n0 example.org", "edit rule");
            PReorderRule(current, current.Rules, 1, 0);
            Assert(current.Rules == last + " new.example.org", "remove rule");
            current.All = false;
            current.Map = new String('-', Catalog.Items.Length);
            PReorderRule(current, current.Rules, 0, 0);
            Assert(current.Rules != null && Profiles.Validate(current) == null, "cannot remove last active profile");
            var lines = Enumerable.Range(1, 12).Select(i => "0 item" + i + ".example.org").ToList();
            Assert(PStoreRules(current, current.Rules, lines) == null, "12 groups");
            Assert(!ButtonBy(Show(RulesPage()), "Добавить профиль").IsEnabled, "rule limit disables add");
            lines.Add("0 overflow.example.org");
            Assert(PStoreRules(current, current.Rules, lines) != null && PRuleRows(current).Count == 12, "13th rejected");
            data = new Library();
            PResetSearch();
        }

        void MoreStrategies()
        {
            int last = Catalog.Names.Length - 1;
            PResetSearch();
            Click(Show(StrategyPage()), Catalog.Names[last]);
            Assert(current.Map[pItem] == Catalog.Encode(last), "extended selection code");
            var profiles = Show(ProfilesPage());
            Click(profiles, "Своя стратегия");
            Layout(profiles);
            Assert(Walk<TextBlock>(profiles).Any(t => t.Text == Catalog.Names[last]), "filter extended strategy");
            var choice = Show(StrategyPage());
            Click(choice, "Советуемые");
            Layout(choice);
            Assert(Walk<TextBlock>(choice).Any(t => t.Text.StartsWith("В пресетах")), "suggestions by local usage");
            var mode = Show(ModePage());
            Click(mode, Catalog.HttpNames.Last());
            Click(mode, Catalog.UdpNames.Last());
            Click(mode, "Лимит пакетов 32");
            Click(mode, Catalog.Names[last]);
            Assert(current.Http == Catalog.HttpNames.Length - 1 && current.Udp == Catalog.UdpNames.Length - 1 &&
                current.Limit == 32 && current.Strategy == last, "mode controls");
            Click(mode, "Выключить QUIC");
            Assert(!ButtonBy(Show(ModePage()), Catalog.UdpNames.Last()).IsEnabled &&
                current.Udp == Catalog.UdpNames.Length - 1, "off quic preserves setting");
            Locked = true;
            mode = Show(ModePage());
            Assert(!ButtonBy(mode, "Лимит пакетов 32").IsEnabled && !ButtonBy(mode, Catalog.HttpNames[0]).IsEnabled &&
                !ButtonBy(mode, "Изменить").IsEnabled && !ButtonBy(mode, "Добавить в избранное").IsEnabled, "locked controls");
            Assert(!ButtonBy(Show(PresetsPage()), "Закрепить").IsEnabled, "locked pins");
            Locked = false;
            data = new Library();
            PResetSearch();
        }

        void Run()
        {
            Codec();
            NewCodec();
            Changes();
            Pins();
            Apps();
            NewRules();
            MoreStrategies();
            foreach (var width in new[] { 527, 642, 1030, 1260 })
            {
                Show(PresetsPage(), width, "presets");
                Show(ProfilesPage(), width, "profiles");
                Show(StrategyPage(), width, "strategy");
                Show(ModePage(), width, "mode");
                Show(DomainsPage(), width, "domains");
                Show(AppsPage(), width, "apps");
                Show(RulesPage(), width, "rules");
            }
            data.Light = true;
            data.Accent = 1;
            data.Index = 9;
            Show(ProfilesPage(), 950, "light");
            data.Light = false;
            data.Accent = 0;
            data.Index = 0;
            PFind("profiles", "discord");
            var list = Show(ProfilesPage());
            Assert(pQuery == "discord" && nextPage == "profiles", "handoff");
            Assert(!Walk<TextBlock>(list).Any(t => t.Text == "YouTube"), "profiles search");
            Click(list, "Discord · Сайт и приложение");
            Assert(pItem == 3 && nextPage == "strategy", "open strategy");
            var strategy = Show(StrategyPage());
            Click(strategy, "Split SNI");
            Assert(current.Map[pItem] == '2', "pick strategy");
            Click(strategy, "Добавить в избранное · MultiSplit");
            Click(strategy, "Отметить «Работает у меня» · MultiSplit");
            Assert(data.Working.SequenceEqual(new[]{1}) && data.Favorites.SequenceEqual(new[]{1}), "mark");
            strategy = Show(StrategyPage());
            Click(strategy, "Избранное");
            Layout(strategy);
            Assert(Walk<TextBlock>(strategy).Any(t => t.Text == "MultiSplit") &&
                !Walk<TextBlock>(strategy).Any(t => t.Text == "Split SNI"), "favorite filter");
            Click(strategy, "Наследовать");
            Assert(current.Map[pItem] == 'x', "inherit");
            Click(strategy, "Выключить");
            Assert(current.Map[pItem] == '-', "disable");
            var mode = Show(ModePage());
            Click(mode, "Только профили");
            Click(mode, "Выключить QUIC");
            Click(mode, "Disorder 2");
            Assert(!current.All && !current.Quic && current.Strategy == 6, "mode");
            var domains = Show(DomainsPage());
            var edit = Walk<TextBox>(domains).ToArray();
            edit[0].Text = "EXAMPLE.org,example.org\nexample.net";
            edit[1].Text = "bad.data/invalid";
            Click(domains, "Применить");
            Assert(current.Extra == "" && current.Exclude == "", "atomic invalid domains");
            domains = Show(DomainsPage());
            edit = Walk<TextBox>(domains).ToArray();
            Assert(edit[0].Text.Contains("EXAMPLE"), "draft survives");
            edit[1].Text = "example.net";
            Click(domains, "Применить");
            Assert(current.Extra == "example.org,example.net" && current.Exclude == "example.net", "normalize");
            PFind("presets", "Бережный");
            var sets = Show(PresetsPage());
            Click(sets, "Бережный");
            Assert(data.Index == 1 && pPresetQuery == "", "select");
            PFind("presets", "Мои пресеты");
            Assert(pPresetQuery == "", "unfiltered section");
            Locked = true;
            Assert(!ButtonBy(Show(PresetsPage()), "Универсальный").IsEnabled, "locked presets");
            Assert(!ButtonBy(Show(ModePage()), "Только профили").IsEnabled, "locked mode");
            Assert(!ButtonBy(Show(StrategyPage()), "Наследовать").IsEnabled, "locked strategy");
            Assert(Walk<TextBox>(Show(DomainsPage())).All(t => t.IsReadOnly), "locked domains");
            int saved = saves;
            PChange(p => p.All = !p.All);
            Assert(saves == saved && notice == PLockedMessage, "stale command guard");
            Locked = false;
            data.Index = 0;
            current.Extra = "";
            current.Exclude = "";
            for (int i = 1; i < Catalog.Items.Length; i++) current.Set(i, '-');
            PChange(p => p.Set(0, '-'));
            Assert(current.Map[0] == 'x' && data.Valid(), "invalid last service rejected");
            Console.WriteLine("OK. {0} checks, {1} in-memory saves.", asserts, saves);
        }
        [STAThread] public static int Main()
        {
            try { new Shell().Run(); return 0; }
            catch (Exception ex) { Console.WriteLine(ex.ToString()); return 1; }
        }
    }
}
