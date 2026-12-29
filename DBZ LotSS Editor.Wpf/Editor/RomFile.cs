using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>Opens and saves the ROM file.</summary>
    public static class RomFile
    {
        public const string Filter = "SNES ROMs|*.smc;*.sfc|All files|*.*";

        public static string Path { get; private set; }

        public static void Open(string path)
        {
            var data = File.ReadAllBytes(path);
            string previous = Path;
            // Opening tells the window to show the name.
            Path = path;
            try { RomDocument.Current.Open(data); }
            catch
            {
                Path = previous;
                throw;
            }
        }

        public static void Close()
        {
            Path = null;
            RomDocument.Current.Close();
        }

        /// <summary>Saves and returns a message for the status bar.</summary>
        public static string Save(string path)
        {
            string message = "Saved";
            if (AppSettings.Current.CreateBackups && File.Exists(path))
                message = $"Saved, backup {Backup(path, AppSettings.Current.MaximumBackups)} created";

            // Written next to the target first, so that a full disk cannot leave half a ROM behind.
            string temporary = path + ".saving";
            File.WriteAllBytes(temporary, RomDocument.Current.Data);
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);

            Path = path;
            RomDocument.Current.MarkSaved();
            return message;
        }

        /// <summary>Copies the file to name_01.smc.bak and so on. The oldest copy is replaced when there are enough.</summary>
        private static int Backup(string path, int maximum)
        {
            string folder = System.IO.Path.GetDirectoryName(path), name = System.IO.Path.GetFileNameWithoutExtension(path);
            var pattern = new Regex("^" + Regex.Escape(name) + @"_(\d{2})\..*bak$", RegexOptions.IgnoreCase);
            var backups = Directory.GetFiles(folder)
                .Select(file => new { file, match = pattern.Match(System.IO.Path.GetFileName(file)) })
                .Where(b => b.match.Success)
                .Select(b => new { b.file, number = int.Parse(b.match.Groups[1].Value) })
                .Where(b => b.number >= 1 && b.number <= maximum)
                .ToList();

            int free = Enumerable.Range(1, maximum).FirstOrDefault(n => backups.All(b => b.number != n));
            int number = free > 0 ? free : backups.OrderBy(b => File.GetLastWriteTimeUtc(b.file)).First().number;
            string target = System.IO.Path.Combine(folder, $"{name}_{number:00}{System.IO.Path.GetExtension(path)}.bak");
            File.Copy(path, target, true);
            // Copying keeps the old date, but the age of the backup is what counts.
            File.SetLastWriteTimeUtc(target, DateTime.UtcNow);
            return number;
        }
    }
}
