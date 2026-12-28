using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;

namespace Z3
{
    internal static class TextImportTests
    {
        static void Check(bool ok, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
        {
            if (!ok) throw new Exception("Text import assertion failed on line " + line);
        }

        static void Reject<T>(Action action) where T : Exception
        {
            try { action(); }
            catch (T) { return; }
            throw new Exception("Expected rejection: " + typeof(T).Name);
        }

        [STAThread]
        static void Main()
        {
            const string service = "--hostlist=lists/youtube.txt";
            int index = Catalog.Names.Length - 1;
            string strategy = "--lua-desync=" + Catalog.TlsSetting(index);
            var scan = TextImport.Parse(Encoding.UTF8.GetBytes("\uFEFF# comment\r\n" + service + "\r\n" +
                strategy + "\n" + service + "\n" + strategy + "\n--hostlist=../lists/discord.txt\n" +
                "--hostlist-exclude=lists/discord.txt\n--hostlist=lists/discord.txt.bak\n" +
                "--lua-init=@unknown\n--hostlist=lists/unknown.txt\n" + strategy + ":extra\n"));
            Check(scan.Skipped == 6 && scan.Services.Count == 1 && scan.Strategies.Single() == index);
            var preset = scan.Create(scan.Services, index);
            Check(preset.Count == 1 && !preset.All && !preset.Quic && Catalog.HttpSetting(preset.Http) == null);
            Check(preset.Strategy == index && preset.Map[scan.Services.Single()] == 'x');
            Check(Profiles.Validate(preset) == null && !Profiles.Build(preset).Contains("@unknown"));
            Reject<ArgumentException>(() => scan.Create(new int[0], index));
            Reject<ArgumentException>(() => scan.Create(scan.Services, 0));
            Reject<ArgumentException>(() => scan.Create(new[] { -1 }, index));
            Reject<InvalidDataException>(() => TextImport.Parse(new byte[TextImport.Limit + 1]));
            Reject<InvalidDataException>(() => TextImport.Parse(new byte[] { 0xC0, 0xAF }));
            Reject<InvalidDataException>(() => TextImport.Parse(new byte[] { 0 }));
            Reject<InvalidDataException>(() => TextImport.Read(@"\\server\share\x.txt"));
            Reject<InvalidDataException>(() => TextImport.Read(@"C:\sample.txt:stream.txt"));
            Reject<InvalidDataException>(() => TextImport.Read(@"C:\sample.cmd"));

            string testFile = Path.GetFullPath("build\\" + Guid.NewGuid().ToString("N") + ".txt");
            using (var stream = new FileStream(testFile, FileMode.CreateNew, FileAccess.Write))
            {
                var bytes = Encoding.UTF8.GetBytes(service);
                stream.Write(bytes, 0, bytes.Length);
            }
            try { Check(TextImport.Read(testFile).Services.SetEquals(scan.Services)); }
            finally { File.Delete(testFile); }
            var only = TextImport.Parse(Encoding.UTF8.GetBytes(service));
            Check(only.Strategies.Count == 0 && only.Create(only.Services, 0).Strategy == 0);
            var empty = TextImport.Parse(new byte[0]);
            Reject<ArgumentException>(() => empty.Create(new int[0], 0));
            new Shell(true).TestTextPreview(scan, empty);
            Console.WriteLine("Text import and offline WPF preview passed.");
        }
    }

    internal partial class Shell
    {
        internal void TestTextPreview(TextImport scan, TextImport empty)
        {
            foreach (var element in new[] { TextImportPage(), TextImportPreview(empty), TextImportPreview(scan) })
            {
                element.Measure(new Size(530, double.PositiveInfinity));
                element.Arrange(new Rect(element.DesiredSize));
                if (element.DesiredSize.Width > 530 || element.DesiredSize.Height == 0)
                    throw new Exception("Unexpected page dimensions.");
            }
            var preview = (StackPanel)TextImportPreview(scan);
            var radio = preview.Children.OfType<WrapPanel>().First().Children.OfType<RadioButton>().Single();
            var tile = (Border)preview.Children.OfType<PColumns>().Single().Children[0];
            var service = ((StackPanel)tile.Child).Children.OfType<CheckBox>().Single();
            var save = preview.Children.OfType<WrapPanel>().Last().Children.OfType<Button>().Single();
            if (save.IsEnabled) throw new Exception("Initial selection must be empty.");
            radio.IsChecked = true;
            if (save.IsEnabled) throw new Exception("No service selected.");
            service.IsChecked = true;
            if (!save.IsEnabled) throw new Exception("Valid selection disabled.");
            service.IsChecked = false;
            if (save.IsEnabled) throw new Exception("Empty selection enabled.");
        }
    }
}
