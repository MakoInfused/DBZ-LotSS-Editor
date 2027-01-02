using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor
{
    /// <summary>Opens and saves the ROM file, or the project with its patch.</summary>
    public static class RomFile
    {
        public const string Filter = "SNES ROMs|*.smc;*.sfc|All files|*.*";

        public static readonly ProjectFileKind ProjectKind = new ProjectFileKind { Extension = ".lotss", Name = "DBZ LotSS projects", RomFilter = Filter };

        /// <summary>Everything which can be opened. A patch leads to a new project with it.</summary>
        public static string OpenFilter
        {
            get
            {
                string patches = string.Join(";", PatchFormats.All.Select(f => "*" + f.Extension));
                return $"ROMs, projects and patches|*.smc;*.sfc;*{ProjectKind.Extension};{patches}|{ProjectKind.Filter}|{PatchFormats.Filter}|{Filter}";
            }
        }

        /// <summary>The ROM, or the project file when there is one.</summary>
        public static string Path { get; private set; }

        /// <summary>The open project, or null for a ROM which is edited directly.</summary>
        public static RomProject Project { get; private set; }

        public static bool IsProject(string path) => path.EndsWith(ProjectKind.Extension, StringComparison.OrdinalIgnoreCase);

        public static void Open(string path) => Open(path, File.ReadAllBytes(path), null);

        /// <summary>Opens the base ROM of a project with the changes of its patch.</summary>
        public static void Open(RomProject project) => Open(project.Path, project.Build(), project);

        private static void Open(string path, byte[] data, RomProject project)
        {
            string previous = Path;
            var previousProject = Project;
            // Opening tells the window to show the name.
            Path = path;
            Project = project;
            try { RomDocument.Current.Open(data, GameAddress.Find(data)); }
            catch
            {
                Path = previous;
                Project = previousProject;
                throw;
            }
        }

        /// <summary>True when there is an original ROM to compare with.</summary>
        public static bool HasOriginal => Project?.BaseData != null;

        /// <summary>Shows the base ROM of the project everywhere, or the changed one again. The base ROM can only be viewed.</summary>
        public static void ShowOriginal(bool isShown)
        {
            if (!isShown) RomDocument.Current.EndPreview();
            else if (HasOriginal) RomDocument.Current.BeginPreview(Project.BaseData, GameAddress.Find(Project.BaseData));
        }

        public static void Close()
        {
            Path = null;
            Project = null;
            RomDocument.Current.Close();
        }

        /// <summary>Saves and returns a message for the status bar. With a project, only the patch is written.</summary>
        public static string Save()
        {
            RomDocument.Current.EndPreview();
            NarrowTexts.Refresh();
            if (Project == null) return SaveRom(Path);
            string message = Write(Project.PatchPath, Project.CreatePatch(RomDocument.Current.Data));
            RomDocument.Current.MarkSaved();
            return message;
        }

        /// <summary>Saves the ROM as another file and goes on with that one.</summary>
        public static string SaveRom(string path)
        {
            RomDocument.Current.EndPreview();
            NarrowTexts.Refresh();
            string message = Write(path, RomDocument.Current.Data);
            Path = path;
            Project = null;
            RomDocument.Current.MarkSaved();
            return message;
        }

        /// <summary>Saves a copy of the project with a patch of its own, and goes on with the copy. The patch gets the same name.</summary>
        public static string SaveProject(string path)
        {
            RomDocument.Current.EndPreview();
            NarrowTexts.Refresh();
            var copy = Project.Clone();
            string Move(string stored, string full)
            {
                string folder = System.IO.Path.GetDirectoryName(path);
                return full == null || System.IO.Path.IsPathRooted(stored) ? stored : RomProject.ToRelative(folder, full);
            }
            copy.BaseRom = Move(copy.BaseRom, Project.BaseRomPath);
            copy.Emulator = Move(copy.Emulator, Project.EmulatorPath);
            copy.Path = path;
            copy.Patch = System.IO.Path.GetFileNameWithoutExtension(path) + System.IO.Path.GetExtension(Project.Patch);
            string message = Write(copy.PatchPath, copy.CreatePatch(RomDocument.Current.Data));
            copy.Save();
            Path = path;
            Project = copy;
            RomDocument.Current.MarkSaved();
            return message;
        }

        /// <summary>Writes the ROM with all changes to a file of its own. The project stays open.</summary>
        /// <exception cref="InvalidOperationException">The file is the base ROM.</exception>
        public static void Export(string path)
        {
            if (Project != null && string.Equals(System.IO.Path.GetFullPath(path), Project.BaseRomPath, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("This is the base ROM of the project, which is never changed. Choose another name.");
            RomDocument.Current.EndPreview();
            NarrowTexts.Refresh();
            SafeFile.Write(path, RomDocument.Current.Data);
        }

        private static string Write(string path, byte[] data)
        {
            string message = "Saved";
            if (AppSettings.Current.CreateBackups && File.Exists(path))
                message = $"Saved, backup {Backup(path, AppSettings.Current.MaximumBackups)} created";
            SafeFile.Write(path, data);
            return message;
        }

        /// <summary>Writes the files of a new project, or of one with other files. It has to be opened afterwards.</summary>
        /// <param name="changed">The ROM whose changes become the patch, or null to use the patch which is there, or an empty one.</param>
        public static void Create(RomProject project, byte[] changed)
        {
            project.LoadBase();
            project.BaseRomCrc32 = RomProject.Checksum(project.BaseData);
            if (changed != null) Write(project.PatchPath, project.CreatePatch(FitHeader(changed, project.BaseData)));
            else if (!File.Exists(project.PatchPath)) Write(project.PatchPath, project.CreatePatch(project.BaseData));
            project.Save();
        }

        /// <summary>Some copies of a ROM have 512 more bytes at the start. Without this, everything would be different.</summary>
        private static byte[] FitHeader(byte[] data, byte[] target)
        {
            int header = target.Length % 0x400, own = data.Length % 0x400;
            return header == own ? data : target.Take(header).Concat(data.Skip(own)).ToArray();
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
