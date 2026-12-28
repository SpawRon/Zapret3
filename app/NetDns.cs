using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;

namespace Z3
{
    // One choice per request. Neither imported data nor the clipboard supplies endpoints.
    internal static class NetDns
    {
        internal static readonly string[] Sites = { "www.youtube.com", "discord.com", "web.telegram.org", "github.com" };
        internal static readonly string[] Sources = { "Windows", "Cloudflare", "Google", "Quad9" };
        internal static readonly string[] Servers = { "", "1.1.1.1", "8.8.8.8", "9.9.9.9" };
        const int TimeoutMs = 4500;

        internal sealed class Answer
        {
            internal readonly string[] Addresses;
            internal readonly string Error;
            internal long Milliseconds;
            internal Answer(string error) { Addresses = new string[0]; Error = error; }
            internal Answer(IEnumerable<IPAddress> result)
            {
                Addresses = result.Where(a => a.AddressFamily == AddressFamily.InterNetwork)
                    .Select(a => a.ToString()).Distinct().OrderBy(a => a, StringComparer.Ordinal).ToArray();
                Error = Addresses.Length == 0 ? "Нет адресов IPv4" : "";
            }
        }

        internal static string Summary(Answer[] rows)
        {
            var count = rows.Count(a => a.Addresses.Length > 0);
            if (count == 0) return "Ни один источник не вернул IPv4";
            if (rows[0].Addresses.Length == 0) return "Windows не вернула IPv4, у публичных DNS есть ответ";
            if (count == 1) return "Только Windows вернула IPv4";
            bool different = rows.Skip(1).Any(a => a.Addresses.Length > 0 && !a.Addresses.SequenceEqual(rows[0].Addresses));
            return different ? "Наборы адресов отличаются" : "Полученные адреса совпадают";
        }

        // Do not change the default resolver, cache or proxy settings. The system result
        // can include hosts and cached records. Only compare A records in the UI.
        internal static Task<Answer[]> Compare(int site)
        {
            string domain = Sites[site];
            return Task.WhenAll(Servers.Select(server => Query(domain, server)));
        }

        static async Task<Answer> Query(string domain, string server)
        {
            var watch = Stopwatch.StartNew();
            Answer result;
            try
            {
                if (server == "")
                {
                    var system = SystemAnswer(domain);
                    result = await Task.WhenAny(system, Task.Delay(TimeoutMs)).ConfigureAwait(false) == system
                        ? await system : new Answer("Тайм-аут Windows");
                }
                else result = await Task.Run(() => PublicAnswer(domain, server)).ConfigureAwait(false);
            }
            catch (SocketException e)
            {
                result = new Answer(e.SocketErrorCode == SocketError.TimedOut ? "Тайм-аут" : "Ошибка сети");
            }
            catch (InvalidDataException) { result = new Answer("Некорректный ответ DNS"); }
            catch (Exception) { result = new Answer("Ошибка проверки"); }
            result.Milliseconds = watch.ElapsedMilliseconds;
            return result;
        }

        static async Task<Answer> SystemAnswer(string domain)
        {
            // The Windows resolver may finish after the display timeout. Consume failures here.
            try { return new Answer(await Dns.GetHostAddressesAsync(domain + ".").ConfigureAwait(false)); }
            catch (SocketException e)
            {
                return new Answer(e.SocketErrorCode == SocketError.HostNotFound ? "Имя не найдено" : "Ошибка DNS Windows");
            }
            catch (Exception) { return new Answer("Ошибка DNS Windows"); }
        }

        static Answer PublicAnswer(string domain, string server)
        {
            var id = new byte[2];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(id);
            byte[] request = Question(domain, id);
            using (var socket = new UdpClient(AddressFamily.InterNetwork))
            {
                socket.Client.SendTimeout = socket.Client.ReceiveTimeout = TimeoutMs;
                var remote = new IPEndPoint(IPAddress.Parse(server), 53);
                socket.Connect(remote);
                socket.Send(request, request.Length);
                IPEndPoint sender = null;
                var response = socket.Receive(ref sender);
                if (!remote.Equals(sender)) throw new InvalidDataException();
                return Decode(response, request, domain);
            }
        }

