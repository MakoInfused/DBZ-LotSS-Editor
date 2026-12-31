using System;
using System.Collections.Generic;
using System.IO;
using HexTools.Core;
using HexTools.Wpf;
using Newtonsoft.Json;
using Newtonsoft.Json.Converters;

namespace DBZ_LotSS_Editor
{
    /// <summary>User settings, kept in one file for all versions of the editor.</summary>
    public sealed class AppSettings
    {
        private const int MaximumRecent = 10;
        private static readonly string FilePath = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "DBZ LotSS Editor", "settings.json");

        public static AppSettings Current { get; private set; } = new AppSettings();

        [JsonConverter(typeof(StringEnumConverter))] public AppTheme Theme { get; set; }
        [JsonConverter(typeof(StringEnumConverter))] public DataManagement DataManagement { get; set; } = DataManagement.Automatic;
        public bool ReopenLastFile { get; set; }
        public bool ReopenLastPage { get; set; } = true;
        public bool CreateBackups { get; set; }
        public int MaximumBackups { get; set; } = 5;

        /// <summary>For ROMs without a project, and for projects without an emulator.</summary>
        public string Emulator { get; set; }
        public string EmulatorArguments { get; set; } = HexTools.Core.Emulator.DefaultArguments;

        /// <summary>See <see cref="TestRom.IsKnown"/>.</summary>
        public List<string> KnownEmulators { get; set; } = new List<string>();

        public string LastPage { get; set; }
        public double WindowWidth { get; set; } = 1200;
        public double WindowHeight { get; set; } = 800;
        public bool WindowMaximized { get; set; }

        /// <summary>Categories of the navigation which are collapsed.</summary>
        public List<string> CollapsedSections { get; set; } = new List<string>();

        /// <summary>Paths of the last files, newest first.</summary>
        public List<string> RecentFiles { get; set; } = new List<string>();

        public void AddRecent(string path)
        {
            RemoveRecent(path);
            RecentFiles.Insert(0, path);
            if (RecentFiles.Count > MaximumRecent) RecentFiles.RemoveRange(MaximumRecent, RecentFiles.Count - MaximumRecent);
        }

        public void RemoveRecent(string path) => RecentFiles.RemoveAll(p => string.Equals(p, path, StringComparison.OrdinalIgnoreCase));

        public static void Load()
        {
            try
            {
                if (File.Exists(FilePath)) Current = JsonConvert.DeserializeObject<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings();
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException)
            {
                Current = new AppSettings();
            }
            if (Current.RecentFiles == null) Current.RecentFiles = new List<string>();
            if (Current.KnownEmulators == null) Current.KnownEmulators = new List<string>();
            if (Current.CollapsedSections == null) Current.CollapsedSections = new List<string>();
        }

        /// <summary>Losing the settings is not worth interrupting anybody for, so errors are ignored.</summary>
        public void Save()
        {
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                File.WriteAllText(FilePath, JsonConvert.SerializeObject(this, Formatting.Indented));
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { }
        }
    }
}
