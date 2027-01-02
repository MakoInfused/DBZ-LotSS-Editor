using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// What the memory of the cartridge is used for, in which the game saves. The ROM has the size of it and the place of every saved game. What a saved game
    /// consists of is in StorageMap.json, because that is fixed in the program. This describes how it is laid out, and does not read any saved game.
    /// </summary>
    internal static class SavedGames
    {
        /// <summary>The kind of the copies, which are shown as a whole.</summary>
        public const string CopyKind = "Save.Copy", FreeKind = "";

        internal sealed class Settings
        {
            /// <summary>Where the ROM has the size, as in the header of a cartridge: 3 for 8 KB, 5 for 32 KB.</summary>
            public string SizeCode { get; set; }

            /// <summary>Where the program has the start of each saved game, the distance to its copy, and the length without the last byte.</summary>
            public string Slots { get; set; }
            public int SlotCount { get; set; }
            public string CopyDistance { get; set; }
            public string LastByte { get; set; }
            public string CharacterLength { get; set; }
            public List<StoragePlaces.Kind> Kinds { get; set; }

            /// <summary>Where the routine for new characters saves them, in front of the saved games and behind them.</summary>
            public NewCharacterPlaces NewCharacters { get; set; }

            /// <summary>Start, end, kind, name and description. Without a kind, nothing known uses it. The sixth is the option which it belongs to.</summary>
            public List<string[]> Areas { get; set; }

            public bool IsValid => SizeCode != null && Slots != null && SlotCount > 0 && CopyDistance != null && LastByte != null && CharacterLength != null && Kinds != null && NewCharacters != null
                && Areas != null && Areas.All(a => a.Length >= 5);
        }

        internal sealed class NewCharacterPlaces
        {
            /// <summary>The first saved game, the way to the next one, and the way to the copy.</summary>
            public string Address { get; set; }
            public string Distance { get; set; }
            public string CopyDistance { get; set; }
            public int CharacterLength { get; set; }
            public int Count { get; set; }
            public int SumLength { get; set; }
        }

        /// <summary>A saved game or its copy.</summary>
        internal sealed class Slot
        {
            public int Number, Address, Length;
            public bool IsCopy;
            public string Name => IsCopy ? $"Copy of saved game {Number}" : $"Saved game {Number}";
        }

        private const string CharacterKind = "Save.Characters", CheckKind = "Save.Check", Names = "DataEditor.Characters";
        internal static Settings Current { get; set; }
        public static IReadOnlyList<StoragePlaces.Kind> Kinds => Current.Kinds;

        private static int At(string address) => RomDocument.Current.HeaderSize + HexConvert.ToInt(address);
        private static int Word(string address) => CharacterSheets.U16(RomDocument.Current.Data, At(address));

        /// <summary>In bytes. 0 when the cartridge has none.</summary>
        public static int Size
        {
            get
            {
                var rom = RomDocument.Current;
                int code = rom.CanRead(At(Current.SizeCode), 1) ? rom.Data[At(Current.SizeCode)] : 0;
                // No cartridge has more than 128 KB, so anything else is damaged.
                return code == 0 || code > 7 ? 0 : 0x400 << code;
            }
        }

        public static List<Slot> FindSlots()
        {
            int length = Word(Current.LastByte) + 1, distance = Word(Current.CopyDistance);
            return Enumerable.Range(0, Current.SlotCount).SelectMany(i =>
            {
                int address = CharacterSheets.U16(RomDocument.Current.Data, At(Current.Slots) + i * 2);
                return new[] { new Slot { Number = i + 1, Address = address, Length = length }, new Slot { Number = i + 1, Address = address + distance, Length = length, IsCopy = true } };
            }).OrderBy(s => s.Address).ToList();
        }

        /// <summary>The whole memory without gaps.</summary>
        public static List<StorageRegion> Read() => StorageMap.Create(Size, FindSlots().SelectMany<Slot, StorageRegion>(s => s.IsCopy ? new[]
            {
                new StorageRegion
                {
                    Address = s.Address, Length = s.Length, Kind = CopyKind, Name = s.Name,
                    Description = "The game writes every saved game twice. When the sum of the first one is wrong, for example because the console was turned off while saving, it takes this one."
                }
            } : ReadSlot(s)).Concat(ReadNewCharacters()),
            gap => new[] { new StorageRegion { Address = gap.Address, Length = gap.Length, Kind = FreeKind, State = StorageState.Free, Name = "Free", Description = "No saved game is here, and the game does not use it for anything else." } });

        /// <summary>The characters which were added have places of their own, because there is no room for them in a saved game.</summary>
        private static IEnumerable<StorageRegion> ReadNewCharacters()
        {
            if (!GameOption.NewCharacters.IsOn) yield break;
            var places = Current.NewCharacters;
            var characters = DefinitionCatalog.Find(Names).Items;
            for (int slot = 0; slot < Current.SlotCount; slot++)
            {
                int start = HexConvert.ToInt(places.Address) + slot * HexConvert.ToInt(places.Distance), length = places.CharacterLength;
                for (int i = 0; i < places.Count; i++)
                {
                    int number = NewCharacters.First + i;
                    bool isThere = number < characters.Count;
                    yield return new StorageRegion
                    {
                        Address = start + i * length, Length = length, Kind = CharacterKind, Name = $"{(isThere ? characters[number].Name : "Place for a new character")} in saved game {slot + 1}",
                        Description = $"What the game needs to know about a character who was added, with {length} bytes.", Open = isThere ? () => HexTools.Wpf.EditLink.Open(Names, number) : (Action)null
                    };
                }
                yield return new StorageRegion { Address = start + places.Count * length, Length = places.SumLength, Kind = CheckKind, Name = $"Sum of the new characters in saved game {slot + 1}", Description = "It also contains the sum of the saved game, so that both belong together. If it is wrong, the copy is used." };
                yield return new StorageRegion { Address = start + HexConvert.ToInt(places.CopyDistance), Length = places.Count * length + places.SumLength, Kind = CopyKind, Name = $"Copy of the new characters in saved game {slot + 1}", Description = "Used when the sum of the first one is wrong." };
            }
        }

        /// <summary>The parts of one saved game.</summary>
        public static List<StorageRegion> ReadSlot(Slot slot)
        {
            var parts = new List<StorageRegion>();
            foreach (var area in Current.Areas)
            {
                int start = HexConvert.ToInt(area[0]), end = Math.Min(HexConvert.ToInt(area[1]), slot.Length);
                string kind = area[2], name = area[3], description = area[4];
                if (area.Length > 5 && !GameOption.IsActive(area[5])) kind = FreeKind;
                if (kind == CharacterKind)
                {
                    var characters = DefinitionCatalog.Find(Names).Items;
                    int length = HexConvert.ToInt(Current.CharacterLength);
                    for (int i = 0; start + i * length < end; i++)
                    {
                        int number = i;
                        parts.Add(new StorageRegion
                        {
                            Address = slot.Address + start + i * length, Length = length, Kind = kind, Name = i < characters.Count ? characters[i].Name : name, Description = description,
                            Open = () => HexTools.Wpf.EditLink.Open(Names, number)
                        });
                    }
                    continue;
                }
                parts.Add(new StorageRegion
                {
                    Address = slot.Address + start, Length = end - start, Kind = kind, State = kind == FreeKind ? StorageState.MaybeFree : StorageState.Used, Name = kind == FreeKind ? "Maybe free" : name,
                    Description = kind == FreeKind ? "This is saved, but nothing known uses it." : description
                });
            }
            return parts;
        }
    }
}
