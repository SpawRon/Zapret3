using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Cache;
using System.Net.WebSockets;
using System.Runtime.Serialization.Json;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Xml;
using Microsoft.Win32;

namespace Z3
{
    // Public, synchronous entry point shared by the desktop and an explicit CLI check.
    // No target, credentials or proxy address can be supplied by a preset.
    public static class DiscordProbe
    {
        const string ApiUrl = "https://discord.com/api/v10/gateway";
        const string GatewayUrl = "wss://gateway.discord.gg";
        const int Deadline = 10000;
        const int MaxBytes = 16384;

        public sealed class Result
        {
            public bool Success { get; private set; }
            public string Summary { get; private set; }
            public long Milliseconds { get; private set; }

            internal Result(bool success, string summary, long milliseconds)
            {
                Success = success;
                Summary = summary;
                Milliseconds = milliseconds;
            }
        }

        public sealed class Report
        {
            public bool ViaProxy { get; private set; }
            public Result Api { get; private set; }
            public Result Gateway { get; private set; }

            internal Report(bool viaProxy, Result api, Result gateway)
            {
                ViaProxy = viaProxy;
                Api = api;
                Gateway = gateway;
            }
        }

        // Accept an explicit HTTP endpoint for HTTPS only. Never fetch PAC, resolve
        // a proxy hostname, use proxy credentials or retry over a different route.
        internal static Uri ParseProxy(string setting)
        {
            if (string.IsNullOrWhiteSpace(setting) || setting.Length > 4096) return null;
            var entries = setting.Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(s => s.Trim()).ToArray();
            if (entries.Length == 0) return null;
            string endpoint = entries[0];
            if (setting.Contains("="))
            {
                var https = entries.Where(s => s.StartsWith("https=", StringComparison.OrdinalIgnoreCase)).ToArray();
                if (https.Length != 1) return null;
                endpoint = https[0].Substring(6).Trim();
            }
            else if (entries.Length != 1) return null;
            if (endpoint.StartsWith("http://", StringComparison.OrdinalIgnoreCase))
                endpoint = endpoint.Substring(7);
            int colon = endpoint.LastIndexOf(':');
            int port;
            if (colon < 1 || !int.TryParse(endpoint.Substring(colon + 1), NumberStyles.None,
                CultureInfo.InvariantCulture, out port) || port < 1 || port > 65535) return null;
            string host = endpoint.Substring(0, colon);
            if (string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)) host = "127.0.0.1";
            if (host != "127.0.0.1" && host != "[::1]") return null;
            return new UriBuilder("http", host, port).Uri;
        }

