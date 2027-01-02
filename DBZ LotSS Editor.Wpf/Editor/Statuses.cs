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
    /// <summary>A number in the program which belongs to a status. It can be in several places.</summary>
    internal sealed class StatusValue
    {
        public string Name { get; set; }
        public string ToolTip { get; set; }
        public List<string> Addresses { get; set; }

        /// <summary>Bits which are always there and not part of the number.</summary>
        public string Flags { get; set; } = "0x00";
        public int Minimum { get; set; }
        public int Maximum { get; set; } = 0xFF;

        /// <summary>Null when the program is not the one of the game there.</summary>
        public int? Read()
        {
            var rom = RomDocument.Current;
            if (!rom.IsOpen) return null;
            var numbers = Addresses.Select(a => rom.HeaderSize + HexConvert.ToInt(a)).Select(at => rom.CanRead(at, 1) ? (int)rom.Data[at] : -1).Distinct().ToList();
            int flags = HexConvert.ToInt(Flags), number = numbers[0] & ~flags;
            return numbers.Count == 1 && numbers[0] >= 0 && (numbers[0] & flags) == flags && number >= Minimum && number <= Maximum ? number : (int?)null;
        }

        public void Write(IChangeSource source, int number) => RomDocument.Current.Group(source, rom =>
        {
            foreach (string address in Addresses) rom.Write(source, rom.HeaderSize + HexConvert.ToInt(address), new[] { (byte)(HexConvert.ToInt(Flags) | number) });
        });
    }

    /// <summary>A state of a battler which the game shows with an icon.</summary>
    internal sealed class Status
    {
        public string Name { get; set; }

        /// <summary>Where the program has the tile and its attributes: 10 bits for the number, 3 for the palette, and one to be in front.</summary>
        public string Icon { get; set; }
        public string Description { get; set; }

        /// <summary>The effect of the skills which cause it, by its name in DataEditor_Skills.json.</summary>
        public string Effect { get; set; }

        /// <summary>More effects which cause it.</summary>
        public List<string> MoreEffects { get; set; } = new List<string>();

        /// <summary>What else causes it, when that is a part of the program.</summary>
        public string Cause { get; set; }

        /// <summary>The names of the commands of the items which cause it.</summary>
        public List<string> ItemSteps { get; set; } = new List<string>();
        public List<StatusValue> Values { get; set; } = new List<StatusValue>();
    }

    /// <summary>Another small picture of the menus.</summary>
    internal sealed class MenuIcon
    {
        public string Name { get; set; }
        public string Tile { get; set; }
        public int Palette { get; set; }
    }

    /// <summary>The icons of the game and what the statuses behind them do. Everything is in Statuses.json.</summary>
    internal static class Statuses
    {
        public const string FileName = "Statuses.json", ListName = "Statuses";
        public const int Tiles = 0x180, PaletteCount = 8;
        private const int TileBits = 0x3FF, PaletteShift = 10;

        private sealed class Settings
        {
            public string Palettes { get; set; }
            public List<Status> Statuses { get; set; }
            public List<MenuIcon> Icons { get; set; }
        }

        private static Settings _settings;
        public static IReadOnlyList<Status> All => _settings.Statuses;
        public static IReadOnlyList<MenuIcon> Icons => _settings.Icons;

        /// <returns>What is wrong with the file, or null.</returns>
        public static string Load(string path, byte[] builtIn)
        {
            string problem = null;
            try
            {
                if (File.Exists(path))
                {
                    _settings = Parse(File.ReadAllBytes(path));
                    return null;
                }
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException || ex is FormatException)
            {
                problem = $"{FileName}: {ex.Message}";
            }
            _settings = Parse(builtIn);
            return problem;
        }

        private static Settings Parse(byte[] content)
        {
            var settings = JsonConvert.DeserializeObject<Settings>(Encoding.UTF8.GetString(content).TrimStart('\uFEFF'));
            if (settings?.Statuses == null || settings.Palettes == null || settings.Statuses.Any(s => s.Name == null || s.Icon == null || s.Values.Any(v => v.Addresses == null || v.Addresses.Count == 0)))
                throw new FormatException("A status is not complete.");
            settings.Icons = settings.Icons ?? new List<MenuIcon>();
            // Reports wrong numbers now and not when they are needed.
            foreach (string number in settings.Statuses.Select(s => s.Icon).Concat(settings.Statuses.SelectMany(s => s.Values).SelectMany(v => v.Addresses.Concat(new[] { v.Flags })))
                .Concat(settings.Icons.Select(i => i.Tile)).Concat(new[] { settings.Palettes })) HexConvert.ToInt(number);
            return settings;
        }

        public static int PaletteAt(int number) => HexConvert.ToInt(_settings.Palettes) + number * 8;

        private static int Word(Status status)
        {
            var rom = RomDocument.Current;
            int at = rom.HeaderSize + HexConvert.ToInt(status.Icon);
            return rom.CanRead(at, 2) ? rom.Data[at] | rom.Data[at + 1] << 8 : 0;
        }

        public static int ReadTile(Status status) => Word(status) & TileBits;
        public static int ReadPalette(Status status) => Word(status) >> PaletteShift & PaletteCount - 1;

        public static void WriteIcon(IChangeSource source, Status status, int tile, int palette)
        {
            var rom = RomDocument.Current;
            int word = Word(status) & ~(TileBits | PaletteCount - 1 << PaletteShift) | tile | palette << PaletteShift;
            if (word != Word(status)) rom.Write(source, rom.HeaderSize + HexConvert.ToInt(status.Icon), HexConvert.WriteNumber(word, 2, Endian.Little));
        }

        /// <summary>Lets an image show one tile of the menu graphics. On a page whose record is these graphics, the image starts there already.</summary>
        public static void Show(HexImage image, int tile, int palette, int recordOffset = 0)
        {
            var rom = RomDocument.Current;
            image.Picture.Encoding = TileEncoding.Planar2Bpp;
            image.SheetHeight = Tiles / 16 * 8;
            if (rom.IsOpen)
            {
                image.Offset = GameText.FindFont(rom, out bool isCompressed) - rom.HeaderSize - recordOffset;
                image.Picture.Compression = isCompressed ? Lz77Rle.Format : null;
            }
            image.Picture.PaletteOffset = PaletteAt(palette);
            image.Parts.Clear();
            // A damaged ROM can have any number here.
            if (tile >= Tiles) tile = 0;
            image.Parts.Add(new SpritePart { SourceX = tile % 16, SourceY = tile / 16, Width = 1, Height = 1 });
            image.Reload();
        }

        /// <summary>The skills and items which cause a status, with the pages where that can be changed.</summary>
        public static List<Reference> FindSources(Status status)
        {
            var result = new List<Reference>();
            if (!RomDocument.Current.IsOpen) return result;
            foreach (var skill in DefinitionCatalog.Find("Skills").Items)
            {
                var boost = SkillBoost.Read(skill.Index);
                var original = boost.OriginalOf is int other ? SkillSlots.FindEffect(other) : boost.IsWithoutOriginal ? null : SkillSlots.FindEffect(skill.Index);
                bool isAdded = status.Effect == "Stun" && boost.StunChance > 0 || status.Effect == "More battle power" && (boost.Percent > 0 || boost.Points > 0);
                void Add(string effect, string kind) => result.Add(new Reference { Name = $"Skill {skill.Index:X2}: {skill.Name}, effect “{effect}”{kind}", Open = () => Pages.SkillsPage.OpenEffect(skill.Index, effect) });
                if (original != null && (original.Name == status.Effect || status.MoreEffects.Contains(original.Name))) Add(original.Name, "");
                if (isAdded) Add(status.Effect, " (added)");
            }
            if (status.ItemSteps.Count > 0 && ItemScripts.Library.Program is ScriptProgram program)
                foreach (var entry in program.Entries.Where(e => e.Start?.Home != null))
                {
                    var lines = program.Lines.Where(l => l.Home == entry.Start.Home).ToList();
                    for (int i = 0; i < lines.Count; i++)
                    {
                        var line = lines[i];
                        if (line.Command != null && status.ItemSteps.Contains(line.Command.Name))
                            result.Add(new Reference { Name = $"Item {entry.Index:X2}: {ItemScripts.Name(entry.Index)}, script, command {i + 1} “{line.Command.Name}”", Open = () => Pages.ItemsPage.OpenCommand(entry.Index, line.Address) });
                    }
                }
            return result;
        }
    }
}
