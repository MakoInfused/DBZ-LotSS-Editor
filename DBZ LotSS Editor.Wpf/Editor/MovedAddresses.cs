using System;
using System.Collections.Generic;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// Keeps the addresses in the lists of graphics in step with the ROM. The list is a file of its own, which is saved right away,
    /// so it has to be told when a move is undone or when the changes to the ROM are discarded.
    /// </summary>
    internal static class MovedAddresses
    {
        private sealed class Move
        {
            public RomChange Change;
            public Entry Entry;
            public int From, To;
        }

        private sealed class Entry
        {
            public IDefinitionFile File;
            public DefinitionItem Item;
            public Func<int> Find;
        }

        // Filled while several changes are made as one step.
        private static List<Action<RomChange>> _waiting;

        private static readonly List<Move> Moves = new List<Move>();

        /// <summary>The addresses which belong to the ROM file on disk, where they are not the same as in the list.</summary>
        private static readonly Dictionary<DefinitionItem, KeyValuePair<Entry, int>> Saved = new Dictionary<DefinitionItem, KeyValuePair<Entry, int>>();

        /// <summary>Call this once, before anything else listens to the ROM.</summary>
        public static void Attach(RomDocument rom)
        {
            rom.Changed += (s, e) =>
            {
                if (e.Kind == RomChangeKind.Edit) return;
                foreach (var move in Moves.FindAll(m => m.Change == e.Change)) Set(move.Entry, e.Kind == RomChangeKind.Undo ? move.From : move.To);
            };
            rom.Saved += (s, e) => Saved.Clear();
            // Another ROM, the same one again, or none: whatever was not saved is gone.
            rom.Reset += (s, e) =>
            {
                foreach (var saved in new List<KeyValuePair<Entry, int>>(Saved.Values)) Set(saved.Key, saved.Value);
                Saved.Clear();
                Moves.Clear();
            };
        }

        /// <summary>Runs several edits as one undo step, which can move data too.</summary>
        public static void Group(IChangeSource source, Action edits)
        {
            var rom = RomDocument.Current;
            int before = rom.History.Count;
            var waiting = _waiting = new List<Action<RomChange>>();
            try { rom.Group(source, r => edits()); }
            finally { _waiting = null; }
            var history = rom.History;
            if (history.Count > before) waiting.ForEach(add => add(history[history.Count - 1]));
        }

        /// <summary>Changes the address of every entry which was at the old one. Call this right after the data was moved.</summary>
        public static void Add<T>(DefinitionFile<T> file, int from, int to) where T : DefinitionItem, new()
        {
            // The step is only in the history when everything is done.
            if (_waiting != null) _waiting.Add(change => Add(file, change, from, to));
            else Add(file, RomDocument.Current.History[RomDocument.Current.History.Count - 1], from, to);
        }

        private static void Add<T>(DefinitionFile<T> file, RomChange change, int from, int to) where T : DefinitionItem, new()
        {
            foreach (var item in new List<T>(file.List))
            {
                if (item.Address != from) continue;
                var entry = new Entry { File = file, Item = item, Find = () => new List<T>(file.List).IndexOf(item) };
                Moves.Add(new Move { Change = change, Entry = entry, From = from, To = to });
                Set(entry, to);
            }
        }

        private static void Set(Entry entry, int address)
        {
            int index = entry.Find();
            if (index < 0) return;
            if (!Saved.TryGetValue(entry.Item, out var saved)) Saved.Add(entry.Item, new KeyValuePair<Entry, int>(entry, entry.Item.Address));
            else if (saved.Value == address) Saved.Remove(entry.Item);
            entry.File.SetAddress(index, address);
        }
    }
}
