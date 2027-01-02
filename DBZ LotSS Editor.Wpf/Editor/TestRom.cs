using System;
using System.Diagnostics;
using System.IO;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>Plays the ROM with all changes in an emulator, also with those which are not saved yet.</summary>
    public static class TestRom
    {
        /// <summary>One folder for all, so that emulators find the saved games of the last test again.</summary>
        public static string Folder { get; } = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DBZ LotSS Editor", "Test");

        /// <summary>The emulator of the project, or the one of the preferences. Null when there is none.</summary>
        public static string EmulatorPath => RomFile.Project?.EmulatorPath ?? (string.IsNullOrWhiteSpace(AppSettings.Current.Emulator) ? null : AppSettings.Current.Emulator);

        private static string Arguments => RomFile.Project?.EmulatorPath != null ? RomFile.Project.EmulatorArguments : AppSettings.Current.EmulatorArguments;

        /// <summary>
        /// A project of somebody else could start any program, so only the ones which were chosen on this computer start without a question.
        /// </summary>
        public static bool IsKnown => AppSettings.Current.KnownEmulators.Contains(Key);

        public static void Trust()
        {
            if (EmulatorPath != null && !IsKnown) AppSettings.Current.KnownEmulators.Add(Key);
        }

        private static string Key => $"{EmulatorPath?.ToUpperInvariant()} {Arguments}";

        /// <summary>What is started, for a question.</summary>
        public static string Describe() => $"{EmulatorPath} {Arguments}";

        /// <summary>Writes the ROM for the test and returns how to start it.</summary>
        public static ProcessStartInfo Create()
        {
            // The test is always with the changes.
            RomDocument.Current.EndPreview();
            NarrowTexts.Refresh();
            var rom = RomDocument.Current;
            var project = RomFile.Project;
            // The same way as for everybody else who gets the patch.
            var data = project == null ? rom.Data : PatchFormats.Find(project.Patch).Apply(project.BaseData, project.CreatePatch(rom.Data));
            Directory.CreateDirectory(Folder);
            string path = Path.Combine(Folder, $"{Path.GetFileNameWithoutExtension(RomFile.Path)} (Test){Path.GetExtension(project?.BaseRomPath ?? RomFile.Path)}");
            File.WriteAllBytes(path, data);
            return Emulator.CreateStart(EmulatorPath, Arguments, path);
        }
    }
}
