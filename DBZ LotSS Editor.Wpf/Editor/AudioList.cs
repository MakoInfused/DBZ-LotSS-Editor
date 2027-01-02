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
    /// The songs or sounds of the game and the new ones of the open ROM. Names and order can be changed as in the other lists, and are kept in a file.
    /// That does not change anything in the game. The names of new entries are in the ROM.
    /// </summary>
    internal sealed class AudioList : IDefinitionFile
    {
        private sealed class Entry
        {
            /// <summary>What <see cref="SoundSets"/> uses for it.</summary>
            [JsonConverter(typeof(HexNumberConverter))] public int Id { get; set; }
            public string Name { get; set; }
        }

        private sealed class Content
        {
            public List<Entry> List { get; set; }
        }

        private readonly bool _isSound;
        private readonly string _path;
        private readonly List<string> _names;
        private Dictionary<int, string> _new = new Dictionary<int, string>();

        /// <summary>All entries in their order, also new ones of other ROMs. They get their place back when that ROM is open.</summary>
        private List<Entry> _all;
        private List<Entry> _shown = new List<Entry>();

        /// <param name="names">The names of the ones of the game.</param>
        public AudioList(bool isSound, string path, IEnumerable<string> names)
        {
            _isSound = isSound;
            _path = path;
            _names = names.ToList();
            Reload();
            var rom = RomDocument.Current;
            rom.Changed += (s, e) => FindNew();
            rom.Reset += (s, e) => FindNew();
        }

        public static AudioList Find(bool isSound) => (AudioList)DefinitionCatalog.Find(isSound ? SoundSets.SoundList : SoundSets.MusicList);

        public IReadOnlyList<SourceItem> Items { get; private set; } = new SourceItem[0];
        public event EventHandler Changed;

        /// <summary>The entry at a place of the list, for <see cref="SoundSets"/>. -1 for none.</summary>
        public int EntryAt(int index) => index >= 0 && index < _shown.Count ? _shown[index].Id : -1;
        public int IndexOf(int entry) => _shown.FindIndex(e => e.Id == entry);

        /// <summary>The name of a song by its number in the game, also when it was taken out of the list.</summary>
        public string NameNumber(int number, bool isBattle)
        {
            foreach (int id in Enumerable.Range(0, _names.Count).Concat(_new.Keys))
                if (SoundSets.FindNumber(_isSound, id, out bool isForMaps, out bool isForBattles) == number && (isBattle ? isForBattles : isForMaps)) return NameOf(new Entry { Id = id });
            return $"Number {number:X2}";
        }

        private string NameOf(Entry entry) => _new.TryGetValue(entry.Id, out string name) ? name : entry.Name ?? (entry.Id < _names.Count ? _names[entry.Id] : "");

        private List<Entry> CreateDefault() => _names.Select((name, i) => new Entry { Id = i, Name = name }).ToList();

        public void Reload()
        {
            _all = null;
            try
            {
                if (File.Exists(_path)) _all = JsonConvert.DeserializeObject<Content>(File.ReadAllText(_path))?.List?.Where(e => e != null && (e.Id < _names.Count || SoundSets.IsNew(e.Id))).GroupBy(e => e.Id).Select(g => g.First()).ToList();
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException || ex is FormatException)
            {
                Definitions.Errors.Add($"{Path.GetFileName(_path)}: {ex.Message}");
            }
            if (_all == null || _all.Count == 0) _all = CreateDefault();
            Refresh();
        }

        private void FindNew()
        {
            var found = SoundSets.ReadNew(_isSound).ToDictionary(n => SoundSets.New + n.Key, n => n.Value);
            if (found.Count == _new.Count && found.All(f => _new.TryGetValue(f.Key, out string name) && name == f.Value)) return;
            _new = found;
            Refresh();
        }

        private void Refresh()
        {
            foreach (int id in _new.Keys.OrderBy(k => k))
                if (_all.All(e => e.Id != id)) _all.Add(new Entry { Id = id });
            _shown = _all.Where(e => !SoundSets.IsNew(e.Id) || _new.ContainsKey(e.Id)).ToList();
            Items = _shown.Select((e, i) => new SourceItem(i, NameOf(e), null)).ToList();
            Changed?.Invoke(this, EventArgs.Empty);
        }

        private void Commit()
        {
            var lines = _all.Select(e => $"\t\t{{ \"Id\": \"0x{e.Id:X3}\", \"Name\": {JsonConvert.ToString(NameOf(e))} }}");
            Directory.CreateDirectory(Path.GetDirectoryName(_path));
            File.WriteAllText(_path, "{\r\n\t\"List\": [\r\n" + string.Join(",\r\n", lines) + "\r\n\t]\r\n}\r\n", new UTF8Encoding(false));
            Refresh();
        }

        public bool Rename(int index, string name)
        {
            var entry = _shown[index];
            if (string.IsNullOrWhiteSpace(name) || NameOf(entry) == name) return false;
            if (SoundSets.IsNew(entry.Id))
            {
                SoundSets.Rename(new ChangeSource("Rename", $"{(_isSound ? "Sound" : "Music")} - {NameOf(entry)}"), _isSound, entry.Id, name);
                return true;
            }
            entry.Name = name;
            Commit();
            return true;
        }

        public void Move(int from, int to)
        {
            if (from == to) return;
            var entry = _shown[from];
            _shown.RemoveAt(from);
            _all.Remove(entry);
            if (to < _shown.Count) _all.Insert(_all.IndexOf(_shown[to]), entry);
            else _all.Add(entry);
            Commit();
        }

        /// <summary>Takes an entry of the game out of the list. The game still has it.</summary>
        public void Remove(int index)
        {
            if (_shown.Count <= 1) return;
            _all.Remove(_shown[index]);
            Commit();
        }

        public bool ResetItem(int index)
        {
            var entry = _shown[index];
            if (SoundSets.IsNew(entry.Id)) return false;
            entry.Name = _names[entry.Id];
            Commit();
            return true;
        }

        /// <summary>The names and the order of the game. New entries are behind them.</summary>
        public void ResetAll()
        {
            _all = CreateDefault();
            Commit();
        }

        #region What only lists with addresses have

        public int TableOffset => 0;
        // New entries are in the ROM already, and SoundSets takes care of them.
        public IListAddition Addition { get; set; }
        public int FileCount => Items.Count;
        public DefinitionItem ItemAt(int index) => new DefinitionItem { Name = Items[index].Name };
        public Func<int, int?> FindMoved { get; set; }
        public Func<int, int, bool> IsOutdated { get; set; }
        public void RefreshMoved() { }
        public string AddressText(int index) => null;
        public bool SetAddress(int index, int address) => false;

        /// <summary>Only the page can add entries, because they need a file.</summary>
        public void Insert(int index) { }
        public void Resize(int count) { }

        #endregion
    }
}
