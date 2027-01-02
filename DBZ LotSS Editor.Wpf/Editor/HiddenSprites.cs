using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using HexTools.Core;
using Newtonsoft.Json;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// Battlers without a sprite in battle. The original game has no such option: only one kind of battle, the gravity training, never draws the enemy.
    /// HiddenSprites.json has a small routine which looks into a list of the battlers, and the places where the game calls it. Both are added
    /// to the expanded storage with the first change. See Documents/battler-forms.md.
    /// </summary>
    internal static class HiddenSprites
    {
        public const string FileName = "HiddenSprites.json", Module = "HiddenSprites";

        private sealed class Settings
        {
            /// <summary>Battlers which are only used in the gravity training.</summary>
            public List<string> HiddenInGame { get; set; }

            /// <summary>The data in front of it is the list: a byte for every battler.</summary>
            public RoutineBlock Routine { get; set; }
        }

        private static Settings _settings;
        private static HashSet<int> _hiddenInGame;

        /// <returns>What is wrong with the file, or null.</returns>
        public static string Load(string path, byte[] builtIn)
        {
            string problem = null;
            try
            {
                if (File.Exists(path))
                {
                    Read(File.ReadAllText(path));
                    return null;
                }
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException || ex is FormatException)
            {
                problem = $"{FileName}: {ex.Message}";
            }
            Read(Encoding.UTF8.GetString(builtIn).TrimStart('\uFEFF'));
            return problem;
        }

        private static void Read(string text)
        {
            var settings = JsonConvert.DeserializeObject<Settings>(text);
            if (settings?.HiddenInGame == null || settings.Routine?.IsValid != true) throw new FormatException("The routine is missing or damaged.");
            _hiddenInGame = new HashSet<int>(settings.HiddenInGame.Select(HexConvert.ToInt));
            _settings = settings;
        }

        /// <summary>The game never draws this battler as an enemy in the gravity training, whatever is chosen here.</summary>
        public static bool IsForTraining(int battler) => _hiddenInGame.Contains(battler);

        /// <summary>True when the battler has no sprite in battle.</summary>
        public static bool IsHidden(int battler)
        {
            var rom = RomDocument.Current;
            if (!rom.IsOpen || battler < 0 || battler >= _settings.Routine.DataLength) return false;
            int block = RoutineBlock.Find(rom.Data, rom.HeaderSize, Module);
            return block < 0 ? IsForTraining(battler) : rom.Data[rom.HeaderSize + block + battler] != 0;
        }

        /// <exception cref="InvalidOperationException">There is no space for the routine, or the program was changed there.</exception>
        public static void Set(IChangeSource source, int battler, bool isHidden) => PlacePlan.Run(() =>
        {
            if (battler < 0 || battler >= _settings.Routine.DataLength || IsHidden(battler) == isHidden) return;
            var work = new RomWorkspace();
            int block = RoutineBlock.Find(work.Data, work.Header, Module);
            if (block < 0)
            {
                block = _settings.Routine.Install(work, Module, "The original game has no option for this");
                work.Write(block, Enumerable.Range(0, _settings.Routine.DataLength).Select(b => (byte)(IsForTraining(b) ? 1 : 0)).ToArray());
            }
            work.Write(block + battler, new[] { (byte)(isHidden ? 1 : 0) });
            work.Commit(source);
        });
    }
}
