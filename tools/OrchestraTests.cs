using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Z3
{
    internal static class OrchestraTests
    {
        static int tests;
        internal static void Check(bool ok, string label)
        {
            if (!ok) throw new Exception(label);
            tests++;
        }

        static void Fixtures(string folder)
        {
            DateTime utc = DateTime.UtcNow;
            var preset = new Preset("Offline fixture", true, false, 1);
            var file = Path.Combine(folder, Guid.NewGuid().ToString("N") + ".bin");
            var book = new OrchestraBook(file);
            foreach (var bad in new[] { null, "", "0", "0,0", "-1,1", "1,", ",2", "0,99", "2,\n1", "1,\0", "0,1,2,3,4,5,6,7,8,9,10,11,12" })
                Check(OrchestraPool.Parse(bad).Length == 0, "reject malformed pool");
            Check(OrchestraPool.Encode(OrchestraPool.Parse(" 2,\t1 ")) == "2,1", "trim engine-compatible whitespace");
            Check(OrchestraPool.Encode(OrchestraPool.Parse(OrchestraPool.Default)) == OrchestraPool.Default, "stable order");
            book.State(Phase.Running, preset, utc);
            Check(book.Current == null && !book.Remember, "disabled by default");
            preset.Orchestra = OrchestraPool.Default;
            book.State(Phase.Starting, preset, utc);
            book.Add(utc, 1, 0, 0);
            Check(book.Latest == null, "wait for running phase");
            book.State(Phase.Running, preset, utc);
            book.State(Phase.Running, preset, utc);
            var run = book.Current;
            book.Add(utc, -2, 0, 1);
            book.Add(utc, 0, 1, 0);
            book.Add(utc, 0, -1, 0);
            book.Add(utc, 1, 0, -1);
            book.Add(utc, Catalog.Items.Length, 0, 0);
            book.Add(utc, 1, 0, 4);
            Check(book.Runs.Count == 1 && run.Feed.Count == 0 && run.Total.Share == "—", "no invalid samples");
            book.Add(utc, 1, 0, 2);
            book.Add(utc, 1, 0, 3);
            Check(book.Known == 0 && run.Total.Events == 2 && run.Total.Share == "—", "change and trial are not outcomes");
            book.Add(utc, -1, 0, 0);
            Check(run.Total.Outcomes == 1 && book.Known == 0 && book.Best(-1) < 0, "no learning unknown sites");
            book.Add(utc, 1, 0, 1);
            Check(run.Total.Share == "50 %" && run.At(utc).Outcomes == 2, "outcome denominator");
            Check(run.At(utc.AddHours(1)) == null, "no stale minute");
            book.Add(utc, 1, 0, 0);
            book.Add(utc, 1, 0, 0);
            Check(book.Best(1) < 0, "avoid sparse recommendations");
            book.Add(utc, 1, 0, 0);
            Check(book.Best(1) == 0, "enough observations");
            for (int i = 0; i < 10; i++) book.Add(utc, 1, 27, 0);
            Check(book.Best(1) == 27 && book.Best(3) == -1, "per-profile recommendations");
            for (int i = 0; i < 600; i++) book.Add(utc.AddHours(1), -1, 11, 1);
            Check(run.Feed.Count == 500 && run.At(utc) == null && run.At(utc.AddHours(1)).Misses == 600, "bounded feed and graph");
            book.State(Phase.Stopping, preset, utc.AddHours(1));
            book.Add(utc, 1, 27, 0);
            Check(book.Current == null && run.Total.Replies == 14 && !File.Exists(file), "never write without opt-in");
            Check(book.Storage(true) && File.ReadAllBytes(file).Length == 4 + 24 * 2, "fixed numeric records only");
            var loaded = new OrchestraBook(file);
            Check(loaded.Remember && loaded.Known == 1 && loaded.Best(1) == 27 && loaded.Latest == null, "no session persisted");
            Check(loaded.Storage(false) && !File.Exists(file), "opt-out removes disk copy");
            for (int i = 0; i < 14; i++)
            {
                book.State(Phase.Running, preset, utc);
                book.Add(utc, 2, 11, 0);
                book.State(Phase.Off, preset, utc);
            }
            Check(book.Runs.Count == 10 && new OrchestraBook(file).Known == 2, "bounded history and flush");
            book.State(Phase.Running, preset, utc);
            book.ForgetCompleted();
            Check(book.Runs.Single() == book.Current && book.Known == 2, "history separate from aggregate");
            book.Clear();
            Check(book.Known == 0 && new OrchestraBook(file).Known == 0 && book.Current.Feed.Count == 0, "reset even during run");
            File.WriteAllBytes(file, new byte[7]);
            loaded = new OrchestraBook(file);
            Check(!loaded.Remember && loaded.Issue != null && loaded.Known == 0, "ignore damaged storage");
            loaded.Clear();
            Check(!File.Exists(file), "remove damaged storage");
        }

        [STAThread] static int Main()
        {
            try
            {
                string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "orchestra-audit");
                Directory.CreateDirectory(folder);
                Fixtures(folder);
                var app = new Application();
                new Shell(true).OrchestraAudit(folder);
                GC.KeepAlive(app);
                Console.WriteLine("PASS {0} assertions. Offline fixture renders only.", tests);
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
    }

    internal partial class Shell
    {
        static IEnumerable<T> OrchestraNodes<T>(DependencyObject root) where T : DependencyObject
        {
            if (root is T) yield return (T)root;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
                foreach (var child in OrchestraNodes<T>(VisualTreeHelper.GetChild(root, i))) yield return child;
        }

        static void OrchestraClick(FrameworkElement view, string name)
        {
            var button = OrchestraNodes<Button>(view).First(item => AutomationProperties.GetName(item) == name);
            OrchestraTests.Check(button.IsEnabled, name + " available");
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        internal void OrchestraAudit(string folder)
        {
            new WindowInteropHelper(this).EnsureHandle();
            Action<bool, string> check = OrchestraTests.Check;
            FrameworkElement view = null;
            Action<string, int, int> render = delegate(string id, int width, int height)
            {
                page = id.Contains("sites") ? "orchsites" : id.Contains("settings") ? "orchsettings" : "orchestra";
                Paint();
                var content = page == "orchsites" ? OrchestraSitesPage() : page == "orchsettings" ?
                    OrchestraSettingsPage() : OrchestraPage();
                view = content;
                body.Content = new Border { Child = content, Padding = new Thickness(30, 26, 30, 35) };
                canvas.Measure(new Size(width, height));
                canvas.Arrange(new Rect(0, 0, width, height));
                canvas.UpdateLayout();
                check(body.ExtentWidth <= body.ViewportWidth + 2 && body.ExtentHeight > 0, "fit " + id);
                var image = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
                image.Render(canvas);
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(image));
                using (var stream = File.Create(System.IO.Path.Combine(folder, id + ".png"))) enc.Save(stream);
                image.Clear();
            };
            render("empty", 1340, 896);
            render("settings", 1340, 1050);
            var searchStrategy = OrchestraNodes<TextBox>(view).Single();
            searchStrategy.Text = "Disorder MidSLD";
            check(OrchestraDraftFor(current).Query == searchStrategy.Text, "strategy search");
            searchStrategy.Clear();
            OrchestraClick(view, "Поднять Disorder MidSLD");
            check(OrchestraDraftFor(current).Pool[0] == 27, "reorder from settings");
            render("sites", 1340, 896);
            var find = OrchestraNodes<TextBox>(view).Single();
            find.Text = "YTIMG";
            check(OrchestraNodes<TextBlock>(view).Any(txt => txt.Text == "1 из " + Catalog.Items.Length), "domain filter");
            find.Clear();
            render("settings-small", 850, 720);
            OrchestraClick(view, "Запоминание результатов и сброс статистики");
            render("settings-expanded", 850, 1020);
            OrchestraClick(view, "Запоминать результаты на этом компьютере");
            check(OrchestraData.Remember, "storage preference in preview memory only");
            OrchestraData.Storage(false);
            var owner = current;
            int[] ids = { 11, 12, 27 };
            OrchestraConfigure(owner, ids, 4);
            check(String.IsNullOrEmpty(current.Orchestra) && OrchestraDraftFor(owner).Pool.SequenceEqual(ids), "draft while disabled");
            check(OrchestraEnable(owner, true) && current.Orchestra == "11,12,27" && current.Threshold == 4, "preset changes");
            OrchestraConfigure(owner, new[] { 11,11 }, 3);
            check(current.Orchestra == "11,12,27" && current.Threshold == 4, "reject duplicates");
            check(OrchestraEnable(owner, false) && current.Threshold == 0 && OrchestraEnable(owner, true) &&
                current.Orchestra == "11,12,27" && current.Threshold == 4, "restore draft");
            foreach (var state in new[] { Phase.Starting, Phase.Running, Phase.Stopping })
            {
                phase = state;
                check(!OrchestraEnable(owner, false), "locked phase " + state);
            }
            phase = Phase.Off;
            installing = true;
            check(!OrchestraEnable(owner, false), "install guard");
            installing = false;
            testing = true;
            check(!OrchestraEnable(owner, false), "test guard");
            testing = false;
            trial = new Trial(Probe.Targets.Take(1).ToArray(), new[] { 0 }, delegate { });
            check(!OrchestraEnable(owner, false), "trial guard");
            trial = null;
            owner.Exclude = "youtube.com";
            owner.Rules = "3 discord.com,discord.gg,discordapp.com";
            var scope = OrchestraScope.All(owner);
            check(scope[1].Partial && scope[1].Inherits && !scope[3].Available && !scope[3].Inherits, "rule precedence");
            var fixedOnly = owner.Copy();
            fixedOnly.All = false;
            fixedOnly.Map = new string('-', Catalog.Items.Length);
            fixedOnly.Set(1, Catalog.Encode(11));
            check(!OrchestraApplies(fixedOnly), "only pinned sites");
            fixedOnly.Extra = "outside.example.org";
            check(OrchestraApplies(fixedOnly), "inherited extras");
            fixedOnly.Exclude = "example.org";
            check(!OrchestraApplies(fixedOnly), "extra excluded by parent");
            fixedOnly.Set(1, 'x');
            check(OrchestraApplies(fixedOnly), "inherited site");
            phase = Phase.Running;
            DateTime start = DateTime.UtcNow.AddMinutes(-60);
            OrchestraData.State(phase, owner, start);
            OrchestraState(phase);
            for (int i = 0; i < 60; i++)
            {
                for (int j = 0; j < (1 + i * 19 % 13); j++)
                    OrchestraData.Add(start.AddMinutes(i), new[] { 1, 0, 8, 6 }[j % 4], ids[j % ids.Length], j == 4 ? 1 : 0);
            }
            for (int i = 0; i < 4; i++) OrchestraEvent(1, 11, i);
            OrchestraEvent(-1, 27, 3);
            check(OrchestraData.Current.Total.Changes == 1 && OrchestraData.Current.Total.Attempts == 2, "dispatcher data");
            render("active", 1340, 990);
            OrchestraClick(view, "Сбои и смены");
            check(orchestraImportant && OrchestraNodes<TextBlock>(view).Any(txt => txt.Text == "Смена"), "important filter");
            OrchestraClick(view, "Сбои и смены");
            var feed = OrchestraNodes<TextBox>(view).Single();
            feed.Text = "Прочие";
            check(OrchestraNodes<TextBlock>(view).Any(txt => txt.Text.StartsWith("По фильтру 1 ")), "feed search");
            feed.Clear();
            OrchestraClick(view, "Более ранние события");
            check(OrchestraNodes<TextBlock>(view).Any(txt => txt.Text.StartsWith("2 из ")), "earlier page");
            render("active-small", 850, 810);
            data.Light = true;
            render("active-light", 1200, 920);
            phase = Phase.Off;
            OrchestraState(phase);
            orchestraOpen = 1;
            render("sites-detail", 1340, 1080);
            render("sites-small", 850, 1050);
            OrchestraSet(owner, 1, Catalog.Encode(11));
            check(owner.Map[1] == Catalog.Encode(11), "pin");
            OrchestraSet(owner, 1, 'x');
            check(owner.Map[1] == 'x', "inherit");
            OrchestraSet(owner, 1, '-');
            check(owner.Map[1] == '-', "exclude");
            orchestraHistory = true;
            render("history", 850, 710);
            orchestraPicked = OrchestraData.Latest;
            render("history-detail", 850, 860);
            check(messages.Count == 0 && session == null && !OrchestraData.Remember, "no network, application log or persistence");
            Close();
        }
    }
}
