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
    /// What has to change together with the sprite of a battler, from BattlerForms.json. The game has more tables for every battler:
    /// how it is drawn on the overview of a battle, and a byte for its kind, which also says whether it is a great ape.
    /// In one place the great apes are a fixed list of numbers in the program. That is replaced by a look into the table.
    /// See Documents/battler-forms.md.
    /// </summary>
    internal static class BattlerForms
    {
        public const string FileName = "BattlerForms.json";
        private const int ApeBit = 0x80, VegetaKind = 0x0F, SpriteStride = 4, SpriteByte = 3;

        private sealed class Table
        {
            public string Offset { get; set; }
            public int Length { get; set; }
            public string Name { get; set; }
        }

        private sealed class Form
        {
            public string Sprite { get; set; }

            /// <summary>For a battler which was a great ape before, or becomes one.</summary>
            public string Kind { get; set; }

            /// <summary>One for each table.</summary>
            public List<string> Values { get; set; }
        }

        private sealed class Settings
        {
            public string SpriteTable { get; set; }
            public string Kinds { get; set; }
            public string ApeCheck { get; set; }
            public List<string> ApeCheckBattlers { get; set; }
            public List<Table> Tables { get; set; }
            public List<Form> Sprites { get; set; }
            public List<string> OriginalKinds { get; set; }
        }

        private static Settings _file;

        /// <param name="builtIn">Used when the file is missing or damaged.</param>
        /// <returns>What is wrong with the file, or null.</returns>
        public static string Load(string path, byte[] builtIn)
        {
            string problem = null;
            try
            {
                if (File.Exists(path))
                {
                    _file = Parse(File.ReadAllText(path));
                    return null;
                }
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException || ex is FormatException)
            {
                problem = $"{FileName}: {ex.Message}";
            }
            _file = Parse(Encoding.UTF8.GetString(builtIn).TrimStart('\uFEFF'));
            return problem;
        }

        private static Settings Parse(string text)
        {
            var file = JsonConvert.DeserializeObject<Settings>(text);
            if (file?.Tables == null || file.Sprites == null || file.OriginalKinds == null || file.ApeCheckBattlers == null || file.Sprites.Any(s => s.Values?.Count != file.Tables.Count))
                throw new FormatException("Every sprite needs one value for each table.");
            // Reports wrong numbers now and not when they are needed.
            foreach (string number in file.Tables.Select(t => t.Offset).Concat(file.Sprites.SelectMany(s => s.Values.Concat(new[] { s.Sprite, s.Kind })))
                .Concat(file.OriginalKinds).Concat(file.ApeCheckBattlers).Concat(new[] { file.SpriteTable, file.Kinds, file.ApeCheck })) HexConvert.ToInt(number);
            return file;
        }

        private static int Count => Math.Max(_file.OriginalKinds.Count, DefinitionCatalog.Find("Battlers").Items.Count);
        private static int At(string address) => GameTables.Locate("", HexConvert.ToInt(address));
        private static int Kinds => At(_file.Kinds);

        /// <summary>Where the program finds out who is a great ape on the overview.</summary>
        public static MemoryChunk Check => new MemoryChunk(HexConvert.ToInt(_file.ApeCheck), OriginalCheck.Length);

        /// <summary>A new battler can only be a great ape when the program does not go by the numbers of the original ones.</summary>
        public static void AllowNewApes(RomWorkspace work)
        {
            var check = Check;
            if (work.Data.Skip(work.Header + check.Address).Take(check.Length).SequenceEqual(OriginalCheck)) work.Write(check.Address, GameTables.Retarget(work.Data, work.Header, CreateCheck()));
        }
        private static Form Find(int number) => BattlerPoses.Original(number) is int sprite ? FindOriginal(sprite) : null;
        private static Form FindOriginal(int sprite) => _file.Sprites.FirstOrDefault(s => HexConvert.ToInt(s.Sprite) == sprite);
        private static bool IsApe(string kind) => (HexConvert.ToInt(kind) & ApeBit) != 0;

        private static byte[] Entry(RomDocument rom, int battler) => rom.Read(rom.HeaderSize + At(_file.SpriteTable) + battler * SpriteStride, SpriteStride);

        /// <summary>True when the game treats this battler as a great ape, whatever sprite it has.</summary>
        public static bool IsApe(RomDocument rom, int battler) => battler >= 0 && battler < Count && (rom.Read(rom.HeaderSize + Kinds + battler, 1)[0] & ApeBit) != 0;

        /// <summary>True for every form of Vegeta except the great ape.</summary>
        public static bool IsVegeta(RomDocument rom, int battler) => battler >= 0 && battler < Count && rom.Read(rom.HeaderSize + Kinds + battler, 1)[0] == VegetaKind;

        /// <summary>True when everything belongs to the sprite of this battler. Also when nothing is known about the sprite.</summary>
        public static bool IsComplete(RomDocument rom, int battler)
        {
            if (battler < 0 || battler >= Count) return true;
            var entry = Entry(rom, battler);
            // Some entries are only for items and have no colors.
            if (entry.Take(SpriteByte).All(b => b == 0)) return true;
            return !IsBlocked(rom, battler, entry[SpriteByte]) && Changes(rom, battler, entry[SpriteByte]).All(c => rom.Read(c.Key, c.Value.Length).SequenceEqual(c.Value));
        }

        /// <summary>True when the battler cannot be made into a great ape, or back, because another change to the game is where that is decided.</summary>
        public static bool IsBlocked(RomDocument rom, int battler, int sprite) =>
            Find(sprite) is Form form && battler >= 0 && battler < Count && IsApe(form.Kind) != IsApe(rom, battler) && Changes(rom, battler, sprite).Count == 0;

        /// <summary>The bytes for a battler with this sprite, with their file offsets.</summary>
        public static List<KeyValuePair<int, byte[]>> Changes(RomDocument rom, int battler, int sprite)
        {
            var changes = new List<KeyValuePair<int, byte[]>>();
            var form = Find(sprite);
            if (form == null || battler < 0 || battler >= Count) return changes;
            void Add(int address, byte[] bytes) => changes.Add(new KeyValuePair<int, byte[]>(rom.HeaderSize + address, bytes));

            bool isApe = IsApe(form.Kind);
            if (isApe != IsApe(rom, battler) || isApe)
            {
                var code = CreateCheck();
                int check = HexConvert.ToInt(_file.ApeCheck);
                var current = rom.Read(rom.HeaderSize + check, OriginalCheck.Length);
                bool isReplaced = current.Take(code.Length).SequenceEqual(code);
                var fixedApes = _file.ApeCheckBattlers.Select(HexConvert.ToInt).ToList();
                if (!isReplaced && fixedApes.Contains(battler) != isApe)
                {
                    // Another change to the game is there. A battler which is only half of a great ape would be worse than none.
                    if (!current.SequenceEqual(OriginalCheck)) return changes;
                    Add(check, code);
                }
                // A new battler has no kind of its own, because the program does not know its number.
                string own = battler < _file.OriginalKinds.Count ? _file.OriginalKinds[battler] : form.Kind;
                Add(Kinds + battler, new[] { (byte)HexConvert.ToInt(isApe || IsApe(own) ? form.Kind : own) });
            }
            for (int i = 0; i < _file.Tables.Count; i++)
                Add(At(_file.Tables[i].Offset) + battler * _file.Tables[i].Length, HexConvert.WriteNumber(HexConvert.ToInt(form.Values[i]), _file.Tables[i].Length, Endian.Little));
            return changes;
        }

        /// <summary>The groups in which a battler is together with others. The game cannot draw those next to a great ape.</summary>
        public static List<int> FindGroupsWithOthers(RomDocument rom, int battler)
        {
            var places = Enumerable.Range(1, 5).Select(i => GameLayout.Get("Groups.Battler" + i)).ToList();
            var groups = DefinitionCatalog.Find("Groups").Items.Count;
            return Enumerable.Range(0, groups).Where(g =>
            {
                var members = places.Select(p => (int)rom.Read(rom.HeaderSize + p + g * places.Count, 1)[0]).Where(b => b != 0xFF).ToList();
                return members.Count > 1 && members.Contains(battler);
            }).ToList();
        }

        #region Code

        // CMP #number, BEQ to the end: for each of the battlers. Then CLC, RTL, SEC, RTL.
        private static byte[] OriginalCheck
        {
            get
            {
                var battlers = _file.ApeCheckBattlers.Select(HexConvert.ToInt).ToList();
                return battlers.SelectMany((b, i) => new byte[] { 0xC9, (byte)b, 0xF0, (byte)((battlers.Count - 1 - i) * 4 + 2) }).Concat(new byte[] { 0x18, 0x6B, 0x38, 0x6B }).ToArray();
            }
        }

        /// <summary>Has the number of a battler in A, and sets the carry flag for a great ape. Everything else stays as it was. It is shorter than the original.</summary>
        private static byte[] CreateCheck()
        {
            var kinds = HexConvert.WriteNumber(GameAddress.FromOffset(Kinds), 3, Endian.Little);
            return new byte[]
            {
                0x48,                   // PHA
                0xDA,                   // PHX
                0xC2, 0x20,             // REP #$20
                0x29, 0x7F, 0x00,       // AND #$007F
                0xAA,                   // TAX
                0xE2, 0x20,             // SEP #$20
                0xBF, kinds[0], kinds[1], kinds[2], // LDA kinds,X
                0x0A,                   // ASL A
                0xFA,                   // PLX
                0x68,                   // PLA
                0x6B                    // RTL
            };
        }

        #endregion
    }
}
