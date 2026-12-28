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
            var b = Walk<Button>(root).FirstOrDefault(t => AutomationProperties.GetName(t).StartsWith(caption));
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
                json.Replace("true", "1"), json.Replace("\"Strategy\":0", "\"Strategy\":8"),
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

        void Run()
        {
            Codec();
            Changes();
            foreach (var width in new[] { 527, 642, 1030, 1260 })
            {
                Show(PresetsPage(), width, "presets");
                Show(ProfilesPage(), width, "profiles");
                Show(StrategyPage(), width, "strategy");
                Show(ModePage(), width, "mode");
                Show(DomainsPage(), width, "domains");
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
