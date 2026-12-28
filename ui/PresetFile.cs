using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.Serialization.Json;
using System.Text;

namespace Z3
{
    // One flat object, seven required fields. No dynamic types or arbitrary command strings.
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
            Check(preset);
            var copy = preset.Copy();
            copy.Extra = Profiles.Normalize(copy.Extra);
            copy.Exclude = Profiles.Normalize(copy.Exclude);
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

        internal static Preset Parse(byte[] bytes)
        {
            if (bytes.Length > Limit) throw new InvalidDataException("Предел размера файла — 32 КБ.");
            string json = new UTF8Encoding(false, true).GetString(bytes);
            var input = new Reader(json);
            var result = input.ReadPreset();
            Check(result);
            result.Extra = Profiles.Normalize(result.Extra);
            result.Exclude = Profiles.Normalize(result.Exclude);
            Check(result);
            return result;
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

            internal Preset ReadPreset()
            {
                var preset = new Preset("", false, false, 0);
                var seen = new HashSet<string>(StringComparer.Ordinal);
                Require('{');
                for (int field = 0; field < 7; field++)
                {
                    if (field > 0) Require(',');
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
                        case "Strategy":
                            if (Peek() < '0' || Peek() > '9') throw Invalid();
                            preset.Strategy = text[pos++] - '0';
                            break;
                        default: throw Invalid();
                    }
                }
                Require('}');
                Skip();
                if (pos != text.Length) throw Invalid();
                return preset;
            }
        }
    }
}