        static Uri LocalProxy()
        {
            try
            {
                using (var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Internet Settings"))
                {
                    if (key == null || !object.Equals(key.GetValue("ProxyEnable"), 1)) return null;
                    return ParseProxy(key.GetValue("ProxyServer", null, RegistryValueOptions.DoNotExpandEnvironmentNames) as string);
                }
            }
            catch (Exception) { return null; }
        }

        public static bool HasLocalProxy() { return LocalProxy() != null; }

        public static Report Run(bool viaProxy) { return Run(viaProxy, CancellationToken.None); }

        internal static Report Run(bool viaProxy, CancellationToken cancel)
        {
            cancel.ThrowIfCancellationRequested();
            Uri proxy = viaProxy ? LocalProxy() : null;
            if (viaProxy && proxy == null)
            {
                var missing = new Result(false, "Локальный прокси не найден", 0);
                return new Report(true, missing, missing);
            }
            var api = Check(false, proxy, cancel);
            cancel.ThrowIfCancellationRequested();
            return new Report(viaProxy, api, Check(true, proxy, cancel));
        }

        // The Framework WebSocket request factory creates a new handshake key and
        // exposes a duplex stream for 101. Retain control of redirects on BOTH requests.
        internal static HttpWebRequest Request(bool gateway, Uri proxy)
        {
            if (gateway) WebSocket.RegisterPrefixes();
            var request = (HttpWebRequest)WebRequest.Create(gateway ? GatewayUrl + "/?v=10&encoding=json" : ApiUrl);
            request.Method = "GET";
            request.AllowAutoRedirect = false;
            request.UseDefaultCredentials = false;
            request.PreAuthenticate = false;
            request.CookieContainer = null;
            request.Proxy = proxy == null ? null : new WebProxy(proxy, false);
            request.CachePolicy = new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
            request.UserAgent = "Zapret3/3.3";
            request.MaximumResponseHeadersLength = 32;
            request.ReadWriteTimeout = request.Timeout = Deadline;
            if (!gateway) request.KeepAlive = false;
            return request;
        }

        static Result Check(bool gateway, Uri proxy, CancellationToken cancel)
        {
            var clock = Stopwatch.StartNew();
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel))
            {
                timeout.CancelAfter(Deadline);
                bool success = false;
                string status;
                try
                {
                    var request = Request(gateway, proxy);
                    using (timeout.Token.Register(request.Abort))
                    using (var response = (HttpWebResponse)request.GetResponse())
                    {
                        int code = (int)response.StatusCode;
                        status = "HTTP " + code;
                        if (!gateway && code == 200)
                        {
                            using (var body = response.GetResponseStream()) success = ReadApi(body);
                            status = success ? "HTTP 200" : "Ответ API не распознан";
                        }
                        if (gateway && code == 101)
                        {
                            if (!ValidUpgrade(request.Headers["Sec-WebSocket-Key"], response.Headers))
                                throw new InvalidDataException();
                            using (var stream = response.GetResponseStream())
                            using (var socket = WebSocket.CreateClientWebSocket(stream, null, 4096, 4096,
                                Timeout.InfiniteTimeSpan, false, WebSocket.CreateClientBuffer(4096, 4096)))
                            {
                                success = ReadHello(socket, timeout.Token);
                                status = success ? "Hello · op 10" : "Вместо Hello другой ответ";
                            }
                        }
                    }
                }
                catch (WebException e)
                {
                    using (var response = e.Response as HttpWebResponse)
                        status = response == null ? Error(e.Status) : "HTTP " + (int)response.StatusCode;
                }
                catch (InvalidDataException) { status = "Неожиданный ответ"; }
                catch (WebSocketException) { status = "Обрыв WebSocket"; }
                catch (Exception) { status = "Нет ответа"; }
                cancel.ThrowIfCancellationRequested();
                if (!success && timeout.IsCancellationRequested) status = "Истекло время ожидания";
                return new Result(success, status, clock.ElapsedMilliseconds);
            }
        }

        static string Error(WebExceptionStatus status)
        {
            switch (status)
            {
                case WebExceptionStatus.Timeout: return "Истекло время ожидания";
                case WebExceptionStatus.NameResolutionFailure: return "Ошибка DNS";
                case WebExceptionStatus.SecureChannelFailure:
                case WebExceptionStatus.TrustFailure: return "Ошибка TLS";
                case WebExceptionStatus.ConnectFailure: return "Нет подключения";
                default: return "Нет ответа";
            }
        }

        internal static bool ValidUpgrade(string key, WebHeaderCollection headers)
        {
            if (string.IsNullOrEmpty(key) ||
                !string.Equals(headers["Upgrade"], "websocket", StringComparison.OrdinalIgnoreCase) ||
                !(headers["Connection"] ?? "").Split(',').Any(value =>
                    string.Equals(value.Trim(), "Upgrade", StringComparison.OrdinalIgnoreCase)) ||
                headers["Sec-WebSocket-Protocol"] != null || headers["Sec-WebSocket-Extensions"] != null) return false;
            // RFC 6455 section 4.2.2 requires this exact digest for Sec-WebSocket-Accept.
            using (var hash = SHA1.Create())
                return Convert.ToBase64String(hash.ComputeHash(Encoding.ASCII.GetBytes(
                    key + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11"))) == headers["Sec-WebSocket-Accept"];
        }

        internal static bool ReadApi(Stream body)
        {
            var bytes = new byte[MaxBytes + 1];
            int length = 0;
            while (length <= MaxBytes)
            {
                int count = body.Read(bytes, length, bytes.Length - length);
                if (count == 0) return ValidJson(bytes, length, false);
                length += count;
            }
            return false;
        }

        internal static bool ReadHello(WebSocket socket, CancellationToken token)
        {
            var bytes = new byte[MaxBytes];
            int length = 0;
            bool valid = false;
            while (length < MaxBytes)
            {
                var part = socket.ReceiveAsync(new ArraySegment<byte>(bytes, length, MaxBytes - length),
                    token).GetAwaiter().GetResult();
                if (part.MessageType != WebSocketMessageType.Text) break;
                length += part.Count;
                if (part.EndOfMessage)
                {
                    valid = ValidJson(bytes, length, true);
                    break;
                }
            }
            // Only a protocol close. No Identify, heartbeat, token or account data.
            using (var close = CancellationTokenSource.CreateLinkedTokenSource(token))
            {
                close.CancelAfter(1500);
                try { socket.CloseAsync(WebSocketCloseStatus.NormalClosure, "", close.Token).GetAwaiter().GetResult(); }
                catch (OperationCanceledException) { token.ThrowIfCancellationRequested(); }
                catch (WebSocketException) { }
            }
            return valid;
        }

        // The Framework JSON reader accepts trailing commas and stops at the first
        // object. Reject ambiguous framing before asking it to decode the fields.
        static bool SingleObject(byte[] bytes, int length)
        {
            bool quoted = false;
            int depth = 0;
            char previous = '\0';
            for (int i = 0; i < length; i++)
            {
                char ch = (char)bytes[i];
                if (quoted)
                {
                    if (ch == '\\') i++;
                    else if (ch == '"') quoted = false;
                    continue;
                }
                if (ch == ' ' || ch == '\t' || ch == '\r' || ch == '\n') continue;
                if (depth == 0 && (previous != '\0' || ch != '{')) return false;
                if (ch == '"') quoted = true;
                if (ch == '{' || ch == '[') depth++;
                if (ch == '}' || ch == ']')
                {
                    if (previous == ',') return false;
                    depth--;
                }
                previous = ch;
            }
            return !quoted && depth == 0 && previous == '}';
        }

        // Inspect only the typed top-level field, never an embedded URL/opcode or a substring.
        internal static bool ValidJson(byte[] bytes, int length, bool hello)
        {
            if (length <= 0 || length > MaxBytes || !SingleObject(bytes, length)) return false;
            try
            {
                using (var reader = JsonReaderWriterFactory.CreateJsonReader(bytes, 0, length,
                    new UTF8Encoding(false, true), new XmlDictionaryReaderQuotas { MaxDepth = 16 }, null))
                {
                    if (!reader.Read() || reader.GetAttribute("type") != "object") return false;
                    reader.ReadStartElement();
                    bool found = false;
                    while (reader.NodeType == XmlNodeType.Element)
                    {
                        if (reader.LocalName != (hello ? "op" : "url")) { reader.Skip(); continue; }
                        if (found || reader.GetAttribute("type") != (hello ? "number" : "string")) return false;
                        string value = reader.ReadElementContentAsString();
                        found = hello ? value == "10" : value == GatewayUrl || value == GatewayUrl + "/";
                        if (!found) return false;
                    }
                    reader.ReadEndElement();
                    return found && reader.EOF;
                }
            }
            catch (XmlException) { return false; }
            catch (ArgumentException) { return false; }
        }
    }
}
