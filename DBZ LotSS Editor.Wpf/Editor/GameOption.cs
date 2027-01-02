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
    /// Something which the original game does not have, and which can be turned on for a ROM. Each one is a small routine with its settings in front of it,
    /// which is only in the ROM while the option is on. GameOptions.json has the routines and the places of the program which call them. See Documents/game-options.md.
    /// </summary>
    internal sealed class GameOption
    {
        public const string FileName = "GameOptions.json";

        internal sealed class Choice
        {
            public string Name { get; set; }
            public string Value { get; set; }
            public byte[] Bytes => HexConvert.FromHexString(Value);
        }

        internal sealed class Place
        {
            public string Address { get; set; }
            public string Bytes { get; set; }
        }

        /// <summary>Words which the routine shows, as numbers of the font.</summary>
        internal sealed class Text
        {
            public string Name { get; set; }
            public int Offset { get; set; }
            public int Length { get; set; }
        }

        private sealed class Settings
        {
            public List<GameOption> Options { get; set; }
            public List<BytePatch> Patches { get; set; }
        }

        private static List<GameOption> _all = new List<GameOption>();

        /// <summary>The name of the module in the ROM.</summary>
        public string Name { get; set; }

        /// <summary>The settings when the option is turned on.</summary>
        public string Default { get; set; }
        public RoutineBlock Routine { get; set; }

        /// <summary>How many bytes of the settings older versions of the routine had too.</summary>
        public int KeptFromOlder { get; set; }

        /// <summary>The same for certain older versions, by the size of their settings and code together.</summary>
        public Dictionary<int, int> KeptBySize { get; set; }

        /// <summary>What the settings can be, when there are only a few possibilities.</summary>
        public List<Choice> Choices { get; set; }

        public List<Text> Texts { get; set; }

        /// <summary>Places which get their original bytes back when the option is turned on or off, because older versions had another way for it.</summary>
        public List<Place> AlsoRestores { get; set; }

        public static GameOption StartingParty => Get("StartingParty");
        public static GameOption DebugMenu => Get("DebugMenu");
        public static GameOption EncounterTrick => Get("EncounterTrick");
        public static GameOption EncounterPause => Get("EncounterPause");
        /// <summary>
        /// Shows how strong the Kaioken is where its quote has the code F8. The setting is 0 for the level of the table, and 1 for how many times the battle power it makes, without the half.
        /// </summary>
        public static GameOption KaiokenNumber => Get("KaiokenNumber");
        public static GameOption BabyGohanPalette => Get("BabyGohanPalette");
        public static GameOption FlyerPalettes => Get("FlyerPalettes");
        public static GameOption Damage => Get("Damage");
        public static GameOption BigPower => Get("BigPower");
        public static GameOption PowerNumbers => Get("PowerNumbers");
        public static GameOption NarrowText => Get("NarrowText");
        public static GameOption Refusals => Get("Refusals");

        /// <summary>The scouter belongs to the party which used it, and waits for it when the story goes on with another one. In the original game, it goes on for everybody.</summary>
        public static GameOption ScouterParty => Get("ScouterParty");

        /// <summary>Limits with 4 bytes and more digits for the scouter. It comes when they are needed and is not a choice, see <see cref="Scouter"/>.</summary>
        public static GameOption ScouterPower => Get("ScouterPower");

        /// <summary>The chance of every group to run away before a battle, see <see cref="GroupFlight"/>.</summary>
        public static GameOption EnemyFlight => Get("EnemyFlight");

        /// <summary>A Kaioken for others than Goku, see <see cref="KaiokenUsers"/>.</summary>
        public static GameOption Kaioken => Get("Kaioken");

        /// <summary>Lets others than Goku have his scene. It comes with the first of them and is not a choice, see <see cref="LevelTables"/>.</summary>
        public static GameOption TransformationScene => Get("TransformationScene");

        /// <summary>Portraits and reactions of battlers which were added. It comes with the first of them and is not a choice.</summary>
        public static GameOption NewBattlers => Get("NewBattlers");

        /// <summary>Which skill of the game a new skill works like, and the quotes of all skills with 2 bytes. Both come when they are needed.</summary>
        public static GameOption NewSkills => Get("NewSkills");
        public static GameOption SkillQuotes => Get("SkillQuotes");
        public static GameOption NewItems => Get("NewItems");

        /// <summary>Characters of the party which were added, see <see cref="DBZ_LotSS_Editor.NewCharacters"/>. It is there as long as there is one.</summary>
        public static GameOption NewCharacters => Get("NewCharacters");

        /// <summary>Lets items raise the battle power up to the highest number which the game can store. It only changes some bytes.</summary>
        public static BytePatch PowerUnlock { get; private set; }

        /// <summary>The Kaioken uses the last row of its table for all higher levels. The original game reads what is behind the table.</summary>
        public static BytePatch KaiokenLevels { get; private set; }

        /// <summary>Some of the reasons to run away during a battle do not work in the original game, see <see cref="BattlerFlight"/>.</summary>
        public static BytePatch FlightReasons { get; private set; }

        /// <summary>Puts the original bytes into a copy of a bank, where an option has changed it.</summary>
        /// <param name="start">Where the bank is, without the header.</param>
        public static byte[] Undo(byte[] bank, int start)
        {
            var rom = RomDocument.Current;
            var places = _all.Where(o => o.Routine.Patches.Any(p => IsIn(p.Address)) && o.IsOn).SelectMany(o => o.Routine.Patches.Select(p => new Place { Address = p.Address, Bytes = p.Original }));
            if (PowerUnlock.IsOn(rom.Data, rom.HeaderSize)) places = places.Concat(PowerUnlock.Places.Select(p => new Place { Address = p.Address, Bytes = p.Original }));
            var changed = places.Where(p => IsIn(p.Address)).ToList();
            if (changed.Count == 0) return bank;
            bank = (byte[])bank.Clone();
            foreach (var place in changed)
            {
                var bytes = HexConvert.FromHexString(place.Bytes);
                int at = HexConvert.ToInt(place.Address) - start;
                if (at + bytes.Length <= bank.Length) bytes.CopyTo(bank, at);
            }
            return bank;
            bool IsIn(string address) => HexConvert.ToInt(address) is int at && at >= start && at < start + bank.Length;
        }

        private static GameOption Get(string name) => _all.First(o => o.Name == name);

        /// <returns>What is wrong with the file, or null.</returns>
        public static string Load(string path, byte[] builtIn)
        {
            string problem = null;
            var original = Read(Encoding.UTF8.GetString(builtIn).TrimStart('\uFEFF'));
            try
            {
                if (File.Exists(path))
                {
                    var own = Read(File.ReadAllText(path));
                    // A file from an older version does not have all of them.
                    _all = original.Select(o => own.FirstOrDefault(w => w.Name == o.Name) ?? o).ToList();
                    return null;
                }
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException || ex is FormatException)
            {
                problem = $"{FileName}: {ex.Message}";
            }
            _all = original;
            return problem;
        }

        private static List<GameOption> Read(string text)
        {
            var settings = JsonConvert.DeserializeObject<Settings>(text);
            var options = settings?.Options;
            if (options == null || options.Any(o => o.Name == null || o.Routine?.IsValid != true || HexConvert.FromHexString(o.Default ?? "").Length != o.Routine.DataLength)) throw new FormatException("A routine is missing or damaged.");
            var unlock = settings.Patches?.FirstOrDefault(p => p.Name == nameof(PowerUnlock));
            if (unlock?.IsValid == true) PowerUnlock = unlock;
            else if (PowerUnlock == null) throw new FormatException("A patch is missing or damaged.");
            var levels = settings.Patches?.FirstOrDefault(p => p.Name == nameof(KaiokenLevels));
            if (levels?.IsValid == true) KaiokenLevels = levels;
            else if (KaiokenLevels == null) throw new FormatException("A patch is missing or damaged.");
            var reasons = settings.Patches?.FirstOrDefault(p => p.Name == nameof(FlightReasons));
            if (reasons?.IsValid == true) FlightReasons = reasons;
            else if (FlightReasons == null) throw new FormatException("A patch is missing or damaged.");
            return options;
        }

        /// <summary>The options which can be in the original area too, so they do not need the expanded storage.</summary>
        public static bool IsActive(string name) => _all.Any(o => o.Name == name && o.IsOn);

        public static IEnumerable<GameOption> Movable => _all.Where(o => o.IsMovable);
        private bool IsMovable => Name != nameof(NewBattlers) && Name != nameof(NewSkills) && Name != nameof(SkillQuotes) && Name != nameof(NewItems) && Name != nameof(NewCharacters);

        /// <summary>True when the user wants to choose the place, although there is expanded storage.</summary>
        public static Func<bool> IsManual { get; set; } = () => false;

        /// <summary>How much room the routine and its settings need.</summary>
        public int Size => RoutineBlock.MarkLength + Routine.Size;

        /// <summary>What the routine is for.</summary>
        public string Title => AddressBook.NameOf(AddressBook.Id(Name)) ?? Name;

        /// <summary>Where the settings of the option are, or -1 when it is off.</summary>
        public int FindBlock(byte[] data, int header) => RomDocument.Current.IsOpen ? Routine.Find(data, header, Name, true) : -1;

        public bool IsOn => RomDocument.Current.IsOpen && FindBlock(RomDocument.Current.Data, RomDocument.Current.HeaderSize) >= 0;

        /// <summary>True when one of the options which are on has changed this byte of the program.</summary>
        public static bool Covers(RomWorkspace work, int address) => _all.Any(o => o.Routine.Covers(address) && o.FindBlock(work.Data, work.Header) >= 0);

        /// <summary>The settings in the ROM, or the usual ones while the option is off.</summary>
        public byte[] Data => ReadData(RomDocument.Current.Data, RomDocument.Current.HeaderSize);

        /// <summary>The settings in a changed copy of the ROM.</summary>
        public byte[] ReadData(RomWorkspace work) => ReadData(work.Data, work.Header);

        /// <summary>True when the option is on with a routine from an older version of the editor.</summary>
        public bool IsOld => IsOn && !Routine.IsCurrent(RomDocument.Current.Data, RomDocument.Current.HeaderSize, FindBlock(RomDocument.Current.Data, RomDocument.Current.HeaderSize));

        private byte[] ReadData(byte[] rom, int header)
        {
            int block = FindBlock(rom, header);
            var data = HexConvert.FromHexString(Default);
            if (block < 0) return data;
            int length = Routine.IsCurrent(rom, header, block) ? data.Length : KeptBySize != null && KeptBySize.TryGetValue(RoutineBlock.FindSize(rom, header, block), out int kept) ? kept : KeptFromOlder;
            Buffer.BlockCopy(rom, header + block, data, 0, length);
            return data;
        }

        public long Read(int offset, int length) => HexConvert.ReadNumber(Data.Skip(offset).Take(length).ToArray(), Endian.Little);

        /// <summary>Turns the option on or off.</summary>
        /// <exception cref="InvalidOperationException">There is no space for the routine, or the program was changed there.</exception>
        public void Set(IChangeSource source, bool isOn) => Write(source, isOn ? Data : null);

        /// <summary>Changes a part of the settings, and turns the option on for that when it is off.</summary>
        /// <exception cref="InvalidOperationException">There is no space for the routine, or the program was changed there.</exception>
        public void Write(IChangeSource source, int offset, byte[] bytes)
        {
            var data = Data;
            bytes.CopyTo(data, offset);
            Write(source, data);
        }

        /// <param name="data">All settings, or null to turn the option off.</param>
        /// <exception cref="InvalidOperationException">There is no space for the routine, or the program was changed there.</exception>
        public void Write(IChangeSource source, byte[] data) => PlacePlan.Run(() =>
        {
            var work = new RomWorkspace();
            Write(work, data);
            work.Commit(source);
        });

        /// <summary>The same for a change with several parts.</summary>
        /// <exception cref="InvalidOperationException">There is no space for the routine, or the program was changed there.</exception>
        public void Write(RomWorkspace work, byte[] data)
        {
            int block = FindBlock(work.Data, work.Header);
            int? before = block >= 0 && !work.IsAdded(block) ? block - RoutineBlock.MarkLength : (int?)null;
            if (block >= 0 && (data == null || !Routine.IsCurrent(work.Data, work.Header, block)))
            {
                Routine.Uninstall(work, Name);
                block = -1;
            }
            else if (data == null) return;
            if (data != null)
            {
                if (block < 0) block = Routine.Install(work, Name, "The original game has no option for this", FindPlace(work, before));
                work.Write(block, data);
            }
            Restore(work);
        }

        /// <summary>Puts the routine somewhere else. Its settings stay the same.</summary>
        /// <param name="place">Null for the first free place in the expanded storage.</param>
        /// <exception cref="InvalidOperationException">There is no space for the routine, or the program was changed there.</exception>
        public void Move(IChangeSource source, int? place)
        {
            var work = new RomWorkspace();
            var data = ReadData(work);
            Routine.Uninstall(work, Name);
            if (place is int address && StoragePlaces.Check(work, address, Size) is string problem) throw new InvalidOperationException(problem);
            work.Write(Routine.Install(work, Name, "The routine cannot be moved", place), data);
            Restore(work);
            work.Commit(source);
        }

        private int? FindPlace(RomWorkspace work, int? before)
        {
            if (!IsMovable) return null;
            // A new version of the routine stays where it was.
            if (before is int old && StoragePlaces.Check(work, old, Size) == null && StoragePlaces.IsEmpty(work, old, Size)) return old;
            if (!ExpandedStorage.IsEnabled(RomDocument.Current)) return work.FindOriginalPlace(Title, Size, -1, AddressBook.ReasonOf(Name)) is int place && place >= 0 ? place : (int?)null;
            if (before == null && !IsManual() || ExpandedStorage.Choose == null) return null;
            return ExpandedStorage.Choose(CreateRequest(work)) ?? throw new NoPlaceException();
        }

        /// <summary>Asks for a place for the routine.</summary>
        public PlaceRequest CreateRequest(RomWorkspace work) => new PlaceRequest { Work = work, Title = Title, Reason = AddressBook.ReasonOf(Name), Size = Size };

        private void Restore(RomWorkspace work)
        {
            foreach (var place in AlsoRestores ?? new List<Place>()) work.Write(HexConvert.ToInt(place.Address), HexConvert.FromHexString(place.Bytes));
        }
    }
}
