using System;
using System.IO;
using System.Text;
using HexTools.Core;
using Newtonsoft.Json;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// A routine which some commands and settings need, because the game cannot do what they do. It is only in the ROM while one of these is used.
    /// Each has a JSON file with its code and with the places of the program which call it. See Documents/scripts.md.
    /// </summary>
    internal sealed class CommandRoutine
    {
        /// <summary>Allies who only stay for one battle. The original game only has Vegeta, and looks for his number in several places.</summary>
        public static readonly CommandRoutine Guests = new CommandRoutine("Guests", "The original game only knows Vegeta as a guest");

        /// <summary>More commands for the scripts of the skills.</summary>
        public static readonly CommandRoutine Skills = new CommandRoutine("SkillCommands", "The original game does not have this command");

        /// <summary>Items which can turn into another one. Its data has two bytes for every item, see <see cref="ItemSwaps"/>.</summary>
        public static readonly CommandRoutine Swaps = new CommandRoutine("ItemSwaps", "In the original game, only Launch can turn into another item");

        /// <summary>Effects which can be added to any skill. Its data has some bytes for every skill, see <see cref="SkillBoost"/>.</summary>
        public static readonly CommandRoutine Boosts = new CommandRoutine("SkillBoosts", "In the original game, every effect belongs to a certain skill");
        public static readonly CommandRoutine[] All = { Guests, Skills, Swaps, Boosts };

        private readonly string _what;

        private CommandRoutine(string module, string what)
        {
            Module = module;
            _what = what;
        }

        public string Module { get; }
        public string FileName => Module + ".json";
        public RoutineBlock Routine { get; private set; }

        private sealed class Settings
        {
            public RoutineBlock Routine { get; set; }
        }

        /// <returns>What is wrong with the file, or null.</returns>
        public string Load(string path, byte[] builtIn)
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

        private void Read(string text)
        {
            var settings = JsonConvert.DeserializeObject<Settings>(text);
            if (settings?.Routine?.IsValid != true) throw new FormatException("The routine is missing or damaged.");
            Routine = settings.Routine;
        }

        /// <returns>Where its data starts, or -1 when it is not in the ROM.</returns>
        public int Find(RomWorkspace work) => RoutineBlock.Find(work.Data, work.Header, Module);
        public int Install(RomWorkspace work) => Routine.Install(work, Module, _what);
        public void Uninstall(RomWorkspace work) => Routine.Uninstall(work, Module);

        /// <summary>Replaces the routine of an older version of the editor with the current one. Its data stays.</summary>
        /// <exception cref="InvalidOperationException">There is no space for the routine.</exception>
        public void Update(RomWorkspace work)
        {
            int block = Find(work);
            if (block < 0 || Routine.IsCurrent(work.Data, work.Header, block)) return;
            var data = new byte[Routine.DataLength];
            Buffer.BlockCopy(work.Data, work.Header + block, data, 0, data.Length);
            Uninstall(work);
            work.Write(Install(work), data);
        }

        /// <summary>Adds the routine or removes it, when that is not done yet.</summary>
        /// <exception cref="InvalidOperationException">There is no space for the routine, or the program was changed there.</exception>
        public void Set(IChangeSource source, bool isNeeded) => PlacePlan.Run(() =>
        {
            var work = new RomWorkspace();
            if (!isNeeded && Find(work) < 0) return;
            // The commands which use it are always the current ones.
            if (Find(work) >= 0 && isNeeded) Update(work);
            else if (isNeeded) Install(work);
            else Uninstall(work);
            work.Commit(source);
        });
    }
}
