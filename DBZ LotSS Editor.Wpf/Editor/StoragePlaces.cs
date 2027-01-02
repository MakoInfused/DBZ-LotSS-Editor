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
    /// What every place of the ROM is used for, as far as the editor knows. The addresses and lengths of the original game are in StorageMap.json, and everything
    /// else comes from the lists and tables which the editor has anyway. Only what nobody knows is checked for being empty.
    /// </summary>
    internal static class StoragePlaces
    {
        public const string FileName = "StorageMap.json", EditorKind = "Editor", UnknownKind = "";
        private const string TableKind = "Tables", GraphicsKind = "Graphics", PaletteKind = "Palettes", TextKind = "Texts";
        private const int HeaderStart = 0x7FB0, HeaderEnd = 0x8000, PaletteLength = 32, SmallPaletteLength = 8;

        internal sealed class Kind
        {
            public string Key { get; set; }
            public string Name { get; set; }
            public string Color { get; set; }
        }

        private sealed class Settings
        {
            public List<Kind> Kinds { get; set; }

            /// <summary>The modules of the address table by their kind. All others were added by the editor.</summary>
            public Dictionary<string, List<string>> Modules { get; set; }

            /// <summary>How long compressed graphics of the original game are.</summary>
            public Dictionary<string, int> Lengths { get; set; }

            /// <summary>Start, end, kind and name.</summary>
            public List<string[]> Areas { get; set; }

            /// <summary>The memory of the cartridge.</summary>
            public SavedGames.Settings SavedGames { get; set; }
        }

        private static Settings _settings;
        private static Dictionary<int, int> _lengths;
        private static List<StorageRegion> _areas;

        public static IReadOnlyList<Kind> Kinds => _settings.Kinds;

        /// <summary>For the names of the pages. Nothing of them is created here.</summary>
        private static readonly IReadOnlyList<EditorPage> Pages = EditorPages.Create();

        /// <summary>The page on which a list is, such as "Sprites: Battlers". Anything else stays as it is.</summary>
        public static string TitleOf(string list) => Pages.FirstOrDefault(p => p.List == list) is EditorPage page ? $"{page.Section}: {page.Title}" : list;

        /// <returns>What is wrong with the file, or null.</returns>
        public static string Load(string path, byte[] builtIn)
        {
            string problem = null;
            try
            {
                if (File.Exists(path))
                {
                    Parse(File.ReadAllText(path));
                    return null;
                }
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException || ex is FormatException)
            {
                problem = $"{FileName}: {ex.Message}";
            }
            Parse(Encoding.UTF8.GetString(builtIn).TrimStart('\uFEFF'));
            return problem;
        }

        private static void Parse(string text)
        {
            var settings = JsonConvert.DeserializeObject<Settings>(text);
            if (settings?.Kinds == null || settings.Modules == null || settings.Lengths == null || settings.Areas == null || settings.Areas.Any(a => a.Length != 4) || settings.SavedGames?.IsValid != true) throw new FormatException("A part of the file is missing.");
            var lengths = settings.Lengths.ToDictionary(l => HexConvert.ToInt(l.Key), l => l.Value);
            var areas = settings.Areas.Select(a => new StorageRegion { Address = HexConvert.ToInt(a[0]), Length = HexConvert.ToInt(a[1]) - HexConvert.ToInt(a[0]), Kind = a[2], Name = a[3] }).ToList();
            _settings = settings;
            SavedGames.Current = settings.SavedGames;
            _lengths = lengths;
            _areas = areas;
        }

        #region The map

        /// <summary>The whole ROM without gaps.</summary>
        public static List<StorageRegion> Read(byte[] data, int header)
        {
            int length = data.Length - header;
            var known = _areas.Concat(FindTexts()).Concat(FindListed(data, header)).Concat(MapBackgrounds.FindParts(data, header)).Concat(FindMoved(data, header)).ToList();
            foreach (var region in known.Where(r => r.State == StorageState.Used && r.Address < ExpandedStorage.NormalSize && r.Length > 1 && r.End <= length && IsFilled(data, header, r.Address, r.Length, 0xFF)))
            {
                region.State = StorageState.MaybeFree;
                region.Description = "This belongs to the game, but every byte of it is FF, so there is nothing in it.";
            }
            return StorageMap.Create(length, known.Concat(FindOldLevels(data, header)).Concat(FindAdded(data, header)), gap => DescribeGap(data, header, gap));
        }

        /// <summary>The names of the texts. Each one goes to the next one, or to the end of its area.</summary>
        private static IEnumerable<StorageRegion> FindTexts()
        {
            var texts = _areas.Where(a => a.Kind == TextKind).ToList();
            foreach (string list in new[] { "Dialogues", "Descriptions" })
            {
                string key = "TextEditor." + list;
                var items = Items(key).Where(i => i.Address < ExpandedStorage.NormalSize).OrderBy(i => i.Address).ToList();
                for (int i = 0; i < items.Count; i++)
                {
                    int start = items[i].Address, next = i + 1 < items.Count ? items[i + 1].Address : int.MaxValue;
                    var area = texts.FirstOrDefault(a => start >= a.Address && start < a.End);
                    if (area != null && next > start) yield return Create(start, Math.Min(next, area.End) - start, TextKind, $"{(list == "Dialogues" ? "Dialogue" : "Description")}: {items[i].Name}", () => EditLink.Open(key, items[i].Index));
                }
            }
        }

        private sealed class Item
        {
            public int Index, Address;
            public string Name;
        }

        /// <summary>The entries of a list with their addresses in the open ROM.</summary>
        private static IEnumerable<Item> Items(string key)
        {
            var list = DefinitionCatalog.Find(key);
            if (list == null) return new Item[0];
            int offset = (list as IDefinitionFile)?.TableOffset ?? 0;
            return list.Items.Where(i => i.Address != null).Select(i => new Item { Index = i.Index, Address = offset + i.Address.Value, Name = i.Name });
        }

        /// <summary>Graphics and palettes from the lists of the editor.</summary>
        private static IEnumerable<StorageRegion> FindListed(byte[] data, int header)
        {
            foreach (var page in Pages.Where(p => p.List != null && DefinitionCatalog.Find(p.List) is IDefinitionFile))
            {
                bool isPalette = page.List.StartsWith("PaletteEditor."), isSprite = page.List.StartsWith("SpriteEditor.");
                if (!isPalette && !isSprite) continue;
                foreach (var group in Items(page.List).Where(i => i.Address < ExpandedStorage.NormalSize).GroupBy(i => i.Address))
                {
                    int length = isPalette ? page.List.EndsWith(".System") ? SmallPaletteLength : PaletteLength : _lengths.TryGetValue(group.Key, out int known) ? known : 0;
                    var first = group.First();
                    // Somebody has moved this one inside of the original area.
                    if (length == 0) length = CharacterSheets.Block(data, header, group.Key)?.CompressedLength ?? 0;
                    yield return Create(group.Key, length, isPalette ? PaletteKind : GraphicsKind, $"{page.Section}: {page.Title}, {string.Join(", ", group.Select(i => i.Name).Distinct())}", () => EditLink.Open(page.List, first.Index));
                }
            }
        }

        /// <summary>What was in the original area before it was moved. The table of the ROM knows it.</summary>
        private static IEnumerable<StorageRegion> FindMoved(byte[] data, int header)
        {
            var table = AddressBook.ReadTable(data, header);
            if (table == null) yield break;
            foreach (var module in table.Modules)
            {
                string kind = KindOf(AddressBook.KeyOf(module.Key));
                if (kind != GraphicsKind) continue;
                foreach (var entry in module.Value.Where(e => e.Original < ExpandedStorage.NormalSize && _lengths.ContainsKey(e.Original)))
                    yield return new StorageRegion
                    {
                        Address = entry.Original, Length = _lengths[entry.Original], Kind = kind, State = StorageState.MaybeFree, Name = "Old place of: " + AddressBook.NameOf(module.Key),
                        Description = $"These graphics were moved to {HexConvert.ToAddress(entry.Blocks[0].Address)}. The ones here are only needed when something else still uses them."
                    };
            }
        }

        private const string LevelArea = "Level tables of the characters";

        /// <summary>Where level tables were before they got longer. In the middle of them is something else, which the areas know.</summary>
        private static IEnumerable<StorageRegion> FindOldLevels(byte[] data, int header)
        {
            foreach (var place in LevelTables.FindOldPlaces(data, header))
                foreach (var area in _areas.Where(a => a.Name == LevelArea && a.Address < place.Address + place.Length && a.End > place.Address))
                {
                    int start = Math.Max(area.Address, place.Address);
                    yield return new StorageRegion
                    {
                        Address = start, Length = Math.Min(area.End, place.Address + place.Length) - start, Kind = TableKind, State = StorageState.Free, Name = "Old place of a level table",
                        Description = "This level table was moved, so the game does not read the values here anymore. Longer level tables can be here. After that, this table cannot get its original values back when it is removed and created again."
                    };
                }
        }

        /// <summary>Everything in this bank where level tables can be, without the ones which were taken out before.</summary>
        /// <param name="originals">The original places of the tables which will be somewhere else.</param>
        public static List<MemoryChunk> FindLevelPlaces(RomWorkspace work, int bank, IReadOnlyCollection<MemoryChunk> originals)
        {
            var old = originals.SelectMany(o => _areas.Where(a => a.Name == LevelArea && a.Address < o.Address + o.Length && a.End > o.Address).Select(a => new MemoryChunk(Math.Max(a.Address, o.Address), Math.Min(a.End, o.Address + o.Length) - Math.Max(a.Address, o.Address))))
                .Where(o => !IsAdded(work.Data, work.Header, o.Address, o.Length));
            var chunks = FindPlaces(work, Read(work.Data, work.Header), 1, bank).Where(r => r.State == StorageState.Free).Select(r => new MemoryChunk(r.Address, r.Length)).Concat(old).OrderBy(c => c.Address).ThenByDescending(c => c.Length).ToList();
            var result = new List<MemoryChunk>();
            foreach (var chunk in chunks)
            {
                var last = result.LastOrDefault();
                if (last == null || chunk.Address > last.Address + last.Length) result.Add(chunk);
                else if (chunk.Address + chunk.Length > last.Address + last.Length) result[result.Count - 1] = new MemoryChunk(last.Address, chunk.Address + chunk.Length - last.Address);
            }
            return result;
        }

        /// <summary>True when something of the editor is here.</summary>
        public static bool IsAdded(byte[] data, int header, int address, int size)
        {
            bool Overlaps(int start, int length) => start < address + size && start + length > address;
            foreach (var option in GameOption.Movable)
                if (option.FindBlock(data, header) is int block && block >= 0 && block < ExpandedStorage.NormalSize)
                {
                    var space = RoutineBlock.FindSpace(data, header, block);
                    if (Overlaps(space.Address, space.Length)) return true;
                }
            return AddressBook.FindLayout(data, header) is AddressTableLayout layout && Overlaps(layout.Header, layout.End - layout.Header) || AddressBook.ReadTable(data, header)?.Blocks.Any(b => Overlaps(b.Address, b.Length)) == true;
        }

        /// <summary>A bank with things which can only be there. Everything else should go somewhere else first.</summary>
        public static bool IsNeeded(int address) => TextStorage.HasTexts(address) || LevelTables.IsInBank(address);

        /// <summary>Everything which the editor has put into the ROM.</summary>
        private static IEnumerable<StorageRegion> FindAdded(byte[] data, int header)
        {
            foreach (var option in GameOption.Movable)
                if (option.FindBlock(data, header) is int block && block >= 0 && block < ExpandedStorage.NormalSize)
                {
                    var space = RoutineBlock.FindSpace(data, header, block);
                    yield return Create(space.Address, space.Length, EditorKind, option.Title, null);
                }
            var table = AddressBook.ReadTable(data, header);
            if (table == null) yield break;
            var layout = AddressBook.FindLayout(data, header);
            yield return Create(layout.Header, layout.End - layout.Header, EditorKind, "Table of what the editor has added", null);
            foreach (var module in table.Modules)
                foreach (var entry in module.Value)
                    foreach (var part in entry.Blocks)
                    {
                        string name = AddressBook.NameOf(module.Key) ?? $"Module {module.Key}", list = AddressBook.KeyOf(module.Key);
                        var item = list == null ? null : Items(list).FirstOrDefault(i => i.Address == part.Address);
                        var region = Create(part.Address, part.Length, KindOf(list), item == null ? name : $"{name}: {item.Name}", item == null ? (Action)null : () => EditLink.Open(list, item.Index));
                        region.Description = entry.Original == AddressEntry.Unknown ? null : $"Was at {HexConvert.ToAddress(entry.Original)} in the original game.";
                        yield return region;
                    }
        }

        private static string KindOf(string module) => _settings.Modules.FirstOrDefault(m => m.Value.Contains(module)).Key ?? EditorKind;

        private static StorageRegion Create(int address, int length, string kind, string name, Action open) =>
            new StorageRegion { Address = address, Length = length, Kind = kind, Name = name, Open = open };

        private static bool IsFilled(byte[] data, int header, int address, int length, byte fill)
        {
            for (int i = 0; i < length; i++)
                if (data[header + address + i] != fill) return false;
            return true;
        }

        /// <summary>What nobody knows is either empty or somebody else's.</summary>
        private static IEnumerable<StorageRegion> DescribeGap(byte[] data, int header, MemoryChunk gap)
        {
            const int cartridgeHeader = 0x7FC0;
            int at = gap.Address, end = gap.Address + gap.Length;
            bool isExpanded = ExpandedStorage.IsEnabled(RomDocument.Current);
            StorageRegion Unknown(int start, int stop) => new StorageRegion
            {
                Address = start, Length = stop - start, Kind = UnknownKind, Name = "Not identified",
                Description = start < ExpandedStorage.NormalSize ? "There is something here, but the editor does not know what. Treat it as used." : "There is something in the expanded storage which is not in the table of the editor. Another tool may have put it there."
            };
            foreach (var chunk in FindEmpty(data, header, at, end))
            {
                if (chunk.Address > at) yield return Unknown(at, chunk.Address);
                at = chunk.Address + chunk.Length;
                bool isNew = chunk.Address >= ExpandedStorage.NormalSize;
                // The game fills what it does not use with FF, up to the end of a bank or the header of the cartridge.
                bool isTail = data[header + chunk.Address] == 0xFF && ((at & 0x7FFF) == 0 || at == cartridgeHeader || at == HeaderStart);
                bool isFree = isNew ? isExpanded && chunk.Address >= AddressBook.Layout.End : isTail;
                yield return new StorageRegion
                {
                    Address = chunk.Address, Length = chunk.Length, Kind = UnknownKind, State = isFree ? StorageState.Free : StorageState.MaybeFree, Name = isFree ? "Free" : "Maybe free",
                    Description = isNew ? "Empty, and nothing in the table of the editor is here." : isTail ? "The unused end of a bank. The game fills these with FF."
                        : $"Only {data[header + chunk.Address]:X2} here. It looks empty, but it can also be data with the same bytes, such as colors or empty tiles."
                };
            }
            if (at < end) yield return Unknown(at, end);
        }

        /// <summary>Long runs of 00 or FF. The first bytes can still belong to what is in front of them.</summary>
        private static IEnumerable<MemoryChunk> FindEmpty(byte[] data, int header, int start, int end)
        {
            const int shortest = 32, guard = 2, bank = 0x8000;
            for (int i = start; i < end;)
            {
                byte fill = data[header + i];
                int stop = i + 1;
                // Every bank by itself, because nothing can go over its end.
                int limit = Math.Min(end, (i / bank + 1) * bank);
                while (stop < limit && data[header + stop] == fill) stop++;
                if ((fill == 0 || fill == 0xFF) && stop - i >= shortest)
                {
                    int first = i == start || i % bank == 0 ? i : i + guard;
                    yield return new MemoryChunk(first, stop - first);
                }
                i = stop;
            }
        }

        #endregion

        #region Places for routines

        /// <returns>Why nothing can be here, or null.</returns>
        public static string Check(RomWorkspace work, int address, int size, int bank = -1)
        {
            var layout = GameAddress.Layout;
            if (bank >= 0 && (address < bank || address >= layout.FindBankEnd(bank))) return $"The game only finds this in the bank from {HexConvert.ToAddress(bank)} to {HexConvert.ToAddress(layout.FindBankEnd(bank) - 1)}.";
            if (address < 0 || address + size > work.Data.Length - work.Header) return "This is behind the end of the ROM.";
            if (address >= ExpandedStorage.NormalSize && !ExpandedStorage.IsEnabled(RomDocument.Current)) return "This is behind the end of the original ROM, which the game does not read.";
            if (layout.Limit > 0 && address + size > layout.Limit) return "The game cannot read this address.";
            int bankEnd = layout.FindBankEnd(address);
            if (address + size > bankEnd) return $"It has to be in one bank. There are only {bankEnd - address:N0} bytes up to the end of this one, and {size:N0} are needed.";
            if (address < HeaderEnd && address + size > HeaderStart) return "The header of the cartridge is here.";
            if (address >= ExpandedStorage.NormalSize && address < AddressBook.Layout.End) return "The table of the editor is here.";
            if (AddressBook.FindLayout(work.Data, work.Header) is AddressTableLayout table && address < table.End && address + size > table.Header) return "The table of the editor is here.";
            return AddressBook.ReadTable(work.Data, work.Header)?.Blocks.Any(b => address < b.Address + b.Length && address + size > b.Address) == true ? "Something which the editor has added is here." : null;
        }

        public static bool IsEmpty(RomWorkspace work, int address, int size) => IsFilled(work.Data, work.Header, address, size, 0xFF);

        /// <param name="bank">The start of the only bank which is good, or -1 for all of them.</param>
        /// <summary>Places which are large enough, the safest ones first. Free regions next to each other count as one.</summary>
        public static List<StorageRegion> FindPlaces(RomWorkspace work, IReadOnlyList<StorageRegion> regions, int size, int bank = -1)
        {
            var result = new List<StorageRegion>();
            var layout = GameAddress.Layout;
            foreach (var isSure in new[] { true, false })
                for (int i = 0; i < regions.Count; i++)
                {
                    bool Fits(StorageRegion r) => isSure ? r.State == StorageState.Free : r.State != StorageState.Used;
                    if (!Fits(regions[i])) continue;
                    int start = i;
                    while (i + 1 < regions.Count && Fits(regions[i + 1])) i++;
                    var part = regions.Skip(start).Take(i - start + 1).ToList();
                    if (!isSure && part.All(r => r.State == StorageState.Free)) continue;
                    for (int at = part[0].Address, end = part.Last().End; at < end; at = layout.FindBankEnd(at))
                    {
                        int stop = Math.Min(end, layout.FindBankEnd(at));
                        if (stop - at < size || Check(work, at, size, bank) != null) continue;
                        result.Add(new StorageRegion
                        {
                            Address = at, Length = stop - at, State = isSure ? StorageState.Free : StorageState.MaybeFree, Name = isSure ? "Free" : "Maybe free",
                            Description = string.Join(" ", part.Where(r => r.Address < stop && r.End > at).Select(r => r.Name == "Maybe free" || r.Name == "Free" ? r.Description : r.Name + ".").Distinct())
                        });
                    }
                }
            return result.OrderBy(r => r.State == StorageState.Free ? 0 : 1).ThenBy(r => r.Address >= ExpandedStorage.NormalSize ? 0 : 1).ThenBy(r => r.Address).ToList();
        }

        /// <summary>Fills a part of the original area with FF, so that something else can be there.</summary>
        public static void Clear(IChangeSource source, StorageRegion region)
        {
            var rom = RomDocument.Current;
            rom.Write(source, rom.HeaderSize + region.Address, Enumerable.Repeat((byte)0xFF, region.Length).ToArray());
        }

        /// <summary>Only for data. The game stops without its program, and lists with addresses lead everywhere.</summary>
        public static bool CanClear(StorageRegion region) => region.State != StorageState.Free && region.End <= ExpandedStorage.NormalSize && (region.Kind == GraphicsKind || region.Kind == "Maps" || region.Kind == PaletteKind)
            && !(region.State == StorageState.MaybeFree && IsFilled(RomDocument.Current.Data, RomDocument.Current.HeaderSize, region.Address, region.Length, 0xFF));

        #endregion
    }
}
