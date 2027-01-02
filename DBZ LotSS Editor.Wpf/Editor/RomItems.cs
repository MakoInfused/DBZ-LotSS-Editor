using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// New entries of a list with addresses. Each of them gets a place of its own in the expanded storage, so changing it does not change the entry which
    /// it was made from. The entries themselves are in the notes of the ROM.
    /// </summary>
    internal sealed class RomItems<T> : IListAddition where T : DefinitionItem, new()
    {
        private readonly string _list, _title;
        private readonly Func<RomWorkspace, T, T> _create;
        private readonly Action<RomWorkspace, T> _delete;
        private string _content = "";

        /// <summary>True when the game knows the entries by their place in the list, which has to stay the same then.</summary>
        public bool IsNumbered { get; set; }

        /// <param name="title">What an entry is, for the names of new ones.</param>
        /// <param name="create">Makes the data of a new entry, which can be like another one, and returns the entry with its address.</param>
        public RomItems(string list, string title, Func<RomWorkspace, T, T> create, Action<RomWorkspace, T> delete)
        {
            _list = list;
            _title = title;
            _create = create;
            _delete = delete;
            RomDocument.Current.Reset += (s, e) => Update();
            RomDocument.Current.Changed += (s, e) => Update();
        }

        public IReadOnlyList<DefinitionItem> Items { get; private set; } = new T[0];
        public event EventHandler Changed;

        private static string Serialize(IEnumerable<DefinitionItem> items) => new JArray(items.Select(i => JObject.FromObject(i))).ToString(Formatting.None);

        private void Update()
        {
            var items = RomNotes.Read(RomDocument.Current).Items.TryGetValue(_list, out var array) ? array.ToObject<List<T>>() : new List<T>();
            string content = Serialize(items);
            if (content == _content) return;
            _content = content;
            Items = items;
            Changed?.Invoke(this, EventArgs.Empty);
        }

        private void Change(string what, Action<RomWorkspace, List<T>> change) => PlacePlan.Run(() =>
        {
            var work = new RomWorkspace();
            var items = Items.Cast<T>().ToList();
            change(work, items);
            var notes = RomNotes.Read(work.Data, work.Header);
            notes.Items[_list] = JArray.Parse(Serialize(items));
            notes.Write(work);
            work.Commit(new ChangeSource(what, _list));
        });

        public void Add(DefinitionItem like)
        {
            var rom = RomDocument.Current;
            if (!rom.IsOpen) throw new InvalidOperationException("Open a ROM first. New entries are stored in it.");
            if (!ExpandedStorage.CanStore(rom))
                throw new InvalidOperationException($"A new entry gets a place of its own. {ExpandedStorage.Advice(rom)} If you want to enter the address yourself, choose that for “Place of new and larger graphics” in the preferences, in the tab Files.");
            Change("Add", (work, items) =>
            {
                var item = _create(work, (T)like);
                int number = 1;
                while (items.Any(i => i.Name == $"New {_title} {number}")) number++;
                item.Name = $"New {_title} {number}";
                items.Add(item);
            });
        }

        public void Remove(int number)
        {
            if (IsNumbered && number < Items.Count - 1) throw new InvalidOperationException("Only the last entry can be removed, because the others would get another number.");
            Change("Remove", (work, items) =>
            {
                var item = items[number];
                items.RemoveAt(number);
                _delete(work, item);
            });
        }

        public void Save(IReadOnlyList<DefinitionItem> items)
        {
            if (Serialize(items) == _content || items.Count == 0 && _content.Length == 0) return;
            Change("Change", (work, own) =>
            {
                own.Clear();
                own.AddRange(items.Cast<T>());
            });
        }
    }

    /// <summary>Connects the lists which can have entries in the ROM.</summary>
    internal static class NewEntries
    {
        public static void Connect()
        {
            Definitions.Characters.Addition = new NewCharacters();
            // 64 x 32 pixels, which always fit with this size, however they are compressed. So these never have to move.
            AddGraphics<PortraitItem>("SpriteEditor.Portraits", "portraits", 0x490);
            AddPalettes("PaletteEditor.Battlers", "palette", 32);
            AddFlyers();
            const string sprites = "SpriteEditor.Battlers";
            int Next() => Get<SpriteItem>(sprites).Items.Count;
            Get<SpriteItem>(sprites).Addition = new RomItems<SpriteItem>(sprites, "sprite", (work, like) =>
            {
                int number = Next(), from = Get<SpriteItem>(sprites).List.ToList().IndexOf(like);
                if (number >= GameTables.Find(sprites).Maximum) throw new InvalidOperationException($"The game cannot use more than {GameTables.Find(sprites).Maximum} battle sprites.");
                var item = Copy(like);
                item.Like = BattlerPoses.Original(from);
                item.Offset = HexConvert.ToAddress(BattlerPoses.Create(work, number, from));
                return item;
            }, (work, item) => BattlerPoses.Delete(work, Next() - 1)) { IsNumbered = true };
            foreach (string name in new[] { "Characters", "Battlers", "Skills", "Items", "Descriptions" })
            {
                string list = "TextEditor." + name;
                Get<DefinitionItem>(list).Addition = new RomItems<DefinitionItem>(list, name == "Descriptions" ? "text" : "name",
                    (work, like) => new DefinitionItem { Offset = HexConvert.ToAddress(TextStorage.AddText(work, list) - Get<DefinitionItem>(list).TableOffset) },
                    (work, item) => TextStorage.RemoveText(work, list, Get<DefinitionItem>(list).TableOffset + item.Address));
            }
        }

        private static DefinitionFile<T> Get<T>(string list) where T : DefinitionItem, new() => (DefinitionFile<T>)DefinitionCatalog.Get(list);

        private static T Copy<T>(T item) where T : DefinitionItem => JsonConvert.DeserializeObject<T>(JsonConvert.SerializeObject(item));

        /// <summary>A flyer is a number of the game with graphics and colors. Both have a list, so a new one gets an entry in both, and they are removed together.</summary>
        private static void AddFlyers()
        {
            const string palettes = "PaletteEditor.Flyers", sprites = "SpriteEditor.Flyers";
            int First() => Get<DefinitionItem>(palettes).FileCount;
            int Last() => Get<DefinitionItem>(palettes).Items.Count - 1;
            KeyValuePair<DefinitionItem, SpriteItem> Create(RomWorkspace work, int like)
            {
                if (like < 0) throw new InvalidOperationException("The game has no flyer with these graphics. Select another entry.");
                int number = Last() + 1;
                var places = FlyerPoses.Create(work, number, like);
                string name = $"New flyer {number - First() + 1}";
                var from = Get<SpriteItem>(sprites).List.FirstOrDefault(i => FlyerPoses.FindNumber(i.Address) == FlyerPoses.FirstWithGraphicsOf(like));
                return new KeyValuePair<DefinitionItem, SpriteItem>(new DefinitionItem { Name = name, Offset = HexConvert.ToAddress(places.Value) },
                    new SpriteItem { Name = name, Offset = HexConvert.ToAddress(places.Key), Palette = HexConvert.ToAddress(places.Value), Size = from?.Size ?? 32 });
            }
            void Note(RomWorkspace work, string list, DefinitionItem item)
            {
                var notes = RomNotes.Read(work.Data, work.Header);
                if (!notes.Items.TryGetValue(list, out var items)) notes.Items[list] = items = new JArray();
                if (item != null) items.Add(JObject.FromObject(item));
                else if (items.Count > 0) items.RemoveAt(items.Count - 1);
                notes.Write(work);
            }
            Get<DefinitionItem>(palettes).Addition = new RomItems<DefinitionItem>(palettes, "flyer", (work, like) =>
            {
                var flyer = Create(work, Get<DefinitionItem>(palettes).List.ToList().IndexOf(like));
                Note(work, sprites, flyer.Value);
                return flyer.Key;
            }, (work, item) =>
            {
                Note(work, sprites, null);
                FlyerPoses.Delete(work, Last());
            }) { IsNumbered = true };
            Get<SpriteItem>(sprites).Addition = new RomItems<SpriteItem>(sprites, "flyer", (work, like) =>
            {
                var flyer = Create(work, FlyerPoses.FindNumber(like.Address));
                Note(work, palettes, flyer.Key);
                return flyer.Value;
            }, (work, item) =>
            {
                Note(work, palettes, null);
                FlyerPoses.Delete(work, Last());
            }) { IsNumbered = true };
        }

        private static int Reserve(RomWorkspace work, string list, int size)
        {
            int target = work.Reserve(list, AddressEntry.Unknown, size);
            if (target < 0) throw new InvalidOperationException($"A new entry needs {size:N0} bytes. " + ExpandedStorage.Advice(RomDocument.Current));
            return target;
        }

        private static void AddGraphics<T>(string list, string title, int room) where T : DefinitionItem, new() => Get<T>(list).Addition = new RomItems<T>(list, title, (work, like) =>
        {
            var item = Copy(like);
            var block = CharacterSheets.Block(work.Data, work.Header, like.Address) ?? throw new InvalidOperationException("The selected entry has no graphics to begin with. Select another one.");
            int target = Reserve(work, list, Math.Max(room, block.CompressedLength));
            work.Write(target, work.Data.Skip(work.Header + like.Address).Take(block.CompressedLength).ToArray());
            item.Offset = HexConvert.ToAddress(target);
            return item;
        }, (work, item) => work.Release(item.Address, 0));

        private static void AddPalettes(string list, string title, int size) => Get<DefinitionItem>(list).Addition = new RomItems<DefinitionItem>(list, title, (work, like) =>
        {
            var item = Copy(like);
            int target = Reserve(work, list, size);
            work.Write(target, work.Data.Skip(work.Header + like.Address).Take(size).ToArray());
            item.Offset = HexConvert.ToAddress(target);
            return item;
        }, (work, item) =>
        {
            if (list == "PaletteEditor.Battlers") BabyGohan.Forget(work, item.Address);
            work.Release(item.Address, 0);
        });
    }
}
