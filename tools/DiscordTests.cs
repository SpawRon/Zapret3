using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Z3
{
    internal static class DiscordOffline
    {
        static int assertions;
        internal static void Test(bool ok, string description)
        {
            if (!ok) throw new Exception(description);
            ++assertions;
        }

        static void Reject(Action run, string label)
        {
            try { run(); }
            catch (ArgumentException) { Test(true, label); return; }
            throw new Exception(label);
        }

        static void Presets()
        {
            var preset = new Preset("Original", true, true, 1)
                { Apps = "Chrome.EXE", Exclude = "example.org", Extra = "example.com" };
            preset.Set(3, '-');
            preset.Set(4, Catalog.Encode(3));
            var draft = new DiscordDraft(preset);
            Test(draft.Method == 0 && draft.Selected.Single() == "chrome.exe", "default choice");
            Test(!draft.Changed(preset) && draft.Conflict(preset) == "", "inactive method");
            draft.Method = 1;
            Test(draft.Conflict(preset) == "Chrome", "application exclusion");
            Reject(() => draft.Plan(preset, false), "cannot save ignored program");
            var separate = draft.Plan(preset, true);
            Test(separate.OnlyApps && separate.Apps == "chrome.exe" && separate.VoiceApps == separate.Apps, "app scope");
            Test(separate.Count == Catalog.Items.Count(s => s.Group == "Discord") && !separate.All &&
                !separate.Quic && separate.Http == 3 && separate.Map[3] == 'x' &&
                separate.Map[4] == Catalog.Encode(3) && separate.Map[0] == '-', "separate web scope");
            Test(separate.Strategy == 1 && separate.Voice == 1 && separate.Extra == "" && separate.Exclude == "", "independent preset");
            Test(!preset.OnlyApps && preset.Voice == 0 && preset.Map[3] == '-' && preset.Apps == "Chrome.EXE", "source untouched");
            preset.OnlyApps = true;
            Test(draft.Conflict(preset) == "", "allowlist");
            draft.Selected.Add("msedge.exe");
            Test(draft.Conflict(preset) == "Edge", "second application excluded");
            preset.Apps = "chrome.exe,msedge.exe";
            foreach (int i in new[] { 1, 2, 3 })
            {
                draft.Method = i;
                var plan = draft.Plan(preset, false);
                Test(plan.Voice == i && plan.VoiceApps == "chrome.exe,msedge.exe" &&
                    plan.Map == preset.Map && plan.Exclude == preset.Exclude &&
                    plan.OnlyApps && plan.All && plan.Apps == preset.Apps && plan.Quic, "voice only " + i);
                Test(!draft.Changed(plan), "same set");
            }
            draft.Selected.Clear();
            Reject(() => draft.Plan(preset, false), "empty application set");
            draft.Selected.Add("unknown.exe");
            Reject(() => draft.Plan(preset, true), "unlisted program");
            draft.Method = 0;
            Test(draft.Plan(separate, false).VoiceApps == null, "disable");
            Reject(() => draft.Plan(preset, true), "new voice plan requires method");
            var all = new DiscordDraft(new Preset("All", true, true, 0)) { Method = 2 };
            all.Selected.UnionWith(DiscordDraft.Files);
            Test(all.Plan(preset, true).VoiceApps.Split(',').Length == 10, "ten supported executables");
        }

        static void Routes()
        {
            foreach (string input in new[] { "localhost:8080", "127.0.0.1:8080", "http://127.0.0.1:8080",
                "http=127.0.0.1:8000;HTTPS=[::1]:8080;socks=localhost:1080", "https=http://localhost:8080" })
            {
                var proxy = DiscordProbe.ParseProxy(input);
                Test(proxy != null && proxy.Port == 8080 && proxy.IsLoopback && proxy.Scheme == "http", "local " + input);
            }
            foreach (string invalid in new[] { null, "", "https://127.0.0.1:8080", "user:pass@127.0.0.1:8080",
                "127.0.0.1:0", "[::1]:65536", "127.0.0.1: 8080", "localhost:8080/other", "localhost",
                "socks=127.0.0.1:1080", "http=localhost:8080", "https=example.org:8080;http=localhost:8080",
                "localhost.example.org:8080", "192.0.2.1:8080", "https=localhost:8080;https=127.0.0.1:8080" })
                Test(DiscordProbe.ParseProxy(invalid) == null, "reject non-local, ambiguous or invalid");
            foreach (bool gateway in new[] { true, false })
            foreach (var proxy in new[] { null, DiscordProbe.ParseProxy("localhost:8080") })
            {
                // Build but never send a request. No registry lookup, DNS or socket.
                var request = DiscordProbe.Request(gateway, proxy);
                Test(request.Address.AbsoluteUri == (gateway ? "https://gateway.discord.gg/?v=10&encoding=json" :
                    "https://discord.com/api/v10/gateway"), "fixed destination");
                Test(request.Method == "GET" && !request.AllowAutoRedirect && request.CookieContainer == null &&
                    !request.UseDefaultCredentials && !request.PreAuthenticate && request.Credentials == null &&
                    request.ServerCertificateValidationCallback == null, "no redirects, credentials or TLS override");
                Test(proxy == null ? request.Proxy == null : ((WebProxy)request.Proxy).Address == proxy &&
                    request.Proxy.Credentials == null && !request.Proxy.IsBypassed(request.Address), "explicit route");
                Test((request.Headers["Sec-WebSocket-Key"] != null) == gateway, "upgrade only for gateway");
            }
            var headers = new WebHeaderCollection { { "Upgrade", "websocket" }, { "Connection", "keep-alive, Upgrade" },
                { "Sec-WebSocket-Accept", "s3pPLMBiTxaQ9kYGzzhZRbK+xOo=" } };
            const string sample = "dGhlIHNhbXBsZSBub25jZQ==";
            Test(DiscordProbe.ValidUpgrade(sample, headers), "RFC 6455 handshake");
            Test(!DiscordProbe.ValidUpgrade("another", headers), "mismatched accept");
            headers["Sec-WebSocket-Extensions"] = "permessage-deflate";
            Test(!DiscordProbe.ValidUpgrade(sample, headers), "unsolicited extensions");
            var source = new CancellationTokenSource();
            source.Cancel();
            try { DiscordProbe.Run(false, source.Token); throw new Exception("cancel before I/O"); }
            catch (OperationCanceledException) { Test(true, "cancel before I/O"); }
            source.Dispose();
        }

        sealed class Fixture : WebSocket
        {
            readonly Queue<byte[]> frames;
            readonly WebSocketMessageType type;
            public int CloseCount;
            public Fixture(WebSocketMessageType type, params string[] input)
            {
                this.type = type;
                frames = new Queue<byte[]>(input.Select(s => Encoding.UTF8.GetBytes(s)));
            }
            public override Task<WebSocketReceiveResult> ReceiveAsync(ArraySegment<byte> buffer, CancellationToken token)
            {
                var frame = frames.Dequeue();
                Buffer.BlockCopy(frame, 0, buffer.Array, buffer.Offset, frame.Length);
                return Task.FromResult(new WebSocketReceiveResult(frame.Length, type, frames.Count == 0));
            }
            public override Task CloseAsync(WebSocketCloseStatus code, string reason, CancellationToken token)
            {
                Test(code == WebSocketCloseStatus.NormalClosure && reason == "", "protocol close");
                ++CloseCount;
                return Task.FromResult(true);
            }
            public override WebSocketCloseStatus? CloseStatus { get { return null; } }
            public override string CloseStatusDescription { get { return null; } }
            public override WebSocketState State { get { return WebSocketState.Open; } }
            public override string SubProtocol { get { return null; } }
            public override void Abort() { throw new Exception("unexpected abort"); }
            public override Task CloseOutputAsync(WebSocketCloseStatus code, string text, CancellationToken token)
            { throw new Exception("half-close"); }
            public override void Dispose() { }
            public override Task SendAsync(ArraySegment<byte> data, WebSocketMessageType type, bool end, CancellationToken token)
            { throw new Exception("no user data may be sent"); }
        }

        static bool Api(string json)
        {
            using (var stream = new MemoryStream(Encoding.UTF8.GetBytes(json)))
                return DiscordProbe.ReadApi(stream);
        }
        static void Payloads()
        {
            Test(Api("{\"url\":\"wss://gateway.discord.gg\"}"), "API");
            Test(Api("{\"url\":\"wss:\\/\\/gateway.discord.gg\\/\"}"), "API optional slash");
            foreach (string json in new[] { "", "wrong", "[]", "{\"url\":null}", "{\"url\":\"wss://gateway.discord.gg.attacker.test\"}",
                "{\"url\":\"ws://gateway.discord.gg\"}", "{\"x\":{\"url\":\"wss://gateway.discord.gg\"}}",
                "{\"url\":\"wss://gateway.discord.gg/?v=10\"}", "{\"url\":\"wss://gateway.discord.gg\",\"url\":\"wrong\"}",
                "{\"url\":\"wss://gateway.discord.gg\"}{}", new string(' ', 16385) })
                Test(!Api(json), "invalid API");
            var hello = new Fixture(WebSocketMessageType.Text, "{\"t\":null,\"op\":", "10,\"d\":{\"heartbeat_interval\":45000}}");
            Test(DiscordProbe.ReadHello(hello, CancellationToken.None) && hello.CloseCount == 1, "fragmented Hello");
            foreach (var text in new[] { "{\"op\":1}", "{\"op\":\"10\"}", "{\"op\":10,\"op\":10}",
                "{\"data\":{\"op\":10}}", "{\"op\":10", "{\"op\":10,}", "{\"op\":10}{}" })
            {
                var fake = new Fixture(WebSocketMessageType.Text, text);
                Test(!DiscordProbe.ReadHello(fake, CancellationToken.None) && fake.CloseCount == 1, "invalid Hello " + text);
            }
            var binary = new Fixture(WebSocketMessageType.Binary, "{\"op\":10}");
            Test(!DiscordProbe.ReadHello(binary, CancellationToken.None), "no binary Hello");
        }

        [STAThread] static int Main()
        {
            try
            {
                Presets();
                Routes();
                Payloads();
                string folder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "discord-audit");
                Directory.CreateDirectory(folder);
                var app = new Application();
                new Shell(true).DiscordAudit(folder);
                GC.KeepAlive(app);
                Console.WriteLine("PASS {0} assertions, 9 renders. No requests, microphone, driver or UAC.", assertions);
                return 0;
            }
            catch (Exception ex) { Console.Error.WriteLine(ex); return 1; }
        }
    }

    internal partial class Shell
    {
        static IEnumerable<T> DiscordNodes<T>(DependencyObject root) where T : DependencyObject
        {
            if (root is T) yield return (T)root;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); ++i)
                foreach (var child in DiscordNodes<T>(VisualTreeHelper.GetChild(root, i))) yield return child;
        }
        static Button DiscordButton(DependencyObject root, string caption)
        {
            return DiscordNodes<Button>(root).First(b => AutomationProperties.GetName(b) == caption);
        }
        static void DiscordClick(DependencyObject root, string caption)
        {
            DiscordButton(root, caption).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        internal void DiscordAudit(string folder)
        {
            new WindowInteropHelper(this).EnsureHandle();
            foreach (var mode in new[] { "idle", "edit", "locked" })
            foreach (var theme in new[] { "dark", "light", "compact" })
            {
                bool edit = mode == "edit", locked = mode == "locked";
                data.Light = theme == "light";
                phase = locked ? Phase.Running : Phase.Off;
                current.Voice = locked ? 1 : 0;
                current.VoiceApps = locked ? "chrome.exe" : null;
                current.Apps = edit ? "msedge.exe" : null;
                discordDrafts.Remove(current);
                if (edit || locked)
                {
                    var pass = new DiscordProbe.Result(true, "HTTP 200", 100);
                    var hello = new DiscordProbe.Result(true, "Hello · op 10", 155);
                    var failed = new DiscordProbe.Result(false, "Истекло время ожидания", 10000);
                    discordReports[0] = new DiscordProbe.Report(false, pass, failed);
                    discordReports[1] = new DiscordProbe.Report(true, pass, hello);
                    discordStamps[0] = discordStamps[1] = "12:00:00 · без модуля";
                }
                Paint();
                var content = DiscordPage();
                body.Content = new Border { Child = content, Padding = new Thickness(30, 26, 30, 35) };
                int w = theme == "compact" ? 850 : 1300, h = theme == "compact" ? 640 : 1000;
                canvas.Measure(new Size(w, h));
                canvas.Arrange(new Rect(0, 0, w, h));
                canvas.UpdateLayout();
                DiscordOffline.Test(DiscordButton(content, "Обычный").IsEnabled == !locked, "editing lock");
                DiscordOffline.Test(!DiscordButton(content, "Сохранить в текущем").IsEnabled, "initial clean");
                if (edit)
                {
                    DiscordClick(content, "Обычный");
                    DiscordOffline.Test(DiscordButton(content, "Сохранить в текущем").IsEnabled, "apply enabled");
                    DiscordOffline.Test(!DiscordButton(content, "Запустить модуль").IsEnabled, "pending choice");
                    DiscordClick(content, "Edge");
                    DiscordOffline.Test(!DiscordButton(content, "Сохранить в текущем").IsEnabled &&
                        DiscordButton(content, "Создать пресет Discord").IsEnabled, "conflict shown");
                    DiscordClick(content, "Создать пресет Discord");
                    DiscordClick(content, "Проверить напрямую");
                    DiscordClick(content, "Копировать адрес");
                    DiscordOffline.Test(discordRoute == -1 && current.Voice == 0 && data.Index == 0, "preview skips actions");
                }
                canvas.UpdateLayout();
                DiscordOffline.Test(body.ExtentWidth <= body.ViewportWidth + 2 && body.ExtentHeight > 0, "fits layout");
                var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
                bitmap.Render(canvas);
                var enc = new PngBitmapEncoder();
                enc.Frames.Add(BitmapFrame.Create(bitmap));
                using (var file = File.Create(System.IO.Path.Combine(folder, theme + "-" + mode + ".png"))) enc.Save(file);
                bitmap.Clear();
            }
            DiscordOffline.Test(messages.Count == 0, "preview leaves log empty");
            Close();
        }
    }
}
