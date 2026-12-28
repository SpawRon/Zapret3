using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Z3
{
    internal static class NetOffline
    {
        static int assertions;
        internal static void Test(bool success, string message)
        {
            if (!success) throw new Exception(message);
            assertions++;
        }
        static void Reject(Action run, string message)
        {
            try { run(); }
            catch (Exception ex)
            {
                if (!(ex is InvalidDataException || ex is IOException)) throw;
                Test(true, message);
                return;
            }
            throw new Exception(message);
        }

        static void Packets()
        {
            const string domain = "example.com";
            var question = NetDns.Question(domain, new byte[] { 4, 5 });
            Test(question.SequenceEqual(new byte[] { 4,5,1,0,0,1,0,0,0,0,0,0,7,101,120,97,109,112,108,101,3,99,111,109,0,0,1,0,1 }), "single A question");
            var r = (byte[])question.Clone();
            r[2] = 129;
            r[3] = 131;
            Test(NetDns.Decode(r, question, domain).Error.Contains("найдено"), "NXDOMAIN");
            r[3] = 128;
            r[2] |= 2;
            Test(NetDns.Decode(r, question, domain).Error.Contains("сокращён"), "truncation");
            r[2] = 129;
            Test(NetDns.Decode(r, question, domain).Error.Contains("IPv4"), "no address");
            r[7] = 1;
            var a = new byte[] { 192,12,0,1,0,1,0,0,0,30,0,4,192,0,2,1 };
            byte[] normal = r.Concat(a).ToArray();
            var decoded = NetDns.Decode(normal, question, domain);
            Test(decoded.Addresses.Single() == "192.0.2.1", "compressed A");
            for (int length = 0; length < normal.Length; ++length)
                Reject(() => NetDns.Decode(normal.Take(length).ToArray(), question, domain), "incomplete packet " + length);
            foreach (int i in new[] { 0, 2, 4, 17, 26, 29, 30, 39 })
            {
                var broken = (byte[])normal.Clone();
                broken[i] ^= 128;
                Reject(() => NetDns.Decode(broken, question, domain), "mutated packet " + i);
            }
            var loop = (byte[])normal.Clone();
            loop[30] = 29;
            Reject(() => NetDns.Decode(loop, question, domain), "pointer loop");
            r[7] = 2;
            var alias = new byte[] { 192,12,0,5,0,1,0,0,0,30,0,6,3,119,119,119,192,12 };
            a[1] = 41;
            Test(NetDns.Decode(r.Concat(alias).Concat(a).ToArray(), question, domain).Addresses.Single() == "192.0.2.1", "CNAME chain");
            a[1] = 20;
            Test(NetDns.Decode(r.Concat(alias).Concat(a).ToArray(), question, domain).Addresses.Length == 0, "ignore unrelated A");
            var no = new NetDns.Answer("Timeout");
            var other = new NetDns.Answer(new[] { IPAddress.Parse("192.0.2.2") });
            Test(NetDns.Summary(new[] { decoded, other }).Contains("отличаются"), "different sets");
            Test(NetDns.Summary(new[] { decoded, decoded, no }).Contains("совпадают"), "partial equality");
            Test(NetDns.Summary(new[] { decoded, no, no }).Contains("Только"), "system only");
            Test(NetDns.Summary(new[] { no, decoded }).Contains("Windows"), "public only");
            Test(NetDns.Summary(new[] { no, no }).StartsWith("Ни"), "no answers");
        }

        internal const string Draft = "# Example\r\n127.0.0.1 localhost test.YOUTUBE.COM. # note\r\n::1 localhost\r\n127.0.0.1\tdiscord.com\r\nbad name";
        internal const string Journal = "winws2 ready\r\n\r\n[WARNING] hostlist changed\r\n12:05:02 WinDivertOpen failed: 577\r\nunknown option --bad\r\n0 errors";
        static void Inputs(string root)
        {
            var hosts = new NetHosts(Draft);
            Test(hosts.Entries == 4 && hosts.Duplicates == 0, "multiple aliases and v6 localhost");
            Test(hosts.Matches.Count == 2 && hosts.Matches[0].Number == 2 && hosts.Matches[1].Number == 4, "catalog subdomains");
            Test(hosts.Problems.Single().Number == 5, "invalid line number");
            Test(new NetHosts("127.0.0.1 notyoutube.com # github.com").Matches.Count == 0, "ignore suffixes and comments");
            Test(new NetHosts("127.0.0.1 Abc.\n127.0.0.1 abc").Duplicates == 1, "duplicate mapping");
            Test(new NetHosts("::1 пример.рф").Entries == 1, "IDN accepted");
            foreach (string invalid in new[] { "127.1 abc", "1.2.3.400 abc", "0x1 abc", "127.0.0.1", "::1 abc:8443", "::1 https://example.com",
                "127.0.0.1 *.abc", "::1 ..", "::1 192.0.2.3", "::1 bad..com", "[::1] localhost" })
                Test(new NetHosts(invalid).Problems.Count == 1, "invalid hosts " + invalid);

            var log = new NetLog(Journal);
            Test(log.Counts.SequenceEqual(new[] { 5, 2, 1, 2 }), "severity counts");
            var driver = log.Filter(NetLog.Kind.Error, "wINDIVERT").Single();
            Test(driver.Number == 4 && driver.Advice.Contains("подпись"), "original numbers + signature advice");
            Test(log.Filter(NetLog.Kind.Warning, "hostlist").Single().Advice.Contains("кодировку"), "lists advice");
            Test(!log.Filter(NetLog.Kind.Warning, "unknown").Any(), "combined filter");
            Test(new NetLog("05:05:05 WinDivertOpen failed: 2").Lines.Single().Advice.Contains("комплектность"), "code excludes clock");
            Test(new NetLog("WinDivertOpen error 5").Lines.Single().Advice.Contains("права"), "permission");
            Test(new NetLog("WinDivertOpen: 87").Lines.Single().Advice.Contains("параметры"), "invalid parameter");
            Test(new NetLog("Lua error").Lines.Single().Advice.Contains("Lua"), "Lua");
            Test(new NetLog("Connection timed out").Lines.Single().Advice.Contains("DNS"), "timeout");
            Test(new NetLog("no errors\nerrors: 0\n0 errors").Counts[1] == 0, "success messages");
            Reject(() => new NetLog(new string('x', 16385)), "long line");
            Reject(() => new NetLog(string.Concat(Enumerable.Repeat("x\n", 50001))), "line limit");
            string folder = Path.Combine(root, Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(folder);
            string txt = Path.Combine(folder, "copy.txt"), file = Path.Combine(folder, "journal.log");
            NetFiles.Export(txt, Draft);
            Test(NetFiles.ReadLog(txt) == Draft, "text roundtrip");
            Reject(() => NetFiles.Export(txt, "replacement"), "create only");
            Test(File.ReadAllText(txt) == Draft, "unchanged on collision");
            Reject(() => NetFiles.Export(Path.Combine(folder, "hosts"), Draft), "no extensionless output");
            Reject(() => NetFiles.Export(txt + ":data.txt", "a"), "no alternate stream");
            Reject(() => NetFiles.ReadLog(Path.Combine(folder, "a.exe")), "extension allowlist");
            foreach (var enc in new[] { Encoding.UTF8, Encoding.Unicode, Encoding.BigEndianUnicode, Encoding.GetEncoding(1251) })
            {
                File.WriteAllText(file, "Ошибка", enc);
                Test(NetFiles.ReadLog(file) == "Ошибка", "input encoding " + enc.WebName);
            }
            File.WriteAllText(file, "\x1b[31mERROR\x1b[0m");
            Test(NetFiles.ReadLog(file) == "ERROR", "ANSI");
            File.WriteAllBytes(file, new byte[] { 0, 1, 2 });
            Reject(() => NetFiles.ReadLog(file), "binary");
            File.WriteAllBytes(file, new byte[NetFiles.Limit + 1]);
            Reject(() => NetFiles.ReadLog(file), "size limit");
            File.Delete(file);
            File.Delete(txt);
            Directory.Delete(folder, false);
        }

        [STAThread] static int Main()
        {
            try
            {
                string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "net-audit");
                Directory.CreateDirectory(dir);
                Packets();
                Inputs(dir);
                var app = new Application();
                new Shell(true).NetAudit(dir);
                GC.KeepAlive(app);
                Console.WriteLine("PASS {0} assertions, 18 renders. Local fixtures only.", assertions);
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
        }
    }

    internal partial class Shell
    {
        static IEnumerable<T> NetNodes<T>(DependencyObject root) where T : DependencyObject
        {
            if (root is T) yield return (T)root;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); ++i)
                foreach (var child in NetNodes<T>(VisualTreeHelper.GetChild(root, i))) yield return child;
        }
        static void NetClick(DependencyObject root, string caption)
        {
            var button = NetNodes<Button>(root).First(b => AutomationProperties.GetName(b) == caption);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        internal void NetAudit(string folder)
        {
            new WindowInteropHelper(this).EnsureHandle();
            foreach (bool fixtures in new[] { false, true })
            {
                if (fixtures)
                {
                    netDraft = netOriginal = NetOffline.Draft;
                    netReport = new NetHosts(netDraft);
                    NetSetLog(new NetLog(NetOffline.Journal));
                    var a = new NetDns.Answer(new[] { IPAddress.Parse("192.0.2.1") });
                    netDnsResults[0] = new[] { a, new NetDns.Answer("Тайм-аут"), a, a };
                    netDnsTimes[0] = "12:00:00";
                }
                foreach (string theme in new[] { "dark", "light", "compact" })
                {
                    data.Light = theme == "light";
                    Paint();
                    int w = theme == "compact" ? 850 : 1300, h = theme == "compact" ? 640 : 900;
                    foreach (string id in new[] { "dns", "hosts", "analyze" })
                    {
                        var content = id == "dns" ? NetworkDnsPage() : id == "hosts" ? NetworkHostsPage() : NetworkLogPage();
                        body.Content = new Border { Child = content, Padding = new Thickness(30, 26, 30, 35) };
                        canvas.Measure(new Size(w,h));
                        canvas.Arrange(new Rect(0,0,w,h));
                        canvas.UpdateLayout();
                        NetOffline.Test(body.ExtentWidth <= body.ViewportWidth + 2 && body.ExtentHeight > 0, "layout " + id);
                        var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                        bitmap.Render(canvas);
                        var enc = new PngBitmapEncoder();
                        enc.Frames.Add(BitmapFrame.Create(bitmap));
                        var file = System.IO.Path.Combine(folder, theme + "-" + id + (fixtures ? "-local" : "") + ".png");
                        using (var stream = File.Create(file)) enc.Save(stream);
                        bitmap.Clear();

                        if (!fixtures && id == "hosts")
                            NetOffline.Test(netDraft == null && netReport == null, "preview skips hosts");
                        if (fixtures && id == "hosts")
                        {
                            var fields = NetNodes<TextBox>(content).ToArray();
                            var input = fields.Single(f => f.AcceptsReturn);
                            var query = fields.Single(f => !f.AcceptsReturn);
                            query.Text = "discord";
                            NetClick(content, "Далее");
                            NetOffline.Test(input.SelectedText == "discord", "find next");
                            input.Select(0, 0);
                            NetClick(content, "Назад");
                            NetOffline.Test(input.SelectedText == "discord", "wrap backwards");
                            input.Text += "\r\n::1 localhost";
                            NetOffline.Test(netReport == null && netDraft.Length > netOriginal.Length, "invalidate report");
                            NetClick(content, "Проверить");
                            NetOffline.Test(netReport.Duplicates == 1, "revalidate");
                            canvas.UpdateLayout();
                            NetClick(content, "Следующая");
                            NetOffline.Test(input.SelectedText.Contains("discord.com"), "cycle catalog rows");
                            input.Text = netOriginal;
                            query.Text = "";
                            NetClick(content, "Проверить");
                        }
                        if (fixtures && id == "analyze")
                        {
                            var input = NetNodes<TextBox>(content).Single();
                            input.Text = "windivert";
                            NetOffline.Test(netLogQuery == input.Text && NetNodes<TextBlock>(content).Any(t => t.Text.Contains("подпись")), "advice visible");
                            canvas.UpdateLayout();
                            NetClick(content, "Ошибки  2");
                            NetOffline.Test(netCategory == NetLog.Kind.Error && netLogPage == 0, "change severity");
                            netCategory = NetLog.Kind.All;
                            input.Text = "";
                        }
                    }
                }
            }
            NetOffline.Test(messages.Count == 0, "no application log entries");
            Close();
        }
    }
}
