using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using HexTools.Core;
using HexTools.Wpf;
using Newtonsoft.Json;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// Which song plays where. The program has a number for every kind of map and battle. Own music for a single map or group is not possible in the original game,
    /// so a small routine looks into a list first. MusicChoice.json has the places and the routine, Documents/audio.md explains them.
    /// </summary>
    internal static class MusicChoice
    {
        public const string FileName = "MusicChoice.json", Module = "MusicChoice";

        public sealed class Place
        {
            public string Name { get; set; }
            public bool IsBattle { get; set; }
            public string Address { get; set; }

            /// <summary>The song of the original game.</summary>
            public string Song { get; set; }
        }

        private sealed class MapKind
        {
            public int Bit { get; set; }

            /// <summary>Where the program has the number of the song.</summary>
            public string Song { get; set; }
        }

        private sealed class MapKinds
        {
            /// <summary>A byte for every map. The first bit of the list which is set decides.</summary>
            public string Flags { get; set; }
            public string Usual { get; set; }
            public List<MapKind> Kinds { get; set; }
        }

        private sealed class Settings
        {
            /// <summary>The length of the two lists in front of the routine, with a byte for each map and each group. 0 stands for the usual song.</summary>
            public int Maps { get; set; }
            public int Groups { get; set; }
            public RoutineBlock Routine { get; set; }
            public MapKinds MapKinds { get; set; }
            public List<Place> Places { get; set; }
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
            if (settings?.Routine?.IsValid != true || settings.Routine.DataLength != settings.Maps + settings.Groups) throw new FormatException("The routine is missing or damaged.");
            if (settings.MapKinds?.Kinds == null || settings.Places == null || settings.Places.Any(p => p.Name == null || p.Address == null || p.Song == null)) throw new FormatException("The places are missing.");
            return settings;
        }

        private static int At(string address) => HexConvert.ToInt(address);
        private static int Byte(string address, int more = 0)
        {
            var rom = RomDocument.Current;
            int at = rom.HeaderSize + At(address) + more;
            return rom.IsOpen && rom.CanRead(at, 1) ? rom.Data[at] : 0;
        }

        private const int Usual = 0xFF;

        /// <summary>The songs for the maps or the battles, with their numbers in the list of the songs. The game has other ones, see <see cref="ToNumber"/>.</summary>
        /// <param name="usual">What stands for the usual song, or null when there is no such choice.</param>
        public static List<ChoiceItem> CreateChoices(bool isBattle, string usual = null)
        {
            var choices = new List<ChoiceItem>();
            if (usual != null) choices.Add(new ChoiceItem(Usual, usual, 2));
            if (!RomDocument.Current.IsOpen) return choices;
            var list = AudioList.Find(false);
            foreach (var item in list.Items)
            {
                int number = SoundSets.FindNumber(false, list.EntryAt(item.Index), out bool isForMaps, out bool isForBattles);
                if (number > 0 && (isBattle ? isForBattles : isForMaps)) choices.Add(new ChoiceItem(item.Index, item.Name, 2) { List = SoundSets.MusicList, Index = item.Index });
            }
            return choices;
        }

        /// <summary>The number of the game for a choice. 0 stands for the usual song.</summary>
        public static int ToNumber(ChoiceItem choice) => choice.List == null ? 0 : SoundSets.FindNumber(false, AudioList.Find(false).EntryAt(choice.Index), out _, out _);

        /// <summary>The choice for a number of the game. It is added when the list has none.</summary>
        public static ChoiceItem Select(List<ChoiceItem> choices, int number, bool isBattle)
        {
            var choice = choices.FirstOrDefault(c => ToNumber(c) == number);
            if (choice == null) choices.Add(choice = new ChoiceItem(Usual - 1, AudioList.Find(false).NameNumber(number, isBattle) + " (not in the list)", 2));
            return choice;
        }

        private static string FindName(int number) => Select(CreateChoices(false), number, false).Name;

        #region Kinds of maps and battles

        public static IReadOnlyList<Place> Places => _settings.Places;
        public static int Read(Place place) => Byte(place.Address);

        public static void Set(IChangeSource source, Place place, int number)
        {
            var rom = RomDocument.Current;
            rom.Write(source, rom.HeaderSize + At(place.Address), new[] { (byte)number });
        }

        /// <summary>The song which a map has without own music.</summary>
        public static int ReadUsual(int map)
        {
            int flags = Byte(_settings.MapKinds.Flags, map);
            var kind = _settings.MapKinds.Kinds.FirstOrDefault(k => (flags >> k.Bit & 1) != 0);
            return Byte(kind?.Song ?? _settings.MapKinds.Usual);
        }

        #endregion

        #region Single maps and groups

        private static int FindPlace(bool isBattle, int index) => index < 0 || index >= (isBattle ? _settings.Groups : _settings.Maps) ? -1 : (isBattle ? _settings.Maps : 0) + index;

        /// <summary>0 for the usual song.</summary>
        public static int Read(bool isBattle, int index)
        {
            var rom = RomDocument.Current;
            int place = FindPlace(isBattle, index), block = rom.IsOpen && place >= 0 ? RoutineBlock.Find(rom.Data, rom.HeaderSize, Module) : -1;
            return block < 0 ? 0 : rom.Data[rom.HeaderSize + block + place];
        }

        /// <exception cref="InvalidOperationException">There is no space for the routine, or the program was changed there.</exception>
        public static void Set(IChangeSource source, bool isBattle, int index, int number) => PlacePlan.Run(() =>
        {
            int place = FindPlace(isBattle, index);
            if (place < 0 || Read(isBattle, index) == number) return;
            var work = new RomWorkspace();
            int block = RoutineBlock.Find(work.Data, work.Header, Module);
            if (block < 0) block = _settings.Routine.Install(work, Module, isBattle ? "The original game has the same music for all battles of a kind" : "The original game has the same music for all maps of a kind");
            work.Write(block + place, new[] { (byte)number });
            RemoveUnused(work, block);
            work.Commit(source);
        });

        private static void RemoveUnused(RomWorkspace work, int block)
        {
            if (work.Data.Skip(work.Header + block).Take(_settings.Routine.DataLength).All(b => b == 0)) _settings.Routine.Uninstall(work, Module);
        }

        /// <summary>Everything which has this new song gets the one of the original game again, because the song is removed.</summary>
        public static void Forget(RomWorkspace work, int number)
        {
            foreach (var place in _settings.Places)
                if (work.Data[work.Header + At(place.Address)] == number) work.Write(At(place.Address), new[] { (byte)At(place.Song) });
            int block = RoutineBlock.Find(work.Data, work.Header, Module);
            if (block < 0) return;
            for (int i = 0; i < _settings.Routine.DataLength; i++)
                if (work.Data[work.Header + block + i] == number) work.Write(block + i, new byte[1]);
            RemoveUnused(work, block);
        }

        #endregion

        /// <summary>Lets a drop-down choose the music of the selected map or group.</summary>
        public static void Attach(ChoiceBox box, RecordPage records, bool isBattle)
        {
            bool isLoading = false;
            void Show()
            {
                if (isLoading || records.SelectedIndex < 0) return;
                isLoading = true;
                var rom = RomDocument.Current;
                string usual = isBattle ? "The usual one for this kind of battle" : $"The usual one, {FindName(ReadUsual(records.SelectedIndex))}";
                var choices = CreateChoices(isBattle, usual);
                var selected = Select(choices, Read(isBattle, records.SelectedIndex), isBattle);
                box.ItemsSource = choices;
                box.SelectedItem = selected;
                box.IsEnabled = rom.IsOpen;
                isLoading = false;
            }
            records.RecordLoaded += (s, e) => Show();
            RomDocument.Current.Changed += (s, e) => { if (box.IsVisible) Show(); };
            box.IsVisibleChanged += (s, e) => { if (box.IsVisible) Show(); };
            box.SelectionChanged += (s, e) =>
            {
                if (isLoading || !(box.SelectedItem is ChoiceItem item) || item.List == null && item.Key != Usual) return;
                isLoading = true;
                try { Set(new ChangeSource("Music", $"{(isBattle ? "Groups" : "Maps")} - {records.RecordName}"), isBattle, records.SelectedIndex, ToNumber(item)); }
                catch (InvalidOperationException ex) { Dialog.Error(box, "This was not changed", ex.Message); }
                finally { isLoading = false; }
                // The list cannot be replaced while the selection is still going on.
                box.Dispatcher.BeginInvoke(new Action(Show));
            };
        }
    }
}
