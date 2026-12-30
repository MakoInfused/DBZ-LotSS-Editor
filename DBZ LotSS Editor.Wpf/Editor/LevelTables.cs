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
    /// LevelTables.json has the addresses, a small routine, and the places of the program which have to know them. Documents/characters.md explains it.
    /// </summary>
    internal static class LevelTables
    {
        public const string FileName = "LevelTables.json", Module = "LevelTables", ListName = "DataEditor.Characters";
        private const int PointerLength = 2, FirstTable = 0x100, BankBits = ~0x7FFF, LargestLong = 0xFFFFFF, LargestValue = 999;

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
            public string Code { get; set; }
        }

        private sealed class RoutineSettings
        {
            public string Code { get; set; }
            public List<int> BankAt { get; set; }

            /// <summary>What is changed after the tables were moved. "??" stands for any byte.</summary>
            public List<Patch> Patches { get; set; }
        }

        private sealed class Settings
        {
            public string Pointers { get; set; }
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
                    return null;
                }
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException || ex is FormatException)
            {
                problem = $"{FileName}: {ex.Message}";
            }
            _settings = Parse(Encoding.UTF8.GetString(builtIn).TrimStart('\uFEFF'));
            return problem;
        }

        private static Settings Parse(string text)
        {
            var settings = JsonConvert.DeserializeObject<Settings>(text);
            if (settings?.Characters == null || settings.Patches == null || settings.Tables == null || settings.Routine?.Patches == null || settings.Routine.BankAt == null || settings.FixedBattler == null || settings.Trigger == null || settings.RowLength < 11 || settings.MaximumLevel < settings.Rows) throw new FormatException("The characters or the addresses are missing.");
            foreach (var patch in settings.Patches.Concat(settings.Routine.Patches))
                if (patch.Original?.Length != patch.Changed?.Length) throw new FormatException("A changed place has to be as long as the original one.");
            return settings;
        }

        private static byte[] Bytes(string hex) => Enumerable.Range(0, hex.Length / 2).Select(i => Convert.ToByte(hex.Substring(i * 2, 2), 16)).ToArray();
        private static int At(string address) => HexConvert.ToInt(address);

        #endregion

        public static int MaximumLevel => _settings.MaximumLevel;
        private static Character Find(int character) => character >= 0 && character < _settings.Characters.Count ? _settings.Characters[character] : new Character { Start = 1 };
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

        /// <summary>When a character transforms in a battle.</summary>
        public sealed class Trigger
        {
            public int Group { get; set; }
            public int Level { get; set; }

            /// <summary>Only when somebody of the party was defeated before.</summary>
            public bool AfterLoss { get; set; }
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
                Bank = FindBank(data, header);
                IsComplete = Bank >= 0 && Byte(At(_settings.Routine.Patches[0].Address)) == Bytes(_settings.Routine.Patches[0].Changed)[0];
            }

            /// <summary>The bank with the tables, or -1.</summary>
            public int Bank { get; }

            /// <summary>False for the original game, and for ROMs of older versions of the editor, which only moved the levels.</summary>
            public bool IsComplete { get; }

            private int Byte(int address) => _header + address < _data.Length ? _data[_header + address] : 0;

            public int MaxLevel(int character) => character >= 0 && character < _settings.Characters.Count ? Byte(At(_settings.MaxLevels) + character) : 0;

            public int Length(int character)
            {
                int levels = MaxLevel(character);
                if (levels == 0) return 0;
                if (IsComplete) return Math.Max(levels, Byte(Bank + At(_settings.Tables.Lengths) + character));
                return Find(character).HasTransformedRow ? levels + 1 : Bank >= 0 ? levels : Math.Max(levels, Capacity(character));
            }

            public bool HasForeignRows(int character)
            {
                if (MaxLevel(character) == 0) return false;
                int table = Bank >= 0 ? Bank + Slot(character) : OriginalTable(_data, _header, character);
                return Enumerable.Range(0, (Lowest(character) - 1) * _settings.RowLength).Any(i => Byte(table + i) != 0);
            }

            public bool HasTransformedRow(int character) => MaxLevel(character) > 0 && (IsComplete ? Transformation(character) >= 0 : Find(character).HasTransformedRow);

            /// <summary>-1 when it cannot be changed without moving the table.</summary>
            public int BaseFormAddress(int character) => IsComplete ? Bank + At(_settings.Tables.BaseForms) + character : character < _settings.BaseFormCount ? At(_settings.BaseForms) + character : -1;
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

            public Fighting Fights(int character) => IsComplete ? (Fighting)Math.Min((int)Fighting.Fully, Byte(Bank + At(_settings.Tables.Fights) + character)) : Find(character).Fights;

            public Trigger Trigger(int character)
            {
                if (!IsComplete)
                    return character != _settings.Trigger.Character ? null : new Trigger { Group = Byte(At(_settings.Trigger.Group)), Level = Byte(At(_settings.Trigger.Level)), AfterLoss = _settings.Trigger.AfterLoss };
                int at = Bank + At(_settings.Tables.Triggers) + character * TriggerLength;
                return Byte(at) == NoGroup ? null : new Trigger { Group = Byte(at), Level = Byte(at + 1), AfterLoss = Byte(at + 2) != 0 };
            }

            public static byte[] ToBytes(Trigger trigger) => trigger == null ? new byte[] { NoGroup, 0, 0 } : new[] { (byte)trigger.Group, (byte)trigger.Level, (byte)(trigger.AfterLoss ? 1 : 0) };
            public static int TriggerPlace(int character) => At(_settings.Tables.Triggers) + character * TriggerLength;
        }

        private static View Current => new View(RomDocument.Current.Data, RomDocument.Current.HeaderSize);
        private static T Read<T>(Func<View, T> read, T nothing) => RomDocument.Current.IsOpen ? read(Current) : nothing;

        /// <summary>The highest level which experience can reach, or 0 for characters who have the values of a battler instead of a table.</summary>
        public static int ReadLevels(int character) => Read(v => v.MaxLevel(character), 0);

        /// <summary>The rows of the table. It can have more than the highest level.</summary>
        public static int ReadLength(int character) => Read(v => v.Length(character), 0);

        /// <summary>The rows below the lowest level should be empty. Older versions of the editor took them for free space and put texts there.</summary>
        public static bool HasForeignRows(int character) => Read(v => v.HasForeignRows(character), false);

        /// <summary>False while the table is at its original place, where the texts could be used.</summary>
        public static bool IsMoved => Read(v => v.Bank >= 0, false);

        /// <summary>The last row has the values of the transformation.</summary>
        public static bool HasTransformedRow(int character) => Read(v => v.HasTransformedRow(character), false);
        public static int ReadTransformation(int character) => Read(v => v.Transformation(character), -1);

        /// <summary>False when the base form has no health, so somebody without levels could not fight.</summary>
        public static bool HasHealth(int character) => Read(v => v.HasHealth(character), true);
        public static Fighting ReadFighting(int character) => Read(v => v.Fights(character), Fighting.Never);
        public static Trigger ReadTrigger(int character) => Read(v => v.Trigger(character), null);

        /// <summary>False for a base form which is a number in the program, until the tables were moved.</summary>
        public static bool CanChangeBaseForm(int character) => Read(v => v.BaseFormAddress(character) >= 0, false);

        /// <summary>Where a table of <see cref="CharacterScope"/> is now.</summary>
        internal static int Locate(int original)
        {
            var rom = RomDocument.Current;
            if (_settings == null || !rom.IsOpen) return original;
            var view = Current;
            if (!view.IsComplete) return original;
            return original == At(_settings.BaseForms) ? view.Bank + At(_settings.Tables.BaseForms) : original == At(_settings.Transformations) ? view.Bank + At(_settings.Tables.Transformations) : original;
        }

        private static int Capacity(int character) => Find(character).Rows ?? _settings.Rows;
        private static int FindBank(byte[] data, int header) => AddressBook.ReadTable(data, header) is AddressTable table ? AddressBook.FindBlock(table, Module) : -1;
        private static int Slot(int character) => FirstTable + character * (_settings.MaximumLevel + 1) * _settings.RowLength;

        private static int OriginalTable(byte[] data, int header, int character)
        {
            int pointers = At(_settings.Pointers), at = header + pointers + character * PointerLength;
            return at + 1 < data.Length ? pointers & BankBits | (data[at] | data[at + 1] << 8) & 0x7FFF : 0;
        }

        /// <summary>Lets the list of the characters follow the tables.</summary>
        public static void Attach(RomDocument rom)
        {
            var file = DefinitionCatalog.Get(ListName);
            int bank = -1;
            file.FindMoved = address =>
            {
                if (bank < 0) return null;
                // Several entries can have the same address when they have no table.
                int character = Definitions.Characters.List.ToList().FindIndex(c => HexConvert.ToInt(c.Offset) == address);
                return character < 0 || character >= _settings.Characters.Count ? (int?)null : bank + Slot(character);
            };
            void Update()
            {
                int now = rom.IsOpen ? FindBank(rom.Data, rom.HeaderSize) : -1;
                if (now == bank) return;
                bank = now;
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
        public static void SetLevels(IChangeSource source, int character, int levels, int rows)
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
            if (levels == view.MaxLevel(character) && rows == view.Length(character)) return;

            // This works in the original game too.
            bool isInPlace = !view.IsComplete && view.Bank < 0 && view.MaxLevel(character) > 0 && levels > 0 && rows == view.Length(character) && !view.HasTransformedRow(character);
            if (!isInPlace)
            {
                view = Complete(work);
                Resize(work, view, character, rows);
            }
            work.Write(At(_settings.MaxLevels) + character, new[] { (byte)levels });
            work.Commit(source);
        }

        private static bool Transforms(View view, int character) => view.IsComplete || view.MaxLevel(character) == 0 ? view.Transformation(character) >= 0 : view.HasTransformedRow(character);

        /// <summary>Lets a character transform, or not anymore. The table gets or loses the row for it.</summary>
        /// <param name="battler">-1 for no transformation.</param>
        public static void SetTransformation(IChangeSource source, int character, int battler)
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
            int rows = view.Length(character);
            // The last row is for the transformation as soon as there is one, so it is added or removed while there is none.
            int place = view.Bank + At(_settings.Tables.Transformations) + character;
            if (before >= 0 && battler < 0)
            {
                work.Write(place, new byte[1]);
                if (rows > 0) Shorten(work, view, character, rows - 1);
                work.Write(view.Bank + View.TriggerPlace(character), View.ToBytes(null));
            }
            else
            {
                if (before < 0 && rows > 0) AddTransformedRow(work, view, character);
                work.Write(place, new[] { (byte)battler });
            }
            work.Commit(source);
        }

        public static void SetFighting(IChangeSource source, int character, Fighting fights)
        {
            var work = new RomWorkspace();
            var view = Complete(work);
            work.Write(view.Bank + At(_settings.Tables.Fights) + character, new[] { (byte)fights });
            work.Commit(source);
        }

        /// <param name="trigger">Null when no battle starts the transformation.</param>
        public static void SetTrigger(IChangeSource source, int character, Trigger trigger)
        {
            var work = new RomWorkspace();
            var view = Complete(work);
            work.Write(view.Bank + View.TriggerPlace(character), View.ToBytes(trigger));
            work.Commit(source);
        }

        private static byte[] Copy(RomWorkspace work, int address, int length)
        {
            var bytes = new byte[length];
            Buffer.BlockCopy(work.Data, work.Header + address, bytes, 0, length);
            return bytes;
        }

        /// <summary>Moves everything to the expanded storage, unless it is there already.</summary>
        private static View Complete(RomWorkspace work)
        {
            var view = new View(work.Data, work.Header);
            if (view.IsComplete) return view;
            var rom = RomDocument.Current;
            if (!ExpandedStorage.IsEnabled(rom)) throw new InvalidOperationException("In the original game this is fixed. To change it, the tables of the characters have to move to the expanded storage. " + ExpandedStorage.Advice(rom));

            // What the original tables say, before anything is written.
            int count = _settings.Characters.Count;
            var characters = Enumerable.Range(0, count).ToList();
            var lengths = characters.Select(view.Length).ToList();
            var forms = characters.Select(c => (byte)view.BaseForm(c)).ToArray();
            var transformations = characters.Select(c => (byte)Math.Max(0, view.Transformation(c))).ToArray();
            var fights = characters.Select(c => (byte)view.Fights(c)).ToArray();
            var triggers = characters.SelectMany(c => View.ToBytes(view.Trigger(c))).ToArray();
            var withoutRow = characters.Where(c => transformations[c] != 0 && lengths[c] > 0 && !view.HasTransformedRow(c)).ToList();

            int bank = view.Bank;
            if (bank < 0)
            {
                Check(work, _settings.Patches);
                bank = work.ReserveBank(Module, At(_settings.Pointers));
                if (bank < 0) throw new InvalidOperationException("There is no empty bank for the tables of the characters. " + ExpandedStorage.Advice(rom));
                foreach (int c in characters)
                {
                    work.Write(bank + c * PointerLength, HexConvert.WriteNumber(HexConvert.PcToSnes(bank + Slot(c)) & 0xFFFF, PointerLength, Endian.Little));
                    if (lengths[c] > 0) work.Write(bank + Slot(c), Copy(work, OriginalTable(work.Data, work.Header, c), Math.Min(lengths[c], Capacity(c)) * _settings.RowLength));
                    if (lengths[c] > 0) ClearUnused(work, c, bank + Slot(c));
                }
                Install(work, _settings.Patches, bank);
            }
            Check(work, _settings.Routine.Patches);
            var places = _settings.Tables;
            work.Write(bank + At(places.Lengths), lengths.Select(l => (byte)l).ToArray());
            work.Write(bank + At(places.BaseForms), forms);
            work.Write(bank + At(places.Transformations), transformations);
            work.Write(bank + At(places.Fights), fights);
            work.Write(bank + At(places.Triggers), triggers);
            var code = Bytes(_settings.Routine.Code);
            foreach (int place in _settings.Routine.BankAt) code[place] = (byte)(HexConvert.PcToSnes(bank) >> 16);
            work.Write(bank + At(places.Code), code);
            Install(work, _settings.Routine.Patches, bank);

            view = new View(work.Data, work.Header);
            // The game has a transformation for Gohan, but no values for it.
            foreach (int c in withoutRow) AddTransformedRow(work, view, c);
            return view;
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

        private static void Install(RomWorkspace work, IEnumerable<Patch> patches, int bank)
        {
            foreach (var patch in patches)
            {
                var bytes = Bytes(patch.Changed);
                if (patch.BankAt is int place) bytes[place] = (byte)(HexConvert.PcToSnes(bank) >> 16);
                work.Write(At(patch.Address), bytes);
            }
        }

        private static void SetLength(RomWorkspace work, View view, int character, int rows) => work.Write(view.Bank + At(_settings.Tables.Lengths) + character, new[] { (byte)rows });

        /// <summary>Changes the number of rows. The one of the transformation stays the last one.</summary>
        private static void Resize(RomWorkspace work, View view, int character, int rows)
        {
            int length = _settings.RowLength, before = view.Length(character), table = view.Bank + Slot(character);
            if (rows == before) return;
            if (rows == 0)
            {
                GiveValues(work, view, character);
                Shorten(work, view, character, 0);
                return;
            }
            bool transforms = view.Transformation(character) >= 0;
            int levels = transforms ? rows - 1 : rows, levelsBefore = Math.Max(0, transforms ? before - 1 : before);
            var last = transforms && before > 0 ? Copy(work, table + levelsBefore * length, length) : null;
            if (before == 0)
            {
                if (!Restore(work, character, table, levels, transforms, ref last)) Create(work, view, character, table, levels);
            }
            else if (levels > levelsBefore) Continue(work, character, table, levelsBefore, levels);
            else work.Write(table + levels * length, new byte[(before - levels) * length]);
            if (transforms) work.Write(table + levels * length, last ?? Transformed(work, character, table, levels).ToBytes(length));
            SetLength(work, view, character, rows);
        }

        private static int BattlerAddress(View view, int character) => At(_settings.Battlers) + view.BaseForm(character) * _settings.BattlerLength;

        /// <summary>The battlers of most characters have no values, because the game always takes them from the table. Without the table they need some.</summary>
        private static void GiveValues(RomWorkspace work, View view, int character)
        {
            const int levelPlace = 1, healthPlace = 2, powerPlace = 4, kiPlace = 7, speedPlace = 10;
            int battler = BattlerAddress(view, character), start = Math.Min(Start(character), view.Length(character));
            if (view.HasHealth(character) || start == 0) return;
            var row = Read(work, view.Bank + Slot(character) + (start - 1) * _settings.RowLength);
            work.Write(battler + levelPlace, new[] { (byte)start });
            work.Write(battler + healthPlace, HexConvert.WriteNumber(row.Health, 2, Endian.Little));
            work.Write(battler + powerPlace, HexConvert.WriteNumber(row.BattlePower, 3, Endian.Little));
            work.Write(battler + kiPlace, HexConvert.WriteNumber(row.Ki, 2, Endian.Little));
            work.Write(battler + speedPlace, new[] { (byte)row.Speed });
        }

        /// <summary>Who had a table in the original game gets it back, because it is still there.</summary>
        private static bool Restore(RomWorkspace work, int character, int table, int levels, bool transforms, ref byte[] last)
        {
            int length = _settings.RowLength, original = OriginalTable(work.Data, work.Header, character);
            bool hasRow = Find(character).HasTransformedRow;
            int rows = Capacity(character) - (hasRow ? 1 : 0);
            if (rows <= 0) return false;
            work.Write(table, Copy(work, original, Math.Min(rows, levels) * length));
            ClearUnused(work, character, table);
            if (levels > rows) Continue(work, character, table, rows, levels);
            if (transforms && hasRow) last = Copy(work, original + rows * length, length);
            return true;
        }

        private static void Shorten(RomWorkspace work, View view, int character, int rows)
        {
            work.Write(view.Bank + Slot(character) + rows * _settings.RowLength, new byte[Math.Max(0, view.Length(character) - rows) * _settings.RowLength]);
            SetLength(work, view, character, rows);
        }

        private static void AddTransformedRow(RomWorkspace work, View view, int character)
        {
            int levels = view.Length(character), table = view.Bank + Slot(character);
            work.Write(table + levels * _settings.RowLength, Transformed(work, character, table, levels).ToBytes(_settings.RowLength));
            SetLength(work, view, character, levels + 1);
        }

        #endregion

        #region Rows

        private sealed class Level
        {
            public int BattlePower, Experience, Health, Ki, Speed;

            public byte[] ToBytes(int length)
            {
                var bytes = new List<byte>();
                bytes.AddRange(HexConvert.WriteNumber(Math.Min(LargestLong, BattlePower), 3, Endian.Little));
                bytes.AddRange(HexConvert.WriteNumber(Math.Min(LargestLong, Experience), 3, Endian.Little));
                bytes.AddRange(HexConvert.WriteNumber(Health, 2, Endian.Little));
                bytes.AddRange(HexConvert.WriteNumber(Ki, 2, Endian.Little));
                bytes.Add((byte)Speed);
                return bytes.Concat(new byte[length - bytes.Count]).ToArray();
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
            var rows = Enumerable.Range(0, before).Select(i => Read(work, table + i * length)).ToList();
            var total = Total(character, rows);
            int power = total.BattlePower, ki = total.Ki;
            for (int i = before; i < levels; i++)
            {
                var last = rows[i - 1];
                // The last level of the game is a large step, which should not repeat.
                int from = Math.Max(1, Math.Min(i - 1, _settings.Rows - 2));
                int experience = i >= 2 ? Math.Max(1, last.Experience - rows[i - 2].Experience) : last.Experience, health = i >= 2 ? Math.Max(1, rows[from].Health - rows[from - 1].Health) : 10;
                var row = new Level
                {
                    BattlePower = Math.Max(0, Math.Min(LargestLong - power, Math.Max(1, power / 100 * 3))),
                    Experience = last.Experience + experience,
                    Health = Math.Max(last.Health, Math.Min(LargestValue, last.Health + health)),
                    Ki = Math.Max(0, Math.Min(2, LargestValue - ki)),
                    Speed = Math.Min(0xFF, last.Speed + (i % 10 == 0 ? 1 : 0))
                };
                power += row.BattlePower;
                ki += row.Ki;
                rows.Add(row);
                work.Write(table + i * length, row.ToBytes(length));
            }
        }

        /// <summary>
        /// The battlers of the main characters have no values. So the levels are the original ones of the character with the same battler, or of the first one.
        /// </summary>
        private static void CopyLevels(RomWorkspace work, View view, int character, int table, int levels)
        {
            int length = _settings.RowLength, form = view.BaseForm(character);
            int model = Math.Max(0, Enumerable.Range(0, _settings.Characters.Count).ToList().FindIndex(c => c != character && Capacity(c) == _settings.Rows && view.BaseForm(c) == form));
            int source = OriginalTable(work.Data, work.Header, model), count = Math.Min(levels, _settings.Rows - (Find(model).HasTransformedRow ? 1 : 0));
            int power = 0, ki = 0;
            for (int i = 0; i < count; i++)
            {
                var row = Read(work, source + i * length);
                // Both characters can have whole values in different rows.
                bool isTotal = IsWhole(model, i);
                int newPower = isTotal ? row.BattlePower : power + row.BattlePower, newKi = isTotal ? row.Ki : ki + row.Ki;
                bool isWhole = i == 0 || IsWhole(character, i);
                row.BattlePower = isWhole ? newPower : Math.Max(0, newPower - power);
                row.Ki = isWhole ? newKi : Math.Max(0, newKi - ki);
                power = newPower;
                ki = newKi;
                work.Write(table + i * length, row.ToBytes(length));
            }
            Continue(work, character, table, count, levels);
        }

        /// <summary>Whole values for a transformation, clearly better than the last level. Only a start as well.</summary>
        private static Level Transformed(RomWorkspace work, int character, int table, int levels)
        {
            int length = _settings.RowLength;
            var rows = Enumerable.Range(0, levels).Select(i => Read(work, table + i * length)).ToList();
            var last = rows[levels - 1];
            var total = Total(character, rows);
            return new Level
            {
                BattlePower = (int)Math.Min(LargestLong, total.BattlePower * 2L), Experience = last.Experience, Health = Math.Min(LargestValue, last.Health * 5 / 4),
                Ki = Math.Min(LargestValue, total.Ki * 5 / 4), Speed = Math.Min(0xFF, last.Speed + 1)
            };
        }

        /// <summary>Makes a table from the values of the battler which the character had until now.</summary>
        private static void Create(RomWorkspace work, View view, int character, int table, int levels)
        {
            if (!view.HasHealth(character))
            {
                CopyLevels(work, view, character, table, levels);
                return;
            }
            int length = _settings.RowLength, battler = BattlerAddress(view, character);
            int Number(int at, int count) => (int)HexConvert.ReadNumber(Copy(work, battler + at, count), Endian.Little);
            int start = Math.Min(levels, Start(character)), power = Number(4, 3), health = Number(2, 2), ki = Number(7, 2), speed = Number(10, 1);
            for (int i = 1; i <= start; i++)
                work.Write(table + (i - 1) * length, new Level
                {
                    // Up to the start the rows have whole values.
                    BattlePower = Math.Max(1, (int)((long)power * i * i / start / start)), Experience = (i - 1) * (i - 1) * 100, Health = Math.Max(1, health * i / start),
                    Ki = Math.Max(1, ki * i / start), Speed = Math.Max(1, speed * i / start)
                }.ToBytes(length));
            Continue(work, character, table, start, levels);
        }

        #endregion
    }

    /// <summary>A scope for a table with a byte for each character, which can be in the expanded storage.</summary>
    public sealed class CharacterScope : HexTools.Wpf.HexScope
    {
        protected override int FindOffset() => LevelTables.Locate(Offset);
    }
}
