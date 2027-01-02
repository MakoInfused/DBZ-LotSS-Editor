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
    /// What the characters can do: fight, have levels, transform. In the game a lot of it is fixed: tables have 48 rows, only 8 characters can transform, and Emi never fights.
    /// The first change of something fixed moves all tables to a bank of the expanded storage, where every character has space for everything.
    /// Without that storage there is no empty bank. Then only the routine and its short lists go to a free place, and the level tables stay in their bank. One which gets
    /// longer moves to another place of this bank, because the game finds all of them with addresses of two bytes.
    /// LevelTables.json has the addresses, a small routine, and the places of the program which have to know them. Documents/characters.md explains it.
    /// </summary>
    internal static class LevelTables
    {
        public const string FileName = "LevelTables.json", Module = "LevelTables", SingleModule = "CharacterLevels", ListName = "DataEditor.Characters";
        private const int PointerLength = 2, FallenLength = 2, SceneBattler = 0x3B, NewestVersion = 3, FirstTable = 0x100, BankMask = 0x7FFF, BankBits = ~BankMask, LargestLong = 0xFFFFFF, LargestValue = 999;

        #region Settings

        private sealed class Character
        {
            /// <summary>The level the character joins with.</summary>
            public int Start { get; set; }

            /// <summary>In the original game there is one more row behind the highest level, for the transformation.</summary>
            public bool HasTransformedRow { get; set; }

            /// <summary>How many rows the original table has space for. Null for the usual number.</summary>
            public int? Rows { get; set; }

            /// <summary>The game never lets him have a lower level.</summary>
            public int Lowest { get; set; }
            public Fighting Fights { get; set; }

            /// <summary>All rows up to the start have whole values. Otherwise they have what is added to the row before.</summary>
            public bool StartsWithTotals { get; set; }
        }

        private sealed class Patch
        {
            public string Address { get; set; }
            public string Original { get; set; }
            public string Changed { get; set; }

            /// <summary>The byte which gets the bank of the tables.</summary>
            public int? BankAt { get; set; }

            /// <summary>Only needed when the level tables are in another bank than in the original game.</summary>
            public bool IsForBank { get; set; }

            /// <summary>The version of the routine which has this one for the first time: 2 came with the lists of defeated characters, and 3 with more than one transformation.</summary>
            public int Since { get; set; }
        }

        private sealed class CharacterByte
        {
            public int Character { get; set; }
            public string Address { get; set; }
        }

        /// <summary>The only transformation which starts in a battle of the original game. Its conditions are numbers in the program.</summary>
        private sealed class OriginalTrigger
        {
            public int Character { get; set; }
            public string Group { get; set; }
            public string Level { get; set; }
            public bool AfterLoss { get; set; }
        }

        /// <summary>Places in the bank.</summary>
        private sealed class TablePlaces
        {
            public string Lengths { get; set; }
            public string BaseForms { get; set; }
            public string Transformations { get; set; }
            public string Fights { get; set; }
            public string Triggers { get; set; }

            /// <summary>Two bytes for everybody, with a bit for each character who can be defeated.</summary>
            public string Fallen { get; set; }

            /// <summary>How few HP somebody needs to have, in parts of 16. 0 for any number.</summary>
            public string Health { get; set; }

            /// <summary>The address of the list in <see cref="TransformationSteps"/>, or 0.</summary>
            public string Steps { get; set; }

            /// <summary>Who everybody is in the end. The skills and items for a transformation look there, because nothing happens anymore then.</summary>
            public string Last { get; set; }

            /// <summary>The end of the lists, which is where the routine is without a bank of its own.</summary>
            public string End { get; set; }
            public string Code { get; set; }
        }

        private sealed class RoutineSettings
        {
            public string Code { get; set; }
            public List<int> BankAt { get; set; }

            /// <summary>Addresses with two bytes, which lead to other parts of the routine.</summary>
            public List<int> NearAt { get; set; }

            /// <summary>What is changed after the tables were moved. "??" stands for any byte.</summary>
            public List<Patch> Patches { get; set; }
        }

        private sealed class Settings
        {
            public string Pointers { get; set; }
            public string FirstTable { get; set; }
            public string MaxLevels { get; set; }
            public int RowLength { get; set; }
            public int Rows { get; set; }
            public int MaximumLevel { get; set; }

            /// <summary>Tables which are too short for all characters.</summary>
            public string BaseForms { get; set; }
            public int BaseFormCount { get; set; }
            public string Transformations { get; set; }
            public int TransformationCount { get; set; }

            /// <summary>The program has the base form of this character as a number.</summary>
            public CharacterByte FixedBattler { get; set; }
            public OriginalTrigger Trigger { get; set; }
            public string Battlers { get; set; }
            public int BattlerLength { get; set; }
            public List<Character> Characters { get; set; }
            public List<Patch> Patches { get; set; }
            public TablePlaces Tables { get; set; }
            public RoutineSettings Routine { get; set; }
            public LevelStages.Settings Stages { get; set; }
        }

        private static Settings _settings;

        /// <returns>What is wrong with the file, or null.</returns>
        public static string Load(string path, byte[] builtIn)
        {
            string problem = null;
            try
            {
                if (File.Exists(path))
                {
                    _settings = Parse(File.ReadAllText(path));
                    LevelStages.Current = _settings.Stages;
                    return null;
                }
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException || ex is FormatException)
            {
                problem = $"{FileName}: {ex.Message}";
            }
            _settings = Parse(Encoding.UTF8.GetString(builtIn).TrimStart('\uFEFF'));
            LevelStages.Current = _settings.Stages;
            return problem;
        }

        private static Settings Parse(string text)
        {
            var settings = JsonConvert.DeserializeObject<Settings>(text);
            if (settings?.Characters == null || settings.Patches == null || settings.Tables == null || settings.Routine?.Patches == null || settings.Routine.BankAt == null || settings.Routine.NearAt == null || settings.Tables.End == null || settings.Tables.Fallen == null || settings.Tables.Health == null || settings.Tables.Steps == null || settings.Tables.Last == null || settings.Stages?.IsValid != true || !settings.Routine.Patches.Any(p => p.Since == NewestVersion) || settings.FixedBattler == null || settings.Trigger == null || settings.RowLength < 11 || settings.MaximumLevel < settings.Rows) throw new FormatException("The characters or the addresses are missing.");
            foreach (var patch in settings.Patches.Concat(settings.Routine.Patches))
                if (patch.Original?.Length != patch.Changed?.Length) throw new FormatException("A changed place has to be as long as the original one.");
            return settings;
        }

        private static byte[] Bytes(string hex) => Enumerable.Range(0, hex.Length / 2).Select(i => Convert.ToByte(hex.Substring(i * 2, 2), 16)).ToArray();
        private static int At(string address) => HexConvert.ToInt(address);

        #endregion

        public static int MaximumLevel => _settings.MaximumLevel;
        /// <summary>Characters of the original game. More of them have their values in <see cref="NewCharacters"/>, and start with nothing but whole values on level 1.</summary>
        public static int OriginalCount => _settings.Characters.Count;
        private static readonly Character New = new Character { Start = 1, Rows = 0, Fights = Fighting.Alone };
        private static Character Find(int character) => character >= 0 && character < _settings.Characters.Count ? _settings.Characters[character] : New;
        public static int Start(int character) => Find(character).Start;
        public static int Lowest(int character) => Math.Max(1, Find(character).Lowest);
        public static bool StartsWithTotals(int character) => Find(character).StartsWithTotals;

        /// <summary>
        /// True for a row with whole values, and not only what is added to the row before. Some have them up to the level a character joins with, others only there.
        /// Rows below the lowest level are never used, so nothing is added to them.
        /// </summary>
        public static bool IsWhole(int character, int row) => row < Lowest(character) || (StartsWithTotals(character) ? row < Start(character) : row == Start(character) - 1);

        #region Reading

        /// <summary>What a character does in battles.</summary>
        public enum Fighting
        {
            /// <summary>Is in the party, but never gets a card.</summary>
            Never,

            /// <summary>Fights, but does not stand in for others.</summary>
            Alone,
            Fully
        }

        /// <summary>Who has to be defeated before a character transforms. Only the same battle counts.</summary>
        public enum Loss
        {
            Nobody,
            Anyone,

            /// <summary>One of the characters in the list.</summary>
            Listed,

            /// <summary>Somebody who is not in the list.</summary>
            NotListed
        }

        /// <summary>When a character transforms in a battle.</summary>
        public sealed class Trigger
        {
            public int Group { get; set; }
            public int Level { get; set; }

            public Loss Loss { get; set; }

            /// <summary>A bit for every character of the list.</summary>
            public int Fallen { get; set; }

            /// <summary>The scene of Goku, which says who was defeated. So it needs somebody.</summary>
            public bool HasScene { get; set; }

            /// <summary>In every battle, and the group does not count.</summary>
            public bool IsAnywhere { get; set; }

            /// <summary>It happens with this many 16ths of the highest HP or less. 0 when the HP do not count.</summary>
            public int Health { get; set; }

            private const int NoGroup = 0xFF, SceneBit = 0x80, AnywhereBit = 0x80;

            internal static Trigger Read(int group, int level, int when, int health, int fallen) => group == NoGroup ? null : new Trigger
            {
                Group = group, Level = level & ~AnywhereBit, IsAnywhere = (level & AnywhereBit) != 0, Loss = (Loss)(when & (int)Loss.NotListed), HasScene = (when & SceneBit) != 0, Health = health, Fallen = fallen
            };

            /// <summary>Group, level, the kind of defeat, HP, and two bytes for the list.</summary>
            internal static byte[] ToBytes(Trigger trigger) => trigger == null ? new byte[] { NoGroup, 0, 0, 0, 0, 0 } : new[]
            {
                (byte)(trigger.IsAnywhere ? 0 : trigger.Group), (byte)(trigger.Level | (trigger.IsAnywhere ? AnywhereBit : 0)), (byte)((int)trigger.Loss | (trigger.HasScene && trigger.Loss != Loss.Nobody ? SceneBit : 0)),
                (byte)trigger.Health, (byte)trigger.Fallen, (byte)(trigger.Fallen >> 8)
            };
        }

        /// <summary>The data of the open ROM or of a copy which is being changed.</summary>
        private sealed class View
        {
            private const int NoGroup = 0xFF, TriggerLength = 3;
            private readonly byte[] _data;
            private readonly int _header;

            public View(byte[] data, int header)
            {
                _data = data;
                _header = header;
                Bank = FindBank(data, header, out bool isSmall);
                IsSmall = isSmall;
                IsComplete = Bank >= 0 && HasPatch(_settings.Routine.Patches[0]);
                Version = !IsComplete ? 0 : Math.Max(1, _settings.Routine.Patches.Where(p => p.Since > 0 && p.Original.Substring(0, 2) != p.Changed.Substring(0, 2) && HasPatch(p)).Select(p => p.Since).DefaultIfEmpty(1).Max());
            }

            /// <summary>The bank with the tables, or -1. Without expanded storage, this is where the bank would start: only the lists and the routine are there then.</summary>
            public int Bank { get; }

            /// <summary>The level tables are still in their original bank, and only the rest was added.</summary>
            public bool IsSmall { get; }

            /// <summary>False for the original game, and for ROMs of older versions of the editor, which only moved the levels.</summary>
            public bool IsComplete { get; }

            /// <summary>The one of the routine, or 0 without it.</summary>
            public int Version { get; }

            /// <summary>False when the routine is an older one, which does not know everything.</summary>
            public bool IsCurrent => Version == NewestVersion;

            private bool HasPatch(Patch patch) => Byte(At(patch.Address)) == Bytes(patch.Changed)[0];

            private int Byte(int address) => _header + address < _data.Length ? _data[_header + address] : 0;

            public int MaxLevel(int character) => character >= 0 && character < _settings.Characters.Count ? Byte(At(_settings.MaxLevels) + character) : NewByte(character, NewCharacters.Value.MaxLevel);

            private int NewByte(int character, NewCharacters.Value value) => NewCharacters.Find(_data, _header, character, value) is int at && at >= 0 ? Byte(at) : 0;

            /// <summary>Where the table of a character is: a place in the bank for each one of the game, and a block of its own for a new one.</summary>
            public int Table(int character) => NewCharacters.IsNew(character) ? NewCharacters.FindTable(_data, _header, character) : Bank >= 0 && !IsSmall ? Bank + Slot(character) : Target(_data, _header, character);

            /// <summary>False when something else is at the original place of a table now, or was there. A new table cannot start with the original values then.</summary>
            public bool IsIntact(int character)
            {
                const int longest = 8;
                int start = OriginalTable(_data, _header, character), size = Capacity(character) * _settings.RowLength;
                if (NewCharacters.IsNew(character) || size == 0 || StoragePlaces.IsAdded(_data, _header, start, size)) return false;
                // Whatever is taken out of the ROM again leaves FF.
                for (int i = 0, count = 0; i < size; i++)
                    if ((count = Byte(start + i) == 0xFF ? count + 1 : 0) == longest) return false;
                return true;
            }

            /// <summary>True when the table is the one of the original game. A longer one can be at the same address later, and that is one which the editor has added.</summary>
            public bool IsInPlace(int character)
            {
                if (NewCharacters.IsNew(character)) return false;
                int table = Table(character);
                return table == OriginalTable(_data, _header, character) && !(MaxLevel(character) > 0 && AddressBook.ReadTable(_data, _header) is AddressTable added && AddressBook.Has(added, SingleModule, table));
            }

            public int Length(int character)
            {
                int levels = MaxLevel(character);
                if (levels == 0) return 0;
                if (NewCharacters.IsNew(character)) return Math.Max(levels, NewByte(character, NewCharacters.Value.Rows));
                if (IsComplete) return Math.Max(levels, Byte(Bank + At(_settings.Tables.Lengths) + character));
                return Find(character).HasTransformedRow ? levels + 1 : Bank >= 0 ? levels : Math.Max(levels, Capacity(character));
            }

            /// <summary>All rows, with the ones behind the transformation which only some battlers reach.</summary>
            public int TotalLength(int character)
            {
                int length = Length(character);
                return length == 0 ? 0 : Math.Max(length, LevelStages.Read(_data, _header).Where(s => s.Character == character).Select(s => s.MaxLevel).Concat(NextSteps(character).Select(s => s.Row)).DefaultIfEmpty(0).Max());
            }

            /// <summary>The transformations after the first one.</summary>
            public List<TransformationStep> NextSteps(int character) => TransformationSteps.Read(_data, _header).Where(e => e.Character == character).Select(e => e.Step).ToList();

            /// <summary>All transformations, in the order in which they happen.</summary>
            public List<TransformationStep> Steps(int character)
            {
                int battler = Transformation(character);
                return battler < 0 ? new List<TransformationStep>() : new[] { new TransformationStep { Battler = battler, Row = MaxLevel(character) > 0 ? Length(character) : 0, Trigger = Trigger(character) } }.Concat(NextSteps(character)).ToList();
            }

            public bool HasForeignRows(int character)
            {
                if (MaxLevel(character) == 0 || NewCharacters.IsNew(character)) return false;
                int table = Table(character);
                return Enumerable.Range(0, (Lowest(character) - 1) * _settings.RowLength).Any(i => Byte(table + i) != 0);
            }

            public bool HasTransformedRow(int character) => MaxLevel(character) > 0 && (IsComplete ? Transformation(character) >= 0 : Find(character).HasTransformedRow);

            /// <summary>-1 when it cannot be changed without moving the table.</summary>
            public int BaseFormAddress(int character) => NewCharacters.IsNew(character) ? NewCharacters.Find(_data, _header, character, NewCharacters.Value.Battler) : IsComplete ? Bank + At(_settings.Tables.BaseForms) + character : character < _settings.BaseFormCount ? At(_settings.BaseForms) + character : -1;
            public int BaseForm(int character) => Byte(BaseFormAddress(character) is int at && at >= 0 ? at : At(_settings.FixedBattler.Address));

            /// <summary>False when the base form has no values of its own.</summary>
            public bool HasHealth(int character)
            {
                const int healthPlace = 2;
                int at = BattlerAddress(this, character) + healthPlace;
                return Byte(at) != 0 || Byte(at + 1) != 0;
            }

            /// <summary>-1 for nobody. The number 0 is a battler too, but the game has it for characters who cannot transform.</summary>
            public int Transformation(int character)
            {
                if (!IsComplete && character >= _settings.TransformationCount) return -1;
                int battler = Byte((IsComplete ? Bank + At(_settings.Tables.Transformations) : At(_settings.Transformations)) + character);
                return battler == 0 ? -1 : battler;
            }

            public Fighting Fights(int character) => IsComplete ? (Fighting)Math.Min((int)Fighting.Fully, Byte(Bank + At(_settings.Tables.Fights) + character)) : NewCharacters.IsNew(character) ? NewByte(character, NewCharacters.Value.StandsIn) != 0 ? Fighting.Fully : Fighting.Alone : Find(character).Fights;

            public Trigger Trigger(int character)
            {
                if (!IsComplete)
                    return character != _settings.Trigger.Character ? null : new Trigger { Group = Byte(At(_settings.Trigger.Group)), Level = Byte(At(_settings.Trigger.Level)), Loss = _settings.Trigger.AfterLoss ? Loss.Anyone : Loss.Nobody, HasScene = _settings.Trigger.AfterLoss };
                int at = Bank + At(_settings.Tables.Triggers) + character * TriggerLength;
                if (Byte(at) == NoGroup) return null;
                int when = Byte(at + 2), list = Bank + FallenPlace(character);
                if (Version >= 2) return LevelTables.Trigger.Read(Byte(at), Byte(at + 1), when, IsCurrent ? Byte(Bank + At(_settings.Tables.Health) + character) : 0, Byte(list) | Byte(list + 1) << 8);
                var trigger = new Trigger { Group = Byte(at), Level = Byte(at + 1) };
                if (when != 0)
                {
                    trigger.Loss = Loss.Anyone;
                    trigger.HasScene = character == _settings.Trigger.Character;
                }
                return trigger;
            }

            public static byte[] ToBytes(Trigger trigger) => LevelTables.Trigger.ToBytes(trigger).Take(TriggerLength).ToArray();
            public static byte[] ToList(Trigger trigger) => HexConvert.WriteNumber(trigger?.Fallen ?? 0, FallenLength, Endian.Little);
            public static int FallenPlace(int character) => At(_settings.Tables.Fallen) + character * FallenLength;
            public static int TriggerPlace(int character) => At(_settings.Tables.Triggers) + character * TriggerLength;
        }

        private static View Current => new View(RomDocument.Current.Data, RomDocument.Current.HeaderSize);
        private static T Read<T>(Func<View, T> read, T nothing) => RomDocument.Current.IsOpen ? read(Current) : nothing;

        /// <summary>The highest level which experience can reach, or 0 for characters who have the values of a battler instead of a table.</summary>
        public static int ReadLevels(int character) => Read(v => v.MaxLevel(character), 0);

        /// <summary>The rows of the table. It can have more than the highest level.</summary>
        public static int ReadLength(int character) => Read(v => v.Length(character), 0);

        /// <summary>The same with the rows for the levels which only some battlers reach. See <see cref="LevelStages"/>.</summary>
        public static int ReadTotalLength(int character) => Read(v => v.TotalLength(character), 0);
        public static List<LevelStage> ReadStages(int character) => ReadAllStages(character).Where(s => s.Battler != LevelStage.Nobody).ToList();

        /// <summary>Also the one for rows which nobody reaches.</summary>
        private static List<LevelStage> ReadAllStages(int character) => RomDocument.Current.IsOpen ? LevelStages.Read(RomDocument.Current.Data, RomDocument.Current.HeaderSize).Where(s => s.Character == character).ToList() : new List<LevelStage>();

        /// <summary>The last row which somebody needs: the highest level of all battlers, or the values of a transformation. The table cannot be shorter.</summary>
        public static int ReadNeededLength(int character) => ReadStages(character).Select(s => s.MaxLevel).Concat(ReadSteps(character).Select(s => s.Row)).Concat(new[] { ReadLevels(character) }).Max();

        /// <summary>The rows below the lowest level should be empty. Older versions of the editor took them for free space and put texts there.</summary>
        public static bool HasForeignRows(int character) => Read(v => v.HasForeignRows(character), false);

        /// <summary>False while the table is at its original place, where the texts could be used.</summary>
        public static bool IsMoved(int character) => Read(v => !v.IsInPlace(character), false);

        /// <summary>True when a table which is removed can come back with the values of the original game, because they are still in the ROM.</summary>
        public static bool CanRestore(int character) => Read(v => v.IsIntact(character), false);

        /// <summary>The only bank where the game finds level tables without expanded storage. Everything else should go somewhere else first.</summary>
        public static bool IsInBank(int address) => _settings != null && (address & BankBits) == (At(_settings.Pointers) & BankBits);

        /// <summary>
        /// The original places of the tables which are somewhere else now. Only the original values are there, which nobody needs as long as the character has a table, so the next table can be there.
        /// Nothing of this counts with expanded storage, where the tables have a bank of their own.
        /// </summary>
        public static IEnumerable<MemoryChunk> FindOldPlaces(byte[] data, int header)
        {
            if (_settings == null) yield break;
            var view = new View(data, header);
            if (view.Bank >= 0 && !view.IsSmall) yield break;
            for (int c = 0; c < _settings.Characters.Count; c++)
            {
                int size = Capacity(c) * _settings.RowLength, start = OriginalTable(data, header, c), unused = (Lowest(c) - 1) * _settings.RowLength;
                if (size == 0 || view.IsInPlace(c) && view.IsIntact(c)) continue;
                // Older versions of the editor put texts into the rows which the game never reads, and those can be in use.
                if (unused > 0 && data.Skip(header + start).Take(unused).Any(b => b != 0 && b != 0xFF)) yield return new MemoryChunk(start + unused, size - unused);
                else yield return new MemoryChunk(start, size);
            }
        }

        /// <summary>The last row has the values of the transformation.</summary>
        public static bool HasTransformedRow(int character) => Read(v => v.HasTransformedRow(character), false);
        public static int ReadTransformation(int character) => Read(v => v.Transformation(character), -1);

        /// <summary>False when the base form has no health, so somebody without levels could not fight.</summary>
        public static bool HasHealth(int character) => Read(v => v.HasHealth(character), true);
        public static Fighting ReadFighting(int character) => Read(v => v.Fights(character), Fighting.Never);

        /// <summary>All transformations of a character. Each one starts from the battler of the one before.</summary>
        public static List<TransformationStep> ReadSteps(int character) => Read(v => v.Steps(character), new List<TransformationStep>());

        /// <summary>True for the row of a transformation, which has whole values.</summary>
        public static bool IsStep(int character, int row) => Read(v => v.HasTransformedRow(character) && row == v.Length(character) - 1 || v.NextSteps(character).Any(s => s.Row == row + 1), false);

        /// <summary>False for a base form which is a number in the program, until the tables were moved.</summary>
        public static bool CanChangeBaseForm(int character) => Read(v => v.BaseFormAddress(character) >= 0, false);

        /// <summary>Where a table of <see cref="CharacterScope"/> is now.</summary>
        /// <param name="character">New ones have a table of their own. The result is right for this one then.</param>
        internal static int Locate(int original, int character)
        {
            var rom = RomDocument.Current;
            if (_settings == null || !rom.IsOpen) return original;
            var view = Current;
            if (NewCharacters.IsNew(character) && original == At(_settings.BaseForms)) return view.BaseFormAddress(character) - character;
            if (!view.IsComplete) return original;
            return original == At(_settings.BaseForms) ? view.Bank + At(_settings.Tables.BaseForms) : original == At(_settings.Transformations) ? view.Bank + At(_settings.Tables.Transformations) : original;
        }

        /// <summary>The character which the page around a control shows.</summary>
        internal static int SelectedBy(System.Windows.DependencyObject at)
        {
            while (at != null && !(at is HexTools.Wpf.RecordPage)) at = System.Windows.LogicalTreeHelper.GetParent(at) ?? (at as System.Windows.FrameworkElement)?.TemplatedParent;
            return Math.Max(0, (at as HexTools.Wpf.RecordPage)?.SelectedIndex ?? 0);
        }

        /// <summary>What is behind the highest levels of the characters of the game, for a new one. The table of the page starts with it.</summary>
        public static int ReadCountByte(int character) => RomDocument.Current is RomDocument rom && rom.CanRead(rom.HeaderSize + At(_settings.MaxLevels) + character, 1) ? rom.Data[rom.HeaderSize + At(_settings.MaxLevels) + character] : 0;

        private static int Capacity(int character) => Find(character).Rows ?? _settings.Rows;
        private static int FindBank(byte[] data, int header, out bool isSmall)
        {
            isSmall = false;
            var table = AddressBook.ReadTable(data, header);
            int address = table == null ? -1 : AddressBook.FindBlock(table, Module);
            if (address < 0) return -1;
            isSmall = table.Find(address).Length <= BankMask;
            return isSmall ? address - ListStart : address;
        }

        /// <summary>The first list. In front of it are only the addresses of the level tables.</summary>
        private static int ListStart => At(_settings.Tables.Lengths);
        private static int Slot(int character) => FirstTable + character * (_settings.MaximumLevel + 1) * _settings.RowLength;

        /// <summary>Where the table is in the original game. They follow each other there, which counts when the addresses lead to other places now.</summary>
        private static int OriginalTable(byte[] data, int header, int character)
        {
            int target = Target(data, header, character);
            return AddressBook.ReadTable(data, header) is AddressTable table && AddressBook.Has(table, SingleModule, target)
                ? At(_settings.FirstTable) + Enumerable.Range(0, character).Sum(Capacity) * _settings.RowLength : target;
        }

        private static int Target(byte[] data, int header, int character)
        {
            int pointers = At(_settings.Pointers), at = header + pointers + character * PointerLength;
            return at + 1 < data.Length ? pointers & BankBits | (data[at] | data[at + 1] << 8) & 0x7FFF : 0;
        }

        /// <summary>Lets the list of the characters follow the tables.</summary>
        public static void Attach(RomDocument rom)
        {
            var file = DefinitionCatalog.Get(ListName);
            var tables = new int[0];
            file.FindMoved = address =>
            {
                if (tables.Length == 0) return null;
                // Several entries can have the same address when they have no table.
                int character = Definitions.Characters.List.ToList().FindIndex(c => HexConvert.ToInt(c.Offset) == address);
                return character < 0 || character >= tables.Length || tables[character] < 0 || tables[character] == address ? (int?)null : tables[character];
            };
            void Update()
            {
                var view = rom.IsOpen ? Current : null;
                // Without a table of its own, a character has the values of the battler, and the address of those.
                var now = view == null || view.Bank < 0 ? new int[0] : Enumerable.Range(0, _settings.Characters.Count).Select(c => view.IsSmall && view.Length(c) == 0 ? -1 : view.Table(c)).ToArray();
                if (now.SequenceEqual(tables)) return;
                tables = now;
                file.RefreshMoved();
            }
            rom.Reset += (s, e) => Update();
            rom.Changed += (s, e) => Update();
        }

        #endregion

        #region Changing

        /// <summary>Changes the highest level and the length of the table. New levels go on like the last ones.</summary>
        /// <param name="levels">0 to remove the table and use the values of the battler.</param>
        /// <param name="rows">The length of the table with the row of the transformation. It gets as long as the highest level needs.</param>
        /// <exception cref="InvalidOperationException">There is no space, or a patch has changed the code of the game.</exception>
        /// <param name="stages">The ones of this character, when they change together with it.</param>
        public static void SetLevels(IChangeSource source, int character, int levels, int rows, IReadOnlyList<LevelStage> stages = null) => PlacePlan.Run(() =>
        {
            var work = new RomWorkspace();
            var view = new View(work.Data, work.Header);
            if (levels <= 0 || rows <= 0) levels = rows = 0;
            else
            {
                levels = Math.Max(Lowest(character), Math.Min(MaximumLevel, levels));
                int extra = Transforms(view, character) ? 1 : 0;
                rows = Math.Max(levels + extra, Math.Min(MaximumLevel + extra, rows));
            }
            if (stages == null && levels == view.MaxLevel(character) && rows == view.Length(character)) return;

            var kept = Keep(work, view, character);
            // This works in the original game too.
            if (NewCharacters.IsNew(character))
            {
                Resize(work, view, character, rows);
                NewCharacters.Set(work, character, NewCharacters.Value.MaxLevel, levels);
                WriteStages();
                Arrange(work, view, character, kept);
                work.Commit(source);
                return;
            }
            bool isInPlace = !view.IsComplete && view.Bank < 0 && view.MaxLevel(character) > 0 && levels > 0 && rows == view.Length(character) && !view.HasTransformedRow(character);
            if (!isInPlace)
            {
                view = Complete(work);
                Resize(work, view, character, rows);
            }
            work.Write(At(_settings.MaxLevels) + character, new[] { (byte)levels });
            WriteStages();
            Arrange(work, view, character, kept);
            work.Commit(source);

            void WriteStages()
            {
                if (stages != null) LevelStages.Write(work, LevelStages.Read(work.Data, work.Header).Where(s => s.Character != character).Concat(stages).ToList());
            }
        });

        /// <summary>Changes on which level the first transformation starts. Its values move to that row.</summary>
        /// <param name="highest">The level which this form can reach. It stays the same when the start moves.</param>
        public static void SetStart(IChangeSource source, int character, int level, int highest)
        {
            int battler = ReadSteps(character)[0].Battler, levels = ReadLevels(character);
            level = Math.Max(levels + 1, Math.Min(MaximumLevel + 1, level));
            var stages = ReadAllStages(character).Where(s => s.Battler != battler).ToList();
            if (highest > level) stages.Add(new LevelStage { Character = character, Battler = battler, MaxLevel = Math.Min(MaximumLevel, highest) });
            SetLevels(source, character, levels, level, stages);
        }

        /// <summary>Changes how many rows the whole table has. The levels and transformations stay, so only rows at the end which nobody reaches are added or removed.</summary>
        /// <exception cref="InvalidOperationException">There is no space, or a patch has changed the code of the game.</exception>
        public static void SetRows(IChangeSource source, int character, int rows)
        {
            int levels = ReadLevels(character), length = ReadLength(character), needed = ReadNeededLength(character);
            if (levels == 0) return;
            bool transforms = HasTransformedRow(character);
            rows = Math.Max(needed, Math.Min(MaximumLevel + (transforms ? 1 : 0), rows));
            var before = ReadAllStages(character);
            var stages = before.Where(s => s.Battler != LevelStage.Nobody).ToList();
            // The original game can have a longer table too, but a transformation is always at the end of that.
            if (!transforms) length = stages.Count == 0 ? rows : Math.Min(length, rows);
            if (rows > Math.Max(needed, length)) stages.Add(new LevelStage { Character = character, Battler = LevelStage.Nobody, MaxLevel = rows });
            bool isSame = stages.Count == before.Count && stages.All(s => before.Any(b => b.Battler == s.Battler && b.MaxLevel == s.MaxLevel));
            SetLevels(source, character, levels, length, isSame ? null : stages);
        }

        /// <summary>Changes which battlers let a character go on behind the highest level, and how far. The level table gets the rows for it.</summary>
        /// <param name="stages">For this character only.</param>
        public static void SetStages(IChangeSource source, int character, IReadOnlyList<LevelStage> stages) => PlacePlan.Run(() =>
        {
            var work = new RomWorkspace();
            var view = new View(work.Data, work.Header);
            if (stages.Count > 0 && view.MaxLevel(character) == 0) throw new InvalidOperationException("This character has no levels. Create a level table first.");
            if (stages.GroupBy(s => s.Battler).Any(g => g.Count() > 1)) throw new InvalidOperationException("This battler is in the list already.");
            if (stages.Any(s => s.MaxLevel < 1 || s.MaxLevel > MaximumLevel)) throw new InvalidOperationException($"The highest level is {MaximumLevel}.");
            if (stages.Count > 0) view = Complete(work);
            var kept = Keep(work, view, character);
            LevelStages.Write(work, LevelStages.Read(work.Data, work.Header).Where(s => s.Character != character || s.Battler == LevelStage.Nobody).Concat(stages).ToList());
            Arrange(work, view, character, kept);
            work.Commit(source);
        });

        /// <summary>A transformation after the first one, with its values.</summary>
        private sealed class NextStep
        {
            public TransformationStep Step { get; set; }

            /// <summary>Null when it has none yet.</summary>
            public Level Values { get; set; }
        }

        /// <summary>What has to stay when the rows of a level table move.</summary>
        private sealed class KeptRows
        {
            public int Total { get; set; }
            public List<NextStep> Steps { get; set; }
        }

        private static KeptRows Keep(RomWorkspace work, View view, int character) => new KeptRows
        {
            Total = view.TotalLength(character),
            Steps = view.NextSteps(character).Select(s => new NextStep { Step = s, Values = s.Row < 2 || HasFirstValues(work, view, character, s.Row) ? null : Read(work, character, s.Row - 1, view.Table(character)) }).ToList()
        };

        /// <summary>True when nobody has changed the values which the editor gave to a transformation. They are made again then, because they come from the level before.</summary>
        private static bool HasFirstValues(RomWorkspace work, View view, int character, int row)
        {
            int table = view.Table(character), first = view.HasTransformedRow(character) ? view.Length(character) : 0;
            var others = view.NextSteps(character).Select(s => s.Row).ToList();
            var total = new Level();
            for (int i = 0; i < row - 1; i++)
            {
                var level = Read(work, character, i, table);
                bool isWhole = i == 0 || IsWhole(character, i) || i + 1 == first || others.Contains(i + 1);
                level.BattlePower += isWhole ? 0 : total.BattlePower;
                level.Ki += isWhole ? 0 : total.Ki;
                total = level;
            }
            Level now = Read(work, character, row - 1, table), made = Improve(work, total.BattlePower, total.Ki, 0, total);
            return now.BattlePower == made.BattlePower && now.Health == made.Health && now.Ki == made.Ki && now.Speed == made.Speed;
        }

        /// <summary>
        /// Gives the next transformations their rows, each one right behind the levels which the character can reach before it, and fills the rows which have no values yet.
        /// The values of a transformation move together with its row.
        /// </summary>
        /// <param name="kept">From before the change.</param>
        /// <param name="steps">The new ones, or null when they stay.</param>
        private static void Arrange(RomWorkspace work, View view, int character, KeptRows kept, List<NextStep> steps = null)
        {
            steps = steps ?? kept.Steps;
            int length = view.MaxLevel(character) > 0 ? view.Length(character) : 0, row = length, last = view.Transformation(character);
            var old = kept.Steps.Select(s => s.Step.Row).Where(r => r > length && r <= kept.Total).ToList();
            var entries = new List<TransformationSteps.Entry>();
            if (steps.Count > 0)
            {
                var stages = LevelStages.Read(work.Data, work.Header).Where(s => s.Character == character).ToList();
                // A battler who is none of the transformations must not reach the row of one.
                row = Math.Max(row, stages.Where(s => s.Battler != LevelStage.Nobody && s.Battler != last && steps.All(t => t.Step.Battler != s.Battler)).Select(s => s.MaxLevel).DefaultIfEmpty(0).Max());
                foreach (var step in steps)
                {
                    row = length == 0 ? 0 : Math.Max(row, stages.FirstOrDefault(s => s.Battler == last)?.MaxLevel ?? 0) + 1;
                    if (row > MaximumLevel + 1)
                        throw new InvalidOperationException($"There is no level left for all transformations. Each one starts one level above the highest one of the form before it, and the last possible level is {MaximumLevel + 1}. Lower the highest levels of the forms before it.");
                    entries.Add(new TransformationSteps.Entry { Character = character, From = last, Step = new TransformationStep { Battler = step.Step.Battler, Row = row, Trigger = step.Step.Trigger } });
                    last = step.Step.Battler;
                }
            }
            var all = TransformationSteps.Read(work.Data, work.Header);
            if (entries.Count > 0 || all.Any(e => e.Character == character)) WriteSteps(work, view, all.Where(e => e.Character != character).Concat(entries).ToList());

            int total = view.TotalLength(character);
            if (length == 0 || total == 0) return;
            if (total > kept.Total) SetRoom(work, view, character, total);
            ClearRows(work, view, character, total, kept.Total);
            for (int i = total; i < kept.Total; i++) WriteHighByte(work, character, i, 0);
            int table = view.Table(character);
            foreach (int r in old.Where(r => r <= total)) Write(work, character, r - 1, table, new Level());
            for (int i = 0; i < steps.Count; i++) Write(work, character, entries[i].Step.Row - 1, table, steps[i].Values ?? new Level());
            FillStages(work, view, character);
        }

        /// <summary>Writes the list of the next transformations, and what the tables know about it.</summary>
        private static void WriteSteps(RomWorkspace work, View view, IReadOnlyCollection<TransformationSteps.Entry> entries)
        {
            int list = TransformationSteps.Write(work, entries);
            work.Write(view.Bank + At(_settings.Tables.Steps), HexConvert.WriteNumber(list < 0 ? 0 : GameAddress.FromOffset(list), 3, Endian.Little));
            WriteLast(work, view);
        }

        private static void WriteLast(RomWorkspace work, View view)
        {
            int count = _settings.Characters.Count + NewCharacters.ReadCount(work.Data, work.Header);
            work.Write(view.Bank + At(_settings.Tables.Last), Enumerable.Range(0, count).Select(c => (byte)(view.Steps(c).LastOrDefault()?.Battler ?? 0)).ToArray());
        }

        /// <summary>More levels stay with the transformation when it gets another battler, and are gone with it.</summary>
        /// <param name="battler">-1 when the transformation is removed.</param>
        private static void MoveStage(RomWorkspace work, int character, int before, int battler)
        {
            var stages = LevelStages.Read(work.Data, work.Header);
            var stage = stages.FirstOrDefault(s => s.Character == character && s.Battler == before);
            if (stage == null || before == battler) return;
            if (battler < 0 || stages.Any(s => s.Character == character && s.Battler == battler)) stages.Remove(stage);
            else stage.Battler = battler;
            LevelStages.Write(work, stages);
        }

        private static void CheckStep(View view, int character, int battler)
        {
            if (view.Steps(character).Any(s => s.Battler == battler)) throw new InvalidOperationException("This character has a transformation into this battler already. Every form can only be there once.");
            if (battler == view.BaseForm(character)) throw new InvalidOperationException("This is the base form of the character. A transformation has to lead to somebody else.");
        }

        /// <summary>Adds a transformation behind the last one. It starts from there.</summary>
        public static void AddStep(IChangeSource source, int character, int battler) => PlacePlan.Run(() =>
        {
            var work = new RomWorkspace();
            var view = Complete(work);
            CheckStep(view, character, battler);
            var kept = Keep(work, view, character);
            Arrange(work, view, character, kept, kept.Steps.Concat(new[] { new NextStep { Step = new TransformationStep { Battler = battler } } }).ToList());
            work.Commit(source);
        });

        /// <summary>Changes the battler or the start of a transformation after the first one.</summary>
        /// <param name="index">1 for the one after the first.</param>
        private static void ChangeStep(IChangeSource source, int character, int index, Action<RomWorkspace, View, TransformationStep> change) => PlacePlan.Run(() =>
        {
            var work = new RomWorkspace();
            var view = Complete(work);
            var kept = Keep(work, view, character);
            change(work, view, kept.Steps[index - 1].Step);
            Arrange(work, view, character, kept);
            UpdateScene(work);
            work.Commit(source);
        });

        public static void SetStepBattler(IChangeSource source, int character, int index, int battler)
        {
            if (ReadSteps(character)[index].Battler == battler) return;
            if (index == 0) SetTransformation(source, character, battler);
            else ChangeStep(source, character, index, (work, view, step) =>
            {
                CheckStep(view, character, battler);
                MoveStage(work, character, step.Battler, battler);
                step.Battler = battler;
            });
        }

        /// <param name="trigger">Null when no battle starts the transformation.</param>
        public static void SetStepTrigger(IChangeSource source, int character, int index, Trigger trigger)
        {
            if (index == 0) SetTrigger(source, character, trigger);
            else ChangeStep(source, character, index, (work, view, step) => step.Trigger = trigger);
        }

        /// <summary>Removes one transformation. The one behind it starts from the form before it then.</summary>
        public static void RemoveStep(IChangeSource source, int character, int index)
        {
            if (index == 0 && ReadSteps(character).Count == 1)
            {
                SetTransformation(source, character, -1);
                return;
            }
            PlacePlan.Run(() =>
            {
                var work = new RomWorkspace();
                var view = Complete(work);
                var kept = Keep(work, view, character);
                MoveStage(work, character, view.Steps(character)[index].Battler, -1);
                var steps = kept.Steps.Where((s, i) => i != Math.Max(0, index - 1)).ToList();
                if (index == 0)
                {
                    // The second one becomes the first one, which is in the tables.
                    var first = kept.Steps[0];
                    work.Write(view.Bank + At(_settings.Tables.Transformations) + character, new[] { (byte)first.Step.Battler });
                    WriteTrigger(work, view, character, first.Step.Trigger);
                    int length = view.MaxLevel(character) > 0 ? view.Length(character) : 0, table = view.Table(character);
                    if (length > 1) Write(work, character, length - 1, table, first.Values ?? Transformed(work, character, table, length - 1));
                }
                Arrange(work, view, character, kept, steps);
                UpdateScene(work);
                work.Commit(source);
            });
        }

        /// <summary>
        /// Gives the rows behind the last normal one or the transformation values, when they have none yet. They add to the row before, and the ones of transformations have whole values.
        /// </summary>
        private static void FillStages(RomWorkspace work, View view, int character)
        {
            int length = view.Length(character), total = view.TotalLength(character), table = view.Table(character);
            if (length == 0 || total <= length) return;
            bool transforms = view.HasTransformedRow(character);
            var steps = view.NextSteps(character).Select(s => s.Row - 1).ToList();
            var rows = Enumerable.Range(0, length).Select(i => Read(work, character, i, table)).ToList();
            var usual = transforms && length > 1 ? rows.Take(length - 1).ToList() : rows;
            var sum = transforms ? rows[length - 1] : Total(character, rows);
            long power = sum.BattlePower, most = BattlePowerOptions.Highest;
            int ki = sum.Ki, last = usual.Count - 1, experience = usual.Max(r => r.Experience);
            // The last level of the game is a large step, which should not repeat.
            int from = Math.Min(last, _settings.Rows - 2);
            int step = last > 0 ? Math.Max(1, usual[last].Experience - usual[last - 1].Experience) : 100, health = from > 0 ? Math.Max(1, usual[from].Health - usual[from - 1].Health) : 10;
            for (int i = length; i < total; i++)
            {
                var row = Read(work, character, i, table);
                bool isStep = steps.Contains(i);
                experience = Math.Min(LargestLong, experience + step);
                if (row.BattlePower == 0 && row.Experience == 0 && row.Health == 0 && row.Ki == 0 && row.Speed == 0)
                {
                    var previous = rows[i - 1];
                    row = isStep ? Improve(work, power, ki, experience, previous) : new Level
                    {
                        BattlePower = Math.Max(0, Math.Min(most - power, Math.Max(1, power / 100 * 3))), Experience = experience, Health = Math.Max(previous.Health, Math.Min(LargestValue, previous.Health + health)),
                        Ki = Math.Max(0, Math.Min(2, LargestValue - ki)), Speed = Math.Min(0xFF, previous.Speed + (i % 10 == 0 ? 1 : 0))
                    };
                    Write(work, character, i, table, row);
                }
                else experience = Math.Max(experience, row.Experience);
                power = row.BattlePower + (isStep ? 0 : power);
                ki = row.Ki + (isStep ? 0 : ki);
                rows.Add(row);
            }
        }

        private static bool Transforms(View view, int character) => view.IsComplete || view.MaxLevel(character) == 0 ? view.Transformation(character) >= 0 : view.HasTransformedRow(character);

        /// <summary>Lets a character transform, or not anymore. The table gets or loses the row for it.</summary>
        /// <param name="battler">-1 for no transformation.</param>
        public static void SetTransformation(IChangeSource source, int character, int battler) => PlacePlan.Run(() =>
        {
            var work = new RomWorkspace();
            var view = new View(work.Data, work.Header);
            int before = view.Transformation(character);
            if (battler == before || battler == 0) return;
            if (!view.IsComplete && before >= 0 && battler > 0)
            {
                // Another battler is possible in the original game.
                work.Write(At(_settings.Transformations) + character, new[] { (byte)battler });
                work.Commit(source);
                return;
            }
            view = Complete(work);
            if (battler > 0) CheckStep(view, character, battler);
            var kept = Keep(work, view, character);
            if (before >= 0) MoveStage(work, character, before, battler);
            if (battler < 0)
                foreach (var step in kept.Steps) MoveStage(work, character, step.Step.Battler, -1);
            int rows = view.Length(character);
            // The last row is for the transformation as soon as there is one, so it is added or removed while there is none.
            int place = view.Bank + At(_settings.Tables.Transformations) + character;
            if (before >= 0 && battler < 0)
            {
                work.Write(place, new byte[1]);
                if (rows > 0) Shorten(work, view, character, rows - 1);
                WriteTrigger(work, view, character, null);
            }
            else
            {
                if (before < 0 && rows > 0) AddTransformedRow(work, view, character);
                work.Write(place, new[] { (byte)battler });
            }
            Arrange(work, view, character, kept, battler < 0 ? new List<NextStep>() : null);
            WriteLast(work, view);
            UpdateScene(work);
            work.Commit(source);
        });

        public static void SetFighting(IChangeSource source, int character, Fighting fights) => PlacePlan.Run(() =>
        {
            var work = new RomWorkspace();
            NewCharacters.Set(work, character, NewCharacters.Value.StandsIn, fights == Fighting.Fully ? 1 : 0);
            var view = new View(work.Data, work.Header);
            // Only somebody who never fights needs more than that for a new character.
            if (view.IsComplete || !NewCharacters.IsNew(character) || fights == Fighting.Never)
            {
                view = Complete(work);
                work.Write(view.Bank + At(_settings.Tables.Fights) + character, new[] { (byte)fights });
            }
            work.Commit(source);
        });

        /// <param name="trigger">Null when no battle starts the transformation.</param>
        public static void SetTrigger(IChangeSource source, int character, Trigger trigger) => PlacePlan.Run(() =>
        {
            var work = new RomWorkspace();
            var view = Complete(work);
            WriteTrigger(work, view, character, trigger);
            UpdateScene(work);
            work.Commit(source);
        });

        private static void WriteTrigger(RomWorkspace work, View view, int character, Trigger trigger)
        {
            work.Write(view.Bank + View.TriggerPlace(character), View.ToBytes(trigger));
            work.Write(view.Bank + View.FallenPlace(character), View.ToList(trigger));
            work.Write(view.Bank + At(_settings.Tables.Health) + character, new[] { (byte)(trigger?.Health ?? 0) });
        }

        /// <summary>The routine for the scene is only there while somebody else than Goku has it.</summary>
        private static void UpdateScene(RomWorkspace work)
        {
            var view = new View(work.Data, work.Header);
            int count = _settings.Characters.Count + NewCharacters.ReadCount(work.Data, work.Header);
            bool isNeeded = view.IsCurrent && Enumerable.Range(0, count).Any(c => view.Steps(c).Any(s => s.Trigger?.HasScene == true && s.Battler != SceneBattler));
            var option = GameOption.TransformationScene;
            option.Write(work, isNeeded ? option.ReadData(work) : null);
        }

        private static byte[] Copy(RomWorkspace work, int address, int length)
        {
            var bytes = new byte[length];
            Buffer.BlockCopy(work.Data, work.Header + address, bytes, 0, length);
            return bytes;
        }

        private static string NameOf(int character) => Definitions.Characters.Items.ElementAtOrDefault(character)?.Name ?? $"character {character}";

        /// <summary>
        /// Without expanded storage: makes room for this many rows. The table stays where it is as long as it has enough, and goes to another place of its bank otherwise. 0 gives the place back.
        /// </summary>
        private static void SetRoom(RomWorkspace work, View view, int character, int rows, string reason = null)
        {
            if (NewCharacters.IsNew(character))
            {
                NewCharacters.SetRoom(work, character, rows == 0 ? 0 : Math.Max(rows, view.TotalLength(character)));
                return;
            }
            if (!view.IsSmall) return;
            int old = view.Table(character), size = rows * _settings.RowLength, pointer = At(_settings.Pointers) + character * PointerLength, original = OriginalTable(work.Data, work.Header, character);
            bool isInPlace = view.IsInPlace(character);
            if (rows > 0) size = Math.Max(rows, view.TotalLength(character)) * _settings.RowLength;
            int room = isInPlace ? view.IsIntact(character) ? Capacity(character) * _settings.RowLength : 0 : work.ReadTable(false)?.Find(old)?.Length ?? 0;
            void Point(int target) => work.Write(pointer, HexConvert.WriteNumber(GameAddress.FromOffset(target) & 0xFFFF, PointerLength, Endian.Little));
            if (size == 0)
            {
                if (isInPlace) return;
                work.Free(old);
                Point(original);
                return;
            }
            if (size <= room) return;
            var content = Copy(work, old, Math.Min(Math.Min(room, size), view.TotalLength(character) * _settings.RowLength));
            if (!PlacePlan.HasPlace(work, size, At(_settings.Pointers) & BankBits) && Pack(work, view, character, content, size)) return;
            if (!isInPlace) work.Free(old);
            int bank = At(_settings.Pointers) & BankBits, end = bank | BankMask;
            string problem = $"The level table of {NameOf(character)} needs {size:N0} bytes for {size / _settings.RowLength} rows. The game only finds level tables between {HexConvert.ToAddress(bank)} and {HexConvert.ToAddress(end)}, "
                + "where the list of their addresses is, and there is no free place of this size. " + ExpandedStorage.Advice(RomDocument.Current);
            int table = work.Reserve(SingleModule, AddressEntry.Unknown, size, bank, $"Level table of {NameOf(character)}", (reason ?? $"The place where it is now has no room for {size / _settings.RowLength} rows.") + $" Every row has {_settings.RowLength} bytes. It has to be in this bank, because the list of the level tables has addresses with two bytes.");
            if (table < 0) throw new InvalidOperationException(problem);
            work.Write(table, content.Concat(new byte[size - content.Length]).ToArray());
            if (content.Length > 0) ClearUnused(work, character, table);
            Point(table);
        }

        private sealed class PackedTable
        {
            public int Character, Size, Address, Bin;
            public byte[] Content;
        }

        /// <summary>
        /// Puts the level tables closer together when there is enough room for a longer one, but not in one piece. First only the ones which were moved already, and then also the ones
        /// at their original places. Nothing but the list of their addresses has to know about it.
        /// </summary>
        /// <returns>False when there is not enough room, and nothing was changed then.</returns>
        private static bool Pack(RomWorkspace work, View view, int character, byte[] content, int size)
        {
            if (ExpandedStorage.Use() == OriginalSpace.Never) return false;
            var all = Enumerable.Range(0, _settings.Characters.Count).Where(c => c != character && view.MaxLevel(c) > 0 && view.Length(c) > 0).ToList();
            var moved = all.Where(c => !view.IsInPlace(c)).ToList();
            foreach (var group in new[] { moved, all })
            {
                var before = (byte[])work.Data.Clone();
                var tables = group.Select(c => new PackedTable { Character = c, Size = view.TotalLength(c) * _settings.RowLength, Content = Copy(work, view.Table(c), view.TotalLength(c) * _settings.RowLength) }).ToList();
                tables.Add(new PackedTable { Character = character, Size = size, Content = content.Concat(new byte[size - content.Length]).ToArray() });
                var originals = tables.Where(t => Capacity(t.Character) > 0).Select(t => new MemoryChunk(OriginalTable(work.Data, work.Header, t.Character), Capacity(t.Character) * _settings.RowLength)).ToList();
                foreach (var table in tables.Where(t => view.MaxLevel(t.Character) > 0 && !view.IsInPlace(t.Character))) work.Free(view.Table(table.Character));
                var bins = StoragePlaces.FindLevelPlaces(work, At(_settings.Pointers) & BankBits, originals);
                tables = tables.OrderByDescending(t => t.Size).ToList();
                int tries = 0;
                if (!Fit(tables, 0, bins, bins.Select(b => b.Length).ToArray(), ref tries))
                {
                    Buffer.BlockCopy(before, 0, work.Data, 0, before.Length);
                    continue;
                }
                var next = bins.Select(b => b.Address).ToArray();
                foreach (var table in tables.OrderBy(t => t.Character))
                {
                    table.Address = next[table.Bin];
                    next[table.Bin] += table.Size;
                    work.KeepPlace(SingleModule, AddressEntry.Unknown, table.Address, table.Size);
                    work.Write(table.Address, table.Content);
                    work.Write(At(_settings.Pointers) + table.Character * PointerLength, HexConvert.WriteNumber(GameAddress.FromOffset(table.Address) & 0xFFFF, PointerLength, Endian.Little));
                }
                PlacePlan.KeepBank();
                return true;
            }
            return false;
        }

        /// <summary>Finds a place for every table, the largest ones first. There are only a few, so it can try everything.</summary>
        private static bool Fit(List<PackedTable> tables, int index, IReadOnlyList<MemoryChunk> bins, int[] left, ref int tries)
        {
            const int most = 200000;
            if (index == tables.Count) return true;
            if (left.Sum() < tables.Skip(index).Sum(t => t.Size)) return false;
            for (int i = 0; i < left.Length; i++)
            {
                if (left[i] < tables[index].Size || Array.IndexOf(left, left[i]) < i || ++tries > most) continue;
                left[i] -= tables[index].Size;
                tables[index].Bin = i;
                if (Fit(tables, index + 1, bins, left, ref tries)) return true;
                left[i] += tables[index].Size;
            }
            return false;
        }

        /// <summary>Gives every character the possibilities which only some have in the original game: in a bank of the expanded storage, or in a small place without it.</summary>
        private static View Complete(RomWorkspace work)
        {
            var view = new View(work.Data, work.Header);
            var rom = RomDocument.Current;
            bool isExpanded = ExpandedStorage.IsEnabled(rom), wasSmall = view.IsSmall;
            // With expanded storage there is a whole bank for the tables, so they move there.
            if (view.IsCurrent && !(wasSmall && isExpanded)) return view;
            int version = view.Version;
            bool isOld = view.IsComplete && !view.IsCurrent;

            // What the original tables say, before anything is written.
            int count = _settings.Characters.Count + NewCharacters.ReadCount(work.Data, work.Header);
            var characters = Enumerable.Range(0, count).ToList();
            var lengths = characters.Select(view.Length).ToList();
            var forms = characters.Select(c => (byte)view.BaseForm(c)).ToArray();
            var transformations = characters.Select(c => (byte)Math.Max(0, view.Transformation(c))).ToArray();
            var fights = characters.Select(c => (byte)view.Fights(c)).ToArray();
            var triggers = characters.SelectMany(c => View.ToBytes(view.Trigger(c))).ToArray();
            var fallen = characters.SelectMany(c => View.ToList(view.Trigger(c))).ToArray();
            var health = characters.Select(c => (byte)(view.Trigger(c)?.Health ?? 0)).ToArray();
            var steps = TransformationSteps.Read(work.Data, work.Header);
            var withoutRow = characters.Where(c => transformations[c] != 0 && lengths[c] > 0 && !view.HasTransformedRow(c)).ToList();

            var old = characters.Select(view.Table).ToList();
            var totals = characters.Select(view.TotalLength).ToList();

            int bank = view.Bank;
            if (!isExpanded)
            {
                if (!isOld) Check(work, _settings.Patches);
                int size = At(_settings.Tables.End) - ListStart + _settings.Routine.Code.Length / 2;
                int place = work.Reserve(Module, At(_settings.Pointers), size, -1, "Routine for the characters",
                    "In the original game it is fixed who transforms, who fights, and how many levels there are. This routine has lists for that instead, with every character. " + (isOld ? "A newer version replaces the one which is there, and needs more room." : "It is only needed once."));
                if (place < 0) throw new InvalidOperationException($"In the original game this is fixed. To change it, the editor adds a routine with {size:N0} bytes. " + ExpandedStorage.Advice(rom));
                if (isOld) work.Free(bank + ListStart);
                bank = place - ListStart;
                Install(work, _settings.Patches.Where(p => !p.IsForBank), bank, true);
            }
            else if (bank < 0 || wasSmall)
            {
                // The places which the small version has changed are its own.
                Check(work, _settings.Patches.Where(p => p.IsForBank || !wasSmall));
                int small = wasSmall ? bank + ListStart : -1;
                bank = work.ReserveBank(Module, At(_settings.Pointers));
                if (bank < 0) throw new InvalidOperationException("There is no empty bank for the tables of the characters. " + ExpandedStorage.Advice(rom));
                foreach (int c in characters.Where(c => !NewCharacters.IsNew(c)))
                {
                    work.Write(bank + c * PointerLength, HexConvert.WriteNumber(GameAddress.FromOffset(bank + Slot(c)) & 0xFFFF, PointerLength, Endian.Little));
                    if (lengths[c] > 0) work.Write(bank + Slot(c), Copy(work, old[c], (wasSmall ? totals[c] : Math.Min(lengths[c], Capacity(c))) * _settings.RowLength));
                    if (lengths[c] > 0) ClearUnused(work, c, bank + Slot(c));
                }
                if (wasSmall)
                {
                    foreach (int c in characters.Where(c => !view.IsInPlace(c) && !NewCharacters.IsNew(c)).ToList()) SetRoom(work, view, c, 0);
                    work.Free(small);
                }
                Install(work, _settings.Patches, bank, false);
            }
            bool isSmall = !isExpanded;
            Check(work, _settings.Routine.Patches.Where(p => !view.IsComplete || p.Since > version));
            var places = _settings.Tables;
            work.Write(bank + At(places.Lengths), lengths.Select(l => (byte)l).ToArray());
            work.Write(bank + At(places.BaseForms), forms);
            work.Write(bank + At(places.Transformations), transformations);
            work.Write(bank + At(places.Fights), fights);
            work.Write(bank + At(places.Triggers), triggers);
            work.Write(bank + At(places.Fallen), fallen);
            work.Write(bank + At(places.Health), health);
            WriteCode(work, bank, isSmall);
            Install(work, _settings.Routine.Patches, bank, isSmall);

            view = new View(work.Data, work.Header);
            WriteSteps(work, view, steps);
            // The game has a transformation for Gohan, but no values for it.
            foreach (int c in withoutRow) AddTransformedRow(work, view, c, $"The game has a transformation for {NameOf(c)}, but no values for it. So this table gets one more row.");
            return view;
        }

        private static int CodePlace(bool isSmall) => At(isSmall ? _settings.Tables.End : _settings.Tables.Code);

        /// <summary>Changes an address of the file, which is one in the bank of the tables, to the real one.</summary>
        /// <param name="length">2 for an address without the bank.</param>
        private static void Relocate(byte[] bytes, int at, int length, int bank, bool isSmall)
        {
            int place = (bytes[at] | bytes[at + 1] << 8) & BankMask, code = At(_settings.Tables.Code);
            HexConvert.WriteNumber(GameAddress.FromOffset(bank + (place < code ? place : place - code + CodePlace(isSmall))) & (length == 2 ? 0xFFFF : 0xFFFFFF), length, Endian.Little).CopyTo(bytes, at);
        }

        private static void WriteCode(RomWorkspace work, int bank, bool isSmall)
        {
            var code = GameTables.Retarget(work.Data, work.Header, Bytes(_settings.Routine.Code));
            foreach (int place in _settings.Routine.BankAt) Relocate(code, place - 2, 3, bank, isSmall);
            foreach (int place in _settings.Routine.NearAt) Relocate(code, place, 2, bank, isSmall);
            work.Write(bank + CodePlace(isSmall), code);
        }

        /// <summary>The values of a new character, who is like another one. Somebody whose battler has no values gets a level table.</summary>
        internal static void Create(RomWorkspace work, int character, int like)
        {
            var view = new View(work.Data, work.Header);
            NewCharacters.Set(work, character, NewCharacters.Value.Battler, view.BaseForm(like));
            NewCharacters.Set(work, character, NewCharacters.Value.StandsIn, 1);
            if (view.IsComplete)
            {
                // The code of older versions only looks at the characters of the game.
                view = Complete(work);
                foreach (string table in new[] { _settings.Tables.Lengths, _settings.Tables.Transformations }) work.Write(view.Bank + At(table) + character, new byte[1]);
                work.Write(view.Bank + At(_settings.Tables.BaseForms) + character, new[] { (byte)view.BaseForm(like) });
                work.Write(view.Bank + At(_settings.Tables.Fights) + character, new[] { (byte)Fighting.Fully });
                WriteTrigger(work, view, character, null);
                WriteLast(work, view);
            }
            if (view.HasHealth(character)) return;
            Resize(work, view, character, _settings.Rows);
            NewCharacters.Set(work, character, NewCharacters.Value.MaxLevel, _settings.Rows);
        }

        /// <summary>Removes everything of a new character.</summary>
        internal static void Clear(RomWorkspace work, int character)
        {
            var view = new View(work.Data, work.Header);
            for (int i = 0; i < view.TotalLength(character); i++) WriteHighByte(work, character, i, 0);
            RemoveStages(work, character);
            NewCharacters.SetRoom(work, character, 0);
            foreach (var value in new[] { NewCharacters.Value.Battler, NewCharacters.Value.MaxLevel, NewCharacters.Value.Rows }) NewCharacters.Set(work, character, value, 0);
            if (!view.IsComplete) return;
            view = Complete(work);
            foreach (string table in new[] { _settings.Tables.Lengths, _settings.Tables.Transformations, _settings.Tables.BaseForms, _settings.Tables.Fights }) work.Write(view.Bank + At(table) + character, new byte[1]);
            WriteTrigger(work, view, character, null);
            // The number can belong to somebody else later.
            foreach (int c in Enumerable.Range(0, character))
                if (view.Trigger(c) is Trigger trigger && (trigger.Fallen >> character & 1) != 0)
                {
                    trigger.Fallen &= ~(1 << character);
                    WriteTrigger(work, view, c, trigger);
                }
            var steps = TransformationSteps.Read(work.Data, work.Header).Where(e => e.Character != character).ToList();
            foreach (var step in steps.Where(e => e.Step.Trigger != null)) step.Step.Trigger.Fallen &= ~(1 << character);
            WriteSteps(work, view, steps);
            UpdateScene(work);
        }

        /// <summary>What may be in the rows below the lowest level does not belong to the character.</summary>
        private static void ClearUnused(RomWorkspace work, int character, int table) => work.Write(table, new byte[(Lowest(character) - 1) * _settings.RowLength]);

        private static void Check(RomWorkspace work, IEnumerable<Patch> patches)
        {
            foreach (var patch in patches)
                for (int i = 0; i < patch.Original.Length; i += 2)
                {
                    string expected = patch.Original.Substring(i, 2);
                    if (expected == "??" || work.Data[work.Header + At(patch.Address) + i / 2] == Convert.ToByte(expected, 16)) continue;
                    throw new InvalidOperationException($"The code for the characters is not the one of the original game, probably because of a patch (at {patch.Address}). So this cannot be changed.");
                }
        }

        private static void Install(RomWorkspace work, IEnumerable<Patch> patches, int bank, bool isSmall)
        {
            foreach (var patch in patches)
            {
                var bytes = Bytes(patch.Changed);
                if (patch.BankAt is int place)
                {
                    if (patch.IsForBank) bytes[place] = (byte)(GameAddress.FromOffset(bank) >> 16);
                    else Relocate(bytes, place - 2, 3, bank, isSmall);
                }
                work.Write(At(patch.Address), bytes);
            }
        }

        private static void SetLength(RomWorkspace work, View view, int character, int rows)
        {
            NewCharacters.Set(work, character, NewCharacters.Value.Rows, rows);
            if (view.IsComplete) work.Write(view.Bank + At(_settings.Tables.Lengths) + character, new[] { (byte)rows });
        }

        /// <summary>Changes the number of rows. The one of the transformation stays the last one.</summary>
        private static void Resize(RomWorkspace work, View view, int character, int rows)
        {
            int length = _settings.RowLength, before = view.Length(character);
            if (rows == before) return;
            if (rows == 0)
            {
                GiveValues(work, view, character);
                Shorten(work, view, character, 0);
                return;
            }
            if (rows > before) SetRoom(work, view, character, rows);
            int table = view.Table(character);
            bool transforms = view.Transformation(character) >= 0;
            int levels = transforms ? rows - 1 : rows, levelsBefore = Math.Max(0, transforms ? before - 1 : before);
            var last = transforms && before > 0 ? Read(work, character, levelsBefore, table) : null;
            if (before == 0)
            {
                if (!Restore(work, character, table, levels, transforms, ref last)) Create(work, view, character, table, levels);
            }
            else if (levels > levelsBefore) Continue(work, character, table, levelsBefore, levels);
            else
            {
                ClearRows(work, view, character, levels, before);
                for (int i = levels; i < before; i++) WriteHighByte(work, character, i, 0);
            }
            if (transforms) Write(work, character, levels, table, last ?? Transformed(work, character, table, levels));
            SetLength(work, view, character, rows);
            if (rows < before && NewCharacters.IsNew(character)) SetRoom(work, view, character, rows);
        }

        private static int BattlerAddress(View view, int character) => At(_settings.Battlers) + view.BaseForm(character) * _settings.BattlerLength;

        /// <summary>The battlers of most characters have no values, because the game always takes them from the table. Without the table they need some.</summary>
        private static void GiveValues(RomWorkspace work, View view, int character)
        {
            const int levelPlace = 1, healthPlace = 2, powerPlace = 4, kiPlace = 7, speedPlace = 10;
            int battler = BattlerAddress(view, character), start = Math.Min(Start(character), view.Length(character));
            if (view.HasHealth(character) || start == 0) return;
            var row = Read(work, character, start - 1, view.Table(character));
            work.Write(battler + levelPlace, new[] { (byte)start });
            work.Write(battler + healthPlace, HexConvert.WriteNumber(row.Health, 2, Endian.Little));
            work.Write(battler + powerPlace, HexConvert.WriteNumber(Math.Min(LargestLong, row.BattlePower), 3, Endian.Little));
            work.Write(battler + kiPlace, HexConvert.WriteNumber(row.Ki, 2, Endian.Little));
            work.Write(battler + speedPlace, new[] { (byte)row.Speed });
        }

        /// <summary>Who had a table in the original game gets it back, because it is still there.</summary>
        private static bool Restore(RomWorkspace work, int character, int table, int levels, bool transforms, ref Level last)
        {
            int length = _settings.RowLength, original = OriginalTable(work.Data, work.Header, character);
            bool hasRow = Find(character).HasTransformedRow;
            int rows = Capacity(character) - (hasRow ? 1 : 0);
            if (rows <= 0 || !new View(work.Data, work.Header).IsIntact(character)) return false;
            if (table != original)
            {
                work.Write(table, Copy(work, original, Math.Min(rows, levels) * length));
                ClearUnused(work, character, table);
            }
            if (levels > rows) Continue(work, character, table, rows, levels);
            if (transforms && hasRow) last = Read(work, original + rows * length);
            return true;
        }

        /// <summary>At the original place the rows stay, because they are what the character gets back later.</summary>
        private static void ClearRows(RomWorkspace work, View view, int character, int from, int to)
        {
            if (to > from && !view.IsInPlace(character)) work.Write(view.Table(character) + from * _settings.RowLength, new byte[(to - from) * _settings.RowLength]);
        }

        private static void Shorten(RomWorkspace work, View view, int character, int rows)
        {
            // Without the table there are no more levels at all.
            int end = rows == 0 ? view.TotalLength(character) : view.Length(character);
            ClearRows(work, view, character, rows, end);
            for (int i = rows; i < end; i++) WriteHighByte(work, character, i, 0);
            if (rows == 0) RemoveStages(work, character);
            SetLength(work, view, character, rows);
            SetRoom(work, view, character, rows);
        }

        private static void RemoveStages(RomWorkspace work, int character) => LevelStages.Write(work, LevelStages.Read(work.Data, work.Header).Where(s => s.Character != character).ToList());

        private static void AddTransformedRow(RomWorkspace work, View view, int character, string reason = null)
        {
            int levels = view.Length(character);
            SetRoom(work, view, character, levels + 1, reason);
            int table = view.Table(character);
            Write(work, character, levels, table, Transformed(work, character, table, levels));
            SetLength(work, view, character, levels + 1);
        }

        #endregion

        #region Rows

        private sealed class Level
        {
            public long BattlePower;
            public int Experience, Health, Ki, Speed;

            public byte[] ToBytes(int length)
            {
                var bytes = new List<byte>();
                bytes.AddRange(HexConvert.WriteNumber(BattlePower & LargestLong, 3, Endian.Little));
                bytes.AddRange(HexConvert.WriteNumber(Math.Min(LargestLong, Experience), 3, Endian.Little));
                bytes.AddRange(HexConvert.WriteNumber(Health, 2, Endian.Little));
                bytes.AddRange(HexConvert.WriteNumber(Ki, 2, Endian.Little));
                bytes.Add((byte)Speed);
                return bytes.Concat(new byte[length - bytes.Count]).ToArray();
            }
        }

        /// <summary>With the option for a higher limit, the battle power has a fourth byte in another place, see <see cref="BattlePowerOptions"/>.</summary>
        private static Level Read(RomWorkspace work, int character, int row, int table)
        {
            var level = Read(work, table + row * _settings.RowLength);
            int high = BattlePowerOptions.FindLevelByte(work.Data, work.Header, character, row);
            if (high >= 0) level.BattlePower |= (long)work.Data[work.Header + high] << 24;
            return level;
        }

        private static void Write(RomWorkspace work, int character, int row, int table, Level level)
        {
            level.BattlePower = Math.Min(BattlePowerOptions.HighestLevel(work.Data, work.Header), level.BattlePower);
            work.Write(table + row * _settings.RowLength, level.ToBytes(_settings.RowLength));
            WriteHighByte(work, character, row, (byte)(level.BattlePower >> 24));
        }

        private static void WriteHighByte(RomWorkspace work, int character, int row, byte value)
        {
            int high = BattlePowerOptions.FindLevelByte(work.Data, work.Header, character, row);
            if (high >= 0) work.Write(high, new[] { value });
        }

        /// <summary>For the time without a fourth byte: levels which add more than fits into three bytes add as much as possible.</summary>
        public static void LimitPower(RomWorkspace work)
        {
            var view = new View(work.Data, work.Header);
            for (int c = 0; c < _settings.Characters.Count + NewCharacters.ReadCount(work.Data, work.Header); c++)
            {
                int table = view.Table(c);
                for (int i = 0; i < view.TotalLength(c); i++)
                    if (Read(work, c, i, table).BattlePower > LargestLong) work.Write(table + i * _settings.RowLength, HexConvert.WriteNumber(LargestLong, 3, Endian.Little));
            }
        }

        private static Level Read(RomWorkspace work, int address)
        {
            int Number(int at, int count) => (int)HexConvert.ReadNumber(Copy(work, address + at, count), Endian.Little);
            return new Level { BattlePower = Number(0, 3), Experience = Number(3, 3), Health = Number(6, 2), Ki = Number(8, 2), Speed = Number(10, 1) };
        }

        /// <summary>The battle power and KI at the last of these rows.</summary>
        private static Level Total(int character, IReadOnlyList<Level> rows)
        {
            var total = new Level();
            for (int i = 0; i < rows.Count; i++)
            {
                bool isWhole = i == 0 || IsWhole(character, i);
                total.BattlePower = rows[i].BattlePower + (isWhole ? 0 : total.BattlePower);
                total.Ki = rows[i].Ki + (isWhole ? 0 : total.Ki);
            }
            return total;
        }

        /// <summary>Adds levels behind the last one. The user can change them, this is only a sensible start.</summary>
        private static void Continue(RomWorkspace work, int character, int table, int before, int levels)
        {
            int length = _settings.RowLength;
            var rows = Enumerable.Range(0, before).Select(i => Read(work, character, i, table)).ToList();
            var total = Total(character, rows);
            long power = total.BattlePower, most = BattlePowerOptions.Highest;
            int ki = total.Ki;
            for (int i = before; i < levels; i++)
            {
                var last = rows[i - 1];
                // The last level of the game is a large step, which should not repeat.
                int from = Math.Max(1, Math.Min(i - 1, _settings.Rows - 2));
                int experience = i >= 2 ? Math.Max(1, last.Experience - rows[i - 2].Experience) : last.Experience, health = i >= 2 ? Math.Max(1, rows[from].Health - rows[from - 1].Health) : 10;
                var row = new Level
                {
                    BattlePower = Math.Max(0, Math.Min(most - power, Math.Max(1, power / 100 * 3))),
                    // Nothing says how it goes on when there is only the first level.
                    Experience = before == 1 ? i * i * 100 : last.Experience + experience,
                    Health = Math.Max(last.Health, Math.Min(LargestValue, last.Health + health)),
                    Ki = Math.Max(0, Math.Min(2, LargestValue - ki)),
                    Speed = Math.Min(0xFF, last.Speed + (i % 10 == 0 ? 1 : 0))
                };
                power += row.BattlePower;
                ki += row.Ki;
                rows.Add(row);
                Write(work, character, i, table, row);
            }
        }

        /// <summary>
        /// The battlers of the main characters have no values. So the levels are the original ones of the character with the same battler, or of the first one.
        /// </summary>
        private static void CopyLevels(RomWorkspace work, View view, int character, int table, int levels)
        {
            int length = _settings.RowLength, form = view.BaseForm(character);
            var others = Enumerable.Range(0, _settings.Characters.Count).ToList();
            var models = others.Where(c => Capacity(c) == _settings.Rows && view.IsIntact(c)).ToList();
            int model = models.FindIndex(c => c != character && view.BaseForm(c) == form) is int same && same >= 0 ? models[same] : models.DefaultIfEmpty(-1).First(), source, count;
            if (model >= 0)
            {
                source = OriginalTable(work.Data, work.Header, model);
                count = Math.Min(levels, _settings.Rows - (Find(model).HasTransformedRow ? 1 : 0));
            }
            else
            {
                // No original table is left, so the one which somebody has now is the best start.
                model = others.Where(c => c != character && view.MaxLevel(c) > 0).OrderByDescending(view.MaxLevel).DefaultIfEmpty(-1).First();
                if (model < 0)
                {
                    Write(work, character, 0, table, new Level { BattlePower = 200, Health = 80, Ki = 12, Speed = 1 });
                    Continue(work, character, table, 1, levels);
                    return;
                }
                source = view.Table(model);
                count = Math.Min(levels, view.MaxLevel(model));
            }
            long power = 0;
            int ki = 0, lowest = Lowest(model);
            for (int i = 0; i < count; i++)
            {
                var row = i < lowest - 1 && Lowest(character) < lowest ? Reduce(Read(work, source + (lowest - 1) * length), i + 1, lowest) : Read(work, source + i * length);
                // Both characters can have whole values in different rows.
                bool isTotal = IsWhole(model, i);
                long newPower = isTotal ? row.BattlePower : power + row.BattlePower;
                int newKi = isTotal ? row.Ki : ki + row.Ki;
                bool isWhole = i == 0 || IsWhole(character, i);
                row.BattlePower = isWhole ? newPower : Math.Max(0, newPower - power);
                row.Ki = isWhole ? newKi : Math.Max(0, newKi - ki);
                power = newPower;
                ki = newKi;
                Write(work, character, i, table, row);
            }
            Continue(work, character, table, count, levels);
        }

        /// <summary>Values for a level which the model never has, from its lowest one. Also only a start.</summary>
        private static Level Reduce(Level lowest, int level, int count) => new Level
        {
            BattlePower = Math.Max(1, lowest.BattlePower * level * level / count / count), Experience = lowest.Experience * (level - 1) / (count - 1) * (level - 1) / (count - 1), Health = Math.Max(1, lowest.Health * level / count),
            Ki = Math.Max(1, lowest.Ki * level / count), Speed = Math.Max(1, lowest.Speed * level / count)
        };

        /// <summary>Whole values for a transformation, clearly better than the last level. Only a start as well.</summary>
        private static Level Transformed(RomWorkspace work, int character, int table, int levels)
        {
            int length = _settings.RowLength;
            var rows = Enumerable.Range(0, levels).Select(i => Read(work, character, i, table)).ToList();
            var last = rows[levels - 1];
            var total = Total(character, rows);
            return Improve(work, total.BattlePower, total.Ki, last.Experience, last);
        }

        private static Level Improve(RomWorkspace work, long power, int ki, int experience, Level last) => new Level
        {
            BattlePower = Math.Min(BattlePowerOptions.HighestLevel(work.Data, work.Header), Math.Min(BattlePowerOptions.Highest, power * 2)), Experience = experience, Health = Math.Min(LargestValue, last.Health * 5 / 4),
            Ki = Math.Min(LargestValue, ki * 5 / 4), Speed = Math.Min(0xFF, last.Speed + 1)
        };

        /// <summary>Makes a table from the values of the battler which the character had until now.</summary>
        private static void Create(RomWorkspace work, View view, int character, int table, int levels)
        {
            // Somebody of the game whose original levels are gone is better off with the ones of somebody else than with the few values of his battler.
            if (!view.HasHealth(character) || Capacity(character) == _settings.Rows)
            {
                CopyLevels(work, view, character, table, levels);
                return;
            }
            int length = _settings.RowLength, battler = BattlerAddress(view, character);
            int Number(int at, int count) => (int)HexConvert.ReadNumber(Copy(work, battler + at, count), Endian.Little);
            int start = Math.Min(levels, Start(character)), power = Number(4, 3), health = Number(2, 2), ki = Number(7, 2), speed = Number(10, 1);
            for (int i = 1; i <= start; i++)
                Write(work, character, i - 1, table, new Level
                {
                    // Up to the start the rows have whole values.
                    BattlePower = Math.Max(1, (long)power * i * i / start / start), Experience = (i - 1) * (i - 1) * 100, Health = Math.Max(1, health * i / start),
                    Ki = Math.Max(1, ki * i / start), Speed = Math.Max(1, speed * i / start)
                });
            Continue(work, character, table, start, levels);
        }

        #endregion
    }

    /// <summary>A scope for a table with a byte for each character, which can be in the expanded storage.</summary>
    public sealed class CharacterScope : HexTools.Wpf.HexScope
    {
        protected override int FindOffset() => LevelTables.Locate(Offset, LevelTables.SelectedBy(this));
    }
}
