using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace Z3
{
    internal static class NetFiles
    {
        internal const int Limit = 2 * 1024 * 1024;
        static readonly Encoding StrictUtf8 = new UTF8Encoding(false, true);

        internal static string ReadHosts()
        {
            return Read(Path.Combine(Environment.SystemDirectory, @"drivers\etc\hosts"), false);
        }

        // Reject UNC paths, streams, device paths and links to other locations.
        static void CheckLocal(string file, bool existing)
        {
            if (file.Length < 4 || !char.IsLetter(file[0]) || file[1] != ':' || file[2] != '\\' ||
                file.IndexOf(':', 2) != -1 || file != Path.GetFullPath(file))
                throw new InvalidDataException("Выбери обычный файл на локальном диске.");
            var drive = new DriveInfo(file.Substring(0, 3));
            if (drive.DriveType != DriveType.Fixed && drive.DriveType != DriveType.Removable &&
                drive.DriveType != DriveType.Ram)
                throw new InvalidDataException("Выбери файл на локальном диске.");
            string current = drive.Name;
            var parts = file.Substring(3).Split('\\');
            for (int i = 0; i < parts.Length; ++i)
            {
                if (Regex.IsMatch(parts[i], @"^(CON|PRN|AUX|NUL|COM[1-9]|LPT[1-9])(\.|$)", RegexOptions.IgnoreCase))
                    throw new InvalidDataException("Выбери другое имя файла.");
                current = Path.Combine(current, parts[i]);
                if (!existing && i + 1 == parts.Length) break;
                if ((File.GetAttributes(current) & FileAttributes.ReparsePoint) != 0)
                    throw new InvalidDataException("Выбери файл напрямую, вне папок со ссылками.");
            }
        }

        internal static string ReadLog(string file)
        {
            var ext = Path.GetExtension(file);
            if (!ext.Equals(".txt", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".log", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Выбери файл TXT или LOG.");
            return Read(file, true);
        }

        static string Read(string file, bool log)
        {
            CheckLocal(file, true);
            byte[] data;
            using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            using (var reader = new BinaryReader(stream))
            {
                if (stream.Length > Limit) throw new InvalidDataException("Размер файла превышает 2 МБ.");
                data = reader.ReadBytes((int)stream.Length);
            }
            string text;
            if (data.Length >= 2 && (data[0] == 255 && data[1] == 254 || data[0] == 254 && data[1] == 255))
                text = new UnicodeEncoding(data[0] == 254, true, true).GetString(data, 2, data.Length - 2);
            else
            {
                try { text = StrictUtf8.GetString(data).TrimStart('\uFEFF'); }
                catch (DecoderFallbackException) { text = Encoding.GetEncoding(1251).GetString(data); }
            }
            if (log) text = Regex.Replace(text, @"\x1B\[[0-9;]*m", "");
            if (text.Any(c => char.IsControl(c) && c != '\r' && c != '\n' && c != '\t'))
                throw new InvalidDataException("Нужен текстовый файл в UTF-8, UTF-16 с BOM или Windows-1251.");
            return text;
        }

        internal static void Export(string file, string draft)
        {
            if (!Path.GetExtension(file).Equals(".txt", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Укажи новое имя с расширением .txt.");
            CheckLocal(file, false);
            var bytes = StrictUtf8.GetBytes(draft);
            using (var output = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                output.Write(bytes, 0, bytes.Length);
        }
    }

    internal sealed class NetHosts
    {
        internal sealed class Finding
        {
            internal readonly int Number;
            internal readonly string Note;
            internal Finding(int number, string note) { Number = number; Note = note; }
        }

        static readonly HashSet<string> CatalogHosts = new HashSet<string>(
            Catalog.Items.SelectMany(i => i.Hosts.Split(',')), StringComparer.OrdinalIgnoreCase);
        static readonly IdnMapping Idn = new IdnMapping { UseStd3AsciiRules = true };
        internal readonly List<Finding> Problems = new List<Finding>();
        internal readonly List<Finding> Matches = new List<Finding>();
        internal int Entries, Duplicates;

        static bool InCatalog(string host)
        {
            if (CatalogHosts.Contains(host)) return true;
            for (int index = host.IndexOf('.'); index >= 0; index = host.IndexOf('.', index + 1))
                if (CatalogHosts.Contains(host.Substring(index + 1))) return true;
            return false;
        }

        static string Domain(string value)
        {
            if (value.EndsWith(".", StringComparison.Ordinal)) value = value.Substring(0, value.Length - 1);
            if (value.Length == 0 || value.Length > 253 || value.EndsWith(".", StringComparison.Ordinal)) return null;
            string host;
            try { host = Idn.GetAscii(value); }
            catch (ArgumentException) { return null; }
            return Uri.CheckHostName(host) == UriHostNameType.Dns ? host : null;
        }

        internal NetHosts(string text)
        {
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var reader = new StringReader(text))
            {
                string line;
                int n = 0;
                while ((line = reader.ReadLine()) != null)
                {
                    n++;
                    int comment = line.IndexOf('#');
                    if (comment >= 0) line = line.Substring(0, comment);
                    string[] parts = line.Split(new[] { ' ', '\t' }, StringSplitOptions.RemoveEmptyEntries);
                    if (parts.Length == 0) continue;
                    IPAddress ip;
                    if (parts[0].IndexOfAny(new[] { '[', ']', '%' }) >= 0 || !IPAddress.TryParse(parts[0], out ip) ||
                        ip.AddressFamily == AddressFamily.InterNetwork && ip.ToString() != parts[0])
                    {
                        Problems.Add(new Finding(n, "Начни строку с полного адреса IPv4 или IPv6."));
                        continue;
                    }
                    if (parts.Length == 1)
                    {
                        Problems.Add(new Finding(n, "После IP укажи имя через пробел."));
                        continue;
                    }
                    bool invalid = false;
                    for (int i = 1; i < parts.Length; ++i)
                    {
                        var host = Domain(parts[i]);
                        if (host == null)
                        {
                            if (!invalid) Problems.Add(new Finding(n, "Проверь имя. Убери протокол, порт, путь и символы маски."));
                            invalid = true;
                            continue;
                        }
                        Entries++;
                        if (!seen.Add(ip + " " + host)) Duplicates++;
                        if (InCatalog(host)) Matches.Add(new Finding(n, host + "  →  " + ip));
                    }
                }
            }
        }
    }

    internal sealed class NetLog
    {
        internal enum Kind { All, Error, Warning, Other }
        internal sealed class Entry
        {
            internal readonly Kind Category;
            internal readonly string Text;
            internal readonly int Number;
            internal readonly string Advice;
            internal Entry(string text, int number)
            {
                Text = text;
                Number = number;
                string row = text.ToLowerInvariant();
                bool denied = Has(row, "access is denied", "access denied", "permission denied", "отказано в доступе");
                bool missing = Has(row, "no such file", "file not found", "cannot find the file", "не удается найти файл");
                bool syntax = Has(row, "unknown option", "unrecognized option", "unknown argument", "invalid argument",
                    "bad parameter", "invalid parameter", "invalid option", "неизвестный параметр");
                bool timeout = Has(row, "timed out", "timeout expired", "тайм-аут", "превышено время ожидания");
                bool driver = Has(row, "windivert", "win_divert");
                var code = driver ? DriverCode.Match(row).Groups[1].Value : "";
                bool failure = denied || missing || syntax || code.Length != 0 || Has(row, "failed", "failure", "fatal", "ошиб", "не удалось",
                    "cannot open", "can't open", "could not", "unable to", "exception", "traceback") ||
                    ErrorMarker.IsMatch(row) && !NoErrors.IsMatch(row);
                bool warn = Has(row, "warn", "предупрежд", "[w]", "конфликт", "conflict") || timeout;
                Category = failure ? Kind.Error : warn ? Kind.Warning : Kind.Other;
                if (!failure && !warn) return;
                if (denied || code == "5")
                    Advice = "Проверь, было ли подтверждено окно Windows при запуске модуля. На рабочем ПК уточни права у администратора.";
                else if (missing || code == "2")
                    Advice = "Сверь комплектность и контрольные суммы файлов ядра. Если файл пропал, посмотри журнал защиты Windows.";
                else if (driver && (code == "577" || code == "1275" || row.Contains("signature")))
                    Advice = "Проверь подпись и совместимость драйвера с Windows. Оставь защиту включённой.";
                else if (syntax || code == "87")
                    Advice = "Сверь параметры профиля с версией ядра. Повтори запуск со встроенным пресетом.";
                else if (driver)
                    Advice = "Проверь версию WinDivert и наличие других запущенных сетевых фильтров. Сравни время ошибки с журналом Windows.";
                else if (row.Contains("lua"))
                    Advice = "Сверь версию ядра и комплект Lua с одним выпуском. Проверь номер строки в сообщении.";
                else if (Has(row, "hostlist", "ipset", "список"))
                    Advice = "Проверь доступ к списку, кодировку и формат записей. Доменные имена указывают без протокола и порта.";
                else if (timeout)
                    Advice = "Сравни время ожидания с ответами DNS и доступностью сайта в браузере.";
                else if (Has(row, "already running", "already in use", "уже запущен", "conflict"))
                    Advice = "Уточни, нет ли второго экземпляра winws2. Проверь раздел «Прокси и VPN».";
            }
        }
        static readonly Regex ErrorMarker = new Regex(@"\berrors?\b|\[e\]|already running|already in use");
        static readonly Regex NoErrors = new Regex(@"\b(no errors?|0 errors?|errors?\s*[:=]\s*0)\b");
        static readonly Regex DriverCode = new Regex(@"(?:\berror(?:\s+code)?|failed|windivertopen|ошибка)[\s:(=#-]*(2|5|87|577|1275)\b");
        static bool Has(string row, params string[] words) { return words.Any(row.Contains); }

        internal readonly List<Entry> Lines = new List<Entry>();
        internal readonly int[] Counts = new int[4];

        internal NetLog(string text)
        {
            using (var reader = new StringReader(text))
            {
                int n = 0;
                string line;
                while ((line = reader.ReadLine()) != null)
                {
                    n++;
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    if (Lines.Count >= 50000 || line.Length > 16384)
                        throw new InvalidDataException("Выбери фрагмент до 50 000 строк, до 16 384 знаков на строку.");
                    var entry = new Entry(line, n);
                    Lines.Add(entry);
                    Counts[(int)entry.Category]++;
                }
                Counts[0] = Lines.Count;
            }
        }

        internal IEnumerable<Entry> Filter(Kind kind, string search)
        {
            string word = search.Trim();
            return Lines.Where(e => (kind == Kind.All || kind == e.Category) &&
                e.Text.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0);
        }
    }
}
