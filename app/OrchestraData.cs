using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Z3
{
    // One session per successful launch. Only the known-profile counts can leave memory.
    internal sealed class OrchestraCounts
    {
        internal long Replies, Misses, Changes, Attempts;
        internal long Outcomes { get { return Replies + Misses; } }
        internal long Events { get { return Outcomes + Changes + Attempts; } }
        internal string Share
        {
            get
            {
                if (Outcomes == 0) return "—";
                double percent = 100.0 * Replies / Outcomes;
                if (Replies > 0 && percent < 0.1) return "< 0,1 %";
                if (Misses > 0 && percent > 99.9) return "> 99,9 %";
                return percent.ToString("0.#", CultureInfo.GetCultureInfo("ru-RU")) + " %";
            }
        }

        internal void Add(int result)
        {
            switch (result)
            {
                case 0: Replies++; break;
                case 1: Misses++; break;
                case 2: Changes++; break;
                case 3: Attempts++; break;
                default: throw new ArgumentOutOfRangeException("result");
            }
        }
    }

    internal sealed class OrchestraRun
    {
        internal const int FeedLimit = 500;
        internal sealed class Entry
        {
            internal readonly DateTime Utc;
            internal readonly int Profile, Strategy, Result;
            internal Entry(DateTime utc, int profile, int strategy, int result)
            {
                Utc = utc;
                Profile = profile;
                Strategy = strategy;
                Result = result;
            }
        }

        internal readonly DateTime Start;
        internal DateTime? End;
        internal readonly int[] Pool;
        internal readonly string Name;
        internal readonly Queue<Entry> Feed = new Queue<Entry>();
        internal readonly OrchestraCounts Total = new OrchestraCounts();
        internal readonly Dictionary<int, OrchestraCounts> Services = new Dictionary<int, OrchestraCounts>();
        readonly long[] minutes = new long[60];
        readonly OrchestraCounts[] buckets = new OrchestraCounts[60];

        internal OrchestraRun(DateTime utc, string name, int[] pool)
        {
            Start = utc;
            Name = name;
            Pool = pool;
        }

        // UTC minutes keep the time axis stable through daylight-saving changes.
        internal OrchestraCounts At(DateTime utc)
        {
            long minute = utc.Ticks / TimeSpan.TicksPerMinute;
            return minutes[minute % 60] == minute ? buckets[minute % 60] : null;
        }

        internal void Add(DateTime utc, int profile, int strategy, int result)
        {
            if (Feed.Count == FeedLimit) Feed.Dequeue();
            Feed.Enqueue(new Entry(utc, profile, strategy, result));
            Total.Add(result);
            OrchestraCounts service;
            if (!Services.TryGetValue(profile, out service)) Services[profile] = service = new OrchestraCounts();
            service.Add(result);
            long minute = utc.Ticks / TimeSpan.TicksPerMinute;
            int index = (int)(minute % 60);
            if (At(utc) == null)
            {
                minutes[index] = minute;
                buckets[index] = new OrchestraCounts();
            }
            buckets[index].Add(result);
        }
    }

    internal sealed class OrchestraBook
    {
        internal const int HistoryLimit = 10;
        internal readonly List<OrchestraRun> Runs = new List<OrchestraRun>();
        internal OrchestraRun Current { get; private set; }
        internal OrchestraRun Latest { get { return Runs.FirstOrDefault(); } }

        // The indices are part of the catalog contract. No names, hostnames, dates,
        // event records or identifiers are serialized, including for "other sites".
        const int Signature = 0x314F335A;
        const long MaxCount = 1000000000000L;
        readonly string file;
        readonly Dictionary<int, OrchestraCounts>[] scores = Enumerable.Range(0, Catalog.Items.Length)
            .Select(i => new Dictionary<int, OrchestraCounts>()).ToArray();
        internal bool Remember { get; private set; }
        internal bool Dirty { get; private set; }
        internal string Issue { get; private set; }
        internal int Known { get { return scores.Count(s => s.Count > 0); } }

        internal OrchestraBook(string path)
        {
            file = path;
            if (file == null || !File.Exists(file)) return;
            try
            {
                using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read))
                using (var input = new BinaryReader(stream))
                {
                    if (stream.Length > 4L + (long)scores.Length * Catalog.Names.Length * 24 ||
                        input.ReadInt32() != Signature) throw new InvalidDataException();
                    while (stream.Position < stream.Length)
                    {
                        int profile = input.ReadInt32(), key = input.ReadInt32();
                        long replies = input.ReadInt64(), misses = input.ReadInt64();
                        if (profile < 0 || profile >= scores.Length || key < 0 || key >= Catalog.Names.Length ||
                            replies < 0 || replies > MaxCount || misses < 0 || misses > MaxCount ||
                            replies + misses == 0 || scores[profile].ContainsKey(key)) throw new InvalidDataException();
                        scores[profile].Add(key, new OrchestraCounts { Replies = replies, Misses = misses });
                    }
                    Remember = true;
                }
            }
            catch (Exception)
            {
                foreach (var row in scores) row.Clear();
                Issue = "Не удалось прочитать статистику. Сохранение отключено. Сбрось статистику, чтобы удалить старый файл.";
            }
        }

        // Save on stop or exit, never per packet. Switch-off removes the only stored copy.
        internal bool Storage(bool on)
        {
            try
            {
                if (file != null)
                {
                    if (on) Write();
                    else
                    {
                        try { File.Delete(file); }
                        catch (DirectoryNotFoundException) { }
                    }
                }
                Remember = on;
                Issue = null;
                Dirty = false;
                return true;
            }
            catch (Exception)
            {
                Issue = on ? "Не удалось записать статистику на диск. Проверь доступ к папке данных." :
                    "Не удалось удалить файл статистики. Проверь доступ к папке данных.";
                return false;
            }
        }

        void Write()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            string temp = file + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                using (var output = new BinaryWriter(stream))
                {
                    output.Write(Signature);
                    for (int i = 0; i < scores.Length; i++)
                    foreach (var item in scores[i])
                    {
                        output.Write(i);
                        output.Write(item.Key);
                        output.Write(item.Value.Replies);
                        output.Write(item.Value.Misses);
                    }
                }
                if (File.Exists(file)) File.Replace(temp, file, null);
                else File.Move(temp, file);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        internal void Flush()
        {
            if (Remember && Dirty) Storage(true);
        }

        internal void State(Phase next, Preset preset, DateTime utc)
        {
            if (next != Phase.Running || String.IsNullOrEmpty(preset.Orchestra))
            {
                if (Current == null) return;
                Current.End = utc;
                Current = null;
                Flush();
                return;
            }
            if (Current != null) return;
            int[] pool = OrchestraPool.Parse(preset.Orchestra);
            if (pool.Length == 0) return;
            Current = new OrchestraRun(utc, preset.Name, pool);
            Runs.Insert(0, Current);
            if (Runs.Count > HistoryLimit) Runs.RemoveAt(HistoryLimit);
        }

        internal void Add(DateTime utc, int profile, int strategy, int result)
        {
            if (Current == null || profile < -1 || profile >= Catalog.Items.Length ||
                !Current.Pool.Contains(strategy) || result < 0 || result > 3) return;
            Current.Add(utc, profile, strategy, result);
            if (profile < 0 || result >= 2) return;
            var row = scores[profile];
            OrchestraCounts tally;
            if (!row.TryGetValue(strategy, out tally)) row[strategy] = tally = new OrchestraCounts();
            if (tally.Replies < MaxCount && tally.Misses < MaxCount) tally.Add(result);
            Dirty = true;
        }

        internal IEnumerable<KeyValuePair<int, OrchestraCounts>> Results(int profile)
        {
            return scores[profile].OrderByDescending(pair => Rank(pair.Value)).ThenBy(pair => pair.Key);
        }

        // Wilson lower bound. A single lucky connection should not displace
        // a reliable strategy with many observations. Suggestions never change a preset.
        static double Rank(OrchestraCounts counts)
        {
            const double z = 1.96;
            double n = counts.Outcomes, p = counts.Replies / n;
            return (p + z * z / (2 * n) - z * Math.Sqrt((p * (1 - p) + z * z / (4 * n)) / n)) / (1 + z * z / n);
        }

        internal int Best(int profile)
        {
            if (profile < 0 || profile >= scores.Length) return -1;
            return Results(profile).Where(pair => pair.Value.Replies >= 3 &&
                pair.Value.Replies >= 2 * pair.Value.Misses).Select(pair => pair.Key).DefaultIfEmpty(-1).First();
        }

        internal void ForgetCompleted()
        {
            Runs.RemoveAll(run => run != Current);
        }

        internal void Clear()
        {
            foreach (var row in scores) row.Clear();
            if (Current != null) Current = new OrchestraRun(Current.Start, Current.Name, Current.Pool);
            Runs.Clear();
            if (Current != null) Runs.Add(Current);
            Dirty = true;
            if (Remember || Issue != null) Storage(Remember);
        }
    }

    internal static class OrchestraPool
    {
        internal const int Min = 2, Max = 12;
        internal const string Default = "0,27,11,12";
        internal static int[] Parse(string text)
        {
            if (String.IsNullOrEmpty(text) || text.Length > Profiles.ListLimit) return new int[0];
            string[] parts = text.Split(',');
            var values = new List<int>();
            if (parts.Length < Min || parts.Length > Max) return new int[0];
            foreach (string part in parts)
            {
                int id;
                string token = part.Trim(' ', '\t');
                if (token.Any(c => c < '0' || c > '9') ||
                    !Int32.TryParse(token, NumberStyles.None, CultureInfo.InvariantCulture, out id) ||
                    id < 0 || id >= Catalog.Names.Length || values.Contains(id)) return new int[0];
                values.Add(id);
            }
            return values.ToArray();
        }

        internal static string Encode(IEnumerable<int> ids)
        {
            return String.Join(",", ids.Select(id => id.ToString(CultureInfo.InvariantCulture)));
        }
    }
}