        internal static byte[] Question(string domain, byte[] id)
        {
            var packet = new List<byte> { id[0], id[1], 1, 0, 0, 1, 0, 0, 0, 0, 0, 0 };
            foreach (string part in domain.Split('.'))
            {
                packet.Add((byte)part.Length);
                packet.AddRange(Encoding.ASCII.GetBytes(part));
            }
            packet.AddRange(new byte[] { 0, 0, 1, 0, 1 }); // end of QNAME, A, IN
            return packet.ToArray();
        }

        static int Number(byte[] packet, int offset)
        {
            if (offset + 2 > packet.Length) throw new InvalidDataException();
            return packet[offset] * 256 + packet[offset + 1];
        }

        // Accept compressed owner names and CNAME targets, with bounded indirection.
        static string ReadName(byte[] packet, ref int offset)
        {
            int cursor = offset, afterPointer = -1, jumps = 0;
            var name = new StringBuilder();
            while (cursor < packet.Length)
            {
                int length = packet[cursor++];
                if (length == 0)
                {
                    offset = afterPointer < 0 ? cursor : afterPointer;
                    return name.ToString();
                }
                if ((length & 192) == 192)
                {
                    int target = Number(packet, cursor - 1) & 16383;
                    if (target < 12 || target >= cursor - 1 || ++jumps > 32) throw new InvalidDataException();
                    if (afterPointer < 0) afterPointer = cursor + 1;
                    cursor = target;
                    continue;
                }
                if (length > 63 || cursor + length > packet.Length) throw new InvalidDataException();
                if (name.Length != 0) name.Append('.');
                for (int i = 0; i < length; i++)
                {
                    byte value = packet[cursor++];
                    if (value <= 32 || value >= 127 || value == '.') throw new InvalidDataException();
                    name.Append((char)value);
                }
                if (name.Length > 253) throw new InvalidDataException();
            }
            throw new InvalidDataException();
        }

        internal static Answer Decode(byte[] packet, byte[] question, string domain)
        {
            if (packet.Length < question.Length || packet.Length > 512 ||
                Number(packet, 0) != Number(question, 0) || (packet[2] & 248) != 128 ||
                Number(packet, 4) != 1 || !packet.Skip(12).Take(question.Length - 12).SequenceEqual(question.Skip(12)))
                throw new InvalidDataException();
            if ((packet[2] & 2) != 0) return new Answer("Ответ сокращён (UDP)");
            int code = packet[3] & 15;
            if (code != 0) return new Answer(code == 3 ? "Имя не найдено" : code == 5 ? "Запрос отклонён" :
                code == 2 ? "Ошибка сервера" : "Код DNS " + code);

            var aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var records = new List<KeyValuePair<string, IPAddress>>();
            int offset = question.Length;
            for (int i = 0; i < Number(packet, 6); i++)
            {
                string name = ReadName(packet, ref offset);
                int type = Number(packet, offset);
                int recordClass = Number(packet, offset + 2);
                int length = Number(packet, offset + 8);
                offset += 10;
                int next = offset + length;
                if (next > packet.Length) throw new InvalidDataException();
                if (recordClass == 1 && type == 1 && length == 4)
                    records.Add(new KeyValuePair<string, IPAddress>(name, new IPAddress(packet.Skip(offset).Take(4).ToArray())));
                if (recordClass == 1 && type == 5)
                {
                    string alias = ReadName(packet, ref offset);
                    if (offset != next || aliases.ContainsKey(name)) throw new InvalidDataException();
                    aliases.Add(name, alias);
                }
                offset = next;
            }
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            while (aliases.ContainsKey(domain))
            {
                if (!visited.Add(domain)) throw new InvalidDataException();
                domain = aliases[domain];
            }
            return new Answer(records.Where(a => a.Key.Equals(domain, StringComparison.OrdinalIgnoreCase)).Select(a => a.Value));
        }
    }
}
