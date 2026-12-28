using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;

namespace Z3
{
    // Seven required 3.0 fields and optional 3.1 and 3.2 fields. The wire format is a flat
    // allow-list: the library-only metadata and unknown JSON keys never cross this boundary.
    internal static class PresetFile
    {
        internal const int Limit = 32 * 1024;

        internal static Preset Read(string path)
        {
            CheckExtension(path);
            using (var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                if (stream.Length > Limit) throw new InvalidDataException("Предел размера файла — 32 КБ.");
                using (var reader = new BinaryReader(stream))
                    return Parse(reader.ReadBytes(Limit + 1));
            }
        }

        internal static void Write(string path, Preset preset)
        {
            CheckExtension(path);
            byte[] bytes = Serialize(preset);
            File.WriteAllBytes(path, bytes);
        }

        static void CheckExtension(string path)
        {
            if (!String.Equals(Path.GetExtension(path), ".json", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Выбери файл с расширением .json.");
        }

        internal static byte[] Serialize(Preset preset)
        {
            var copy = Canonical(preset.Copy());
            using (var stream = new MemoryStream())
            {
                new DataContractJsonSerializer(typeof(Preset)).WriteObject(stream, copy);
                if (stream.Length > Limit) throw new InvalidDataException("Размер пресета превышает 32 КБ.");
                return stream.ToArray();
            }
        }

        static void Check(Preset p)
        {
            var error = Profiles.Validate(p);
            if (error != null) throw new InvalidDataException(error);
        }

        static Preset Canonical(Preset p)
        {
            Check(p);
            p.Extra = Profiles.Normalize(p.Extra);
            p.Exclude = Profiles.Normalize(p.Exclude);
            string apps = Profiles.NormalizeApps(p.Apps);
            string rules = Profiles.NormalizeRules(p.Rules);
            p.VoiceApps=string.IsNullOrEmpty(p.VoiceApps)?null:Profiles.NormalizeVoiceApps(p.VoiceApps);
            p.Orchestra=string.IsNullOrEmpty(p.Orchestra)?null:Profiles.NormalizeOrchestra(p.Orchestra);
            // Omit empty optional strings on export, just like the zero indices and flags.
            p.Apps = apps.Length == 0 ? null : apps;
            p.Rules = rules.Length == 0 ? null : rules;
            Check(p);
            return p;
        }

        internal static Preset Parse(byte[] bytes)
        {
            if (bytes.Length > Limit) throw new InvalidDataException("Предел размера файла — 32 КБ.");
            string json = new UTF8Encoding(false, true).GetString(bytes);
            var input = new Reader(json);
            return Canonical(input.ReadPreset());
        }

        sealed class Reader
        {
            readonly string text;
            int pos;
            internal Reader(string text)
            {
                this.text = text;
                if (text.Length != 0 && text[0] == '\uFEFF') pos++;
            }

            static InvalidDataException Invalid()
            {
                return new InvalidDataException("Нужен JSON одного пресета, экспортированного из Запрет 3.");
            }

            char Peek()
            {
                return pos < text.Length ? text[pos] : '\0';
            }

            void Skip()
            {
                while (" \t\r\n".IndexOf(Peek()) >= 0) ++pos;
            }

            void Require(char c)
            {
                Skip();
                if (Peek() != c) throw Invalid();
                ++pos;
            }

            string Quoted()
            {
                Require('"');
                var value = new StringBuilder();
                while (Peek() != '"')
                {
                    if (Peek() < ' ') throw Invalid();
                    char c = text[pos++];
                    if (c == '\\')
                    {
                        const string keys = "\"\\/bfnrt";
                        const string vals = "\"\\/\b\f\n\r\t";
                        int i = keys.IndexOf(Peek());
                        if (i >= 0) { c = vals[i]; ++pos; }
                        else if (Peek() == 'u')
                        {
                            ++pos;
                            int n = 0;
                            for (int j = 0; j < 4; ++j)
                            {
                                int d = "0123456789abcdef".IndexOf(char.ToLowerInvariant(Peek()));
                                if (d < 0) throw Invalid();
                                n = n * 16 + d;
                                ++pos;
                            }
                            c = (char)n;
                        }
                        else throw Invalid();
                    }
                    value.Append(c);
                }
                ++pos;
                var decoded = value.ToString();
                new UTF8Encoding(false, true).GetByteCount(decoded); // reject unmatched surrogate escapes
                return decoded;
            }

            bool Flag()
            {
                Skip();
                bool yes = Peek() == 't';
                foreach (char c in yes ? "true" : "false")
                {
                    if (Peek() != c) throw Invalid();
                    ++pos;
                }
                return yes;
            }

            int Index()
            {
                // Only canonical unsigned decimal integer literals (including zero).
                int first = pos;
                while (Peek() >= '0' && Peek() <= '9') ++pos;
                int number;
                if (pos == first || (pos > first + 1 && text[first] == '0') ||
                    !int.TryParse(text.Substring(first, pos - first), NumberStyles.None,
                        CultureInfo.InvariantCulture, out number)) throw Invalid();
                return number;
            }

            internal Preset ReadPreset()
            {
                var preset = new Preset("", false, false, 0);
                var seen = new HashSet<string>(StringComparer.Ordinal);
                Require('{');
                do
                {
                    if (seen.Count > 0) Require(',');
                    string key = Quoted();
                    if (!seen.Add(key)) throw Invalid();
                    Require(':');
                    Skip();
                    switch (key)
                    {
                        case "Name": preset.Name = Quoted(); break;
                        case "All": preset.All = Flag(); break;
                        case "Quic": preset.Quic = Flag(); break;
                        case "Map": preset.Map = Quoted(); break;
                        case "Extra": preset.Extra = Quoted(); break;
                        case "Exclude": preset.Exclude = Quoted(); break;
                        case "Strategy": preset.Strategy = Index(); break;
                        case "Apps": preset.Apps = Quoted(); break;
                        case "OnlyApps": preset.OnlyApps = Flag(); break;
                        case "Rules": preset.Rules = Quoted(); break;
                        case "Http": preset.Http = Index(); break;
                        case "Udp": preset.Udp = Index(); break;
                        case "Voice": preset.Voice = Index(); break;
                        case "VoiceApps": preset.VoiceApps = Quoted(); break;
                        case "Orchestra": preset.Orchestra = Quoted(); break;
                        case "Threshold": preset.Threshold = Index(); break;
                        case "Limit": preset.Limit = Index(); break;
                        default: throw Invalid();
                    }
                    Skip();
                } while (Peek() == ',');
                Require('}');
                Skip();
                if (pos != text.Length || !seen.IsSupersetOf(new[] {
                    "Name", "All", "Quic", "Strategy", "Map", "Extra", "Exclude"
                })) throw Invalid();
                return preset;
            }
        }
    }
}
