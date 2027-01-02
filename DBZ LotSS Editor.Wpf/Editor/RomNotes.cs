using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using HexTools.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// What the editor has to know about entries which were added to a ROM, such as their names. The game does not use it. It is JSON text in the ROM, so that it goes wherever the ROM or its patch goes, and is undone together with the entries.
    /// </summary>
    internal sealed class RomNotes
    {
        public const string Module = "ListNames";
        private const int Slack = 0x80;

        /// <summary>By list and number. Entries of the game are only here when they were renamed.</summary>
        public SortedDictionary<string, SortedDictionary<int, string>> Names { get; set; } = new SortedDictionary<string, SortedDictionary<int, string>>();

        /// <summary>Entries of the lists with addresses, like they are in the files of these lists.</summary>
        public SortedDictionary<string, JArray> Items { get; set; } = new SortedDictionary<string, JArray>();

        public SortedDictionary<int, string> NamesOf(string list)
        {
            if (!Names.TryGetValue(list, out var names)) Names[list] = names = new SortedDictionary<int, string>();
            return names;
        }

        public static RomNotes Read(RomDocument rom) => rom.IsOpen ? Read(rom.Data, rom.HeaderSize) : new RomNotes();

        public static RomNotes Read(byte[] data, int header)
        {
            var table = AddressBook.ReadTable(data, header);
            int at = table == null ? -1 : AddressBook.FindBlock(table, Module);
            if (at < 0) return new RomNotes();
            var text = data.Skip(header + at).Take(table.Find(at)?.Length ?? 0).TakeWhile(b => b != 0).ToArray();
            try { return JsonConvert.DeserializeObject<RomNotes>(Encoding.UTF8.GetString(text)) ?? new RomNotes(); }
            catch (JsonException) { return new RomNotes(); }
        }

        /// <summary>True when an entry of a list is at this address, even if the game does not use it yet.</summary>
        public static bool HasItem(RomWorkspace work, int address) => Read(work.Data, work.Header).Items.Values.SelectMany(i => i).Any(i => HexConvert.ToInt((string)i["Offset"]) == address);

        /// <summary>Lets an entry follow its data.</summary>
        /// <param name="from">The old address, like in the list.</param>
        public static void Follow(RomWorkspace work, string list, int from, int to)
        {
            var notes = Read(work.Data, work.Header);
            if (from == to || !notes.Items.TryGetValue(list, out var items)) return;
            var moved = items.Where(i => HexConvert.ToInt((string)i["Offset"]) == from).ToList();
            foreach (var item in moved) item["Offset"] = HexConvert.ToAddress(to);
            if (moved.Count > 0) notes.Write(work);
        }

        /// <exception cref="InvalidOperationException">There is no expanded storage, or it is full.</exception>
        public void Write(RomWorkspace work)
        {
            foreach (string list in Names.Where(n => n.Value.Count == 0).Select(n => n.Key).ToList()) Names.Remove(list);
            foreach (string list in Items.Where(n => n.Value.Count == 0).Select(n => n.Key).ToList()) Items.Remove(list);
            var text = Encoding.UTF8.GetBytes(JsonConvert.SerializeObject(this, Formatting.None));
            var table = work.ReadTable(true);
            int at = table == null ? -1 : AddressBook.FindBlock(table, Module), room = at < 0 ? 0 : table.Find(at).Length;
            // There is always a 0 behind the text.
            if (text.Length >= room)
            {
                if (at >= 0) work.Free(at);
                room = text.Length + Slack;
                at = work.Reserve(Module, AddressEntry.Unknown, room, -1, "Names of new entries", "Names and addresses for the lists of the editor, with some room for more.");
                if (at < 0) throw new InvalidOperationException("The names of new entries need space. " + ExpandedStorage.Advice(RomDocument.Current));
            }
            work.Write(at, text.Concat(new byte[room - text.Length]).ToArray());
        }
    }
}
