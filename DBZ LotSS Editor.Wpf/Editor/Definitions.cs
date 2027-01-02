using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using HexTools.Core;
using Newtonsoft.Json;

namespace DBZ_LotSS_Editor
{
    public sealed class CharacterItem : DefinitionItem
    {
        /// <summary>The addresses of the sprites which show this character on the maps, like in the list of these sprites. The game has no such table.</summary>
        [JsonProperty(Order = 6, NullValueHandling = NullValueHandling.Ignore)] public List<string> MapSprites { get; set; }
    }

    /// <summary>A part of a table of pointers to frames, which show the tiles of a sheet.</summary>
    public sealed class FrameList
    {
        /// <summary>Where the first of the 16 bit pointers is.</summary>
        public string Offset { get; set; }
        public int Count { get; set; }

        /// <summary>For all of the frames. They get a number behind it.</summary>
        public string Name { get; set; }

        /// <summary>Names which the user gave to single frames, by their place in the list.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public SortedDictionary<int, string> Names { get; set; }
    }

    public sealed class SpriteItem : DefinitionItem
    {
        public string Palette { get; set; }

        /// <summary>The list with the palettes of this sprite, when it is not the usual one: the name of a PaletteEditor file.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string PaletteList { get; set; }

        /// <summary>Set when the game does not use the battle palette for this sprite. Shown to the user, who cannot change it then.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public string FixedPalette { get; set; }

        /// <summary>The addresses of the palettes which the game uses instead. The user can edit these with the battler.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public List<string> FixedPalettes { get; set; }

        /// <summary>For a battle sprite which was added: the number of the original one which it was made from. It has the same size and the same kind of poses.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public int? Like { get; set; }

        /// <summary>Height of the tile sheet in pixels. Not used for battlers, whose graphics are found with their poses.</summary>
        public int Size { get; set; }

        /// <summary>False for graphics which are stored without compression.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public bool? Compressed { get; set; }

        /// <summary>True for the entry of the system sprites which has the letters of the messages. The text preview uses it.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public bool? TextFont { get; set; }

        /// <summary>Where the game keeps the assembly of the map characters.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public List<FrameList> Frames { get; set; }

        /// <summary>Names which the user gave to poses, by the number or name they have without it.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public SortedDictionary<string, string> PoseNames { get; set; }

        /// <summary>Size of a frame in tiles, for the sprites whose assembly is not known. Not part of the game.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public int? FrameWidth { get; set; }
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public int? FrameHeight { get; set; }

        /// <summary>The tiles of a frame follow each other, instead of being a rectangle on the sheet.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public bool? FrameInOrder { get; set; }
    }

    /// <summary>A palette of a playable character on the maps.</summary>
    public sealed class PlayerPaletteItem : DefinitionItem
    {
        /// <summary>How the character can get a palette which nobody else uses. Null when that is not possible.</summary>
        [JsonProperty(NullValueHandling = NullValueHandling.Ignore)] public OwnPaletteItem OwnPalette { get; set; }
    }

    public sealed class OwnPaletteItem
    {
        /// <summary>The palette to use instead, which has to be in the same set. In the same bank as the addresses of the list.</summary>
        public string Offset { get; set; }

        /// <summary>Another copy of the shared palette, for the colors of the others.</summary>
        public string SharedCopy { get; set; }

        /// <summary>The others with this palette, which get one of their maps instead.</summary>
        public List<MovedPalette> Moved { get; set; }

        /// <summary>Where the program loads the palette by itself for one scene, and the sets of sheets and palettes of the scene.</summary>
        public string SceneLoad { get; set; }
        public string SceneSet { get; set; }
        public string ScenePalettes { get; set; }
    }

    public sealed class MovedPalette
    {
        /// <summary>The number of the sheet in the table of the game, and which of the eight palettes it gets.</summary>
        public string Sheet { get; set; }
        public string Row { get; set; }
    }

    public sealed class PortraitItem : DefinitionItem
    {
        public string Palette1 { get; set; }
        public string Palette2 { get; set; }
    }

    /// <summary>
    /// Everything the editor knows about the ROM layout besides the pages. Files are in the Resources folder next to the program.
    /// Names are used by the ItemSource and Definition attributes in XAML.
    /// </summary>
    public static class Definitions
    {
        public static string Folder { get; } = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Resources");
        public static string FontTablePath => Path.Combine(Folder, "FontTable.tbl");

        public static DefinitionFile<CharacterItem> Characters { get; private set; }
        public static DefinitionFile<PortraitItem> Portraits { get; private set; }
        public static BattlerActionLayout BattlerActions { get; private set; }

        /// <summary>Problems found while loading, to be shown to the user.</summary>
        public static List<string> Errors { get; } = new List<string>();

        public static void Load()
        {
            string problem = GameLayout.Load(Path.Combine(Folder, GameLayout.FileName), Resource(GameLayout.FileName));
            if (problem != null) Errors.Add(problem);
            RomDocument.Current.ExpectedLayout = GameAddress.Default;
            problem = TextButtons.Load(Path.Combine(Folder, TextButtons.FileName), Resource(TextButtons.FileName));
            if (problem != null) Errors.Add(problem);

            problem = TextStorage.Load(Path.Combine(Folder, TextStorage.FileName), Resource(TextStorage.FileName));
            if (problem != null) Errors.Add(problem);

            problem = Statuses.Load(Path.Combine(Folder, Statuses.FileName), Resource(Statuses.FileName));
            if (problem != null) Errors.Add(problem);
            DefinitionCatalog.Register(Statuses.ListName, new StaticItemSource(Statuses.All.Select(s => s.Name)));
            problem = StoragePlaces.Load(Path.Combine(Folder, StoragePlaces.FileName), Resource(StoragePlaces.FileName));
            if (problem != null) Errors.Add(problem);
            problem = GameTables.Load(Path.Combine(Folder, GameTables.FileName), Resource(GameTables.FileName));
            if (problem != null) Errors.Add(problem);
            foreach (var (name, title) in new[] { ("Shops", "shop"), ("Groups", "group"), (NewBattler.List, "battler"), (NewSkill.List, "skill"), (NewItem.List, "item") })
                DefinitionCatalog.Register(name, new GameList(name, title, ReadLines(name + ".txt")));

            var groups = (GameList)DefinitionCatalog.Find("Groups");
            groups.Remark = RandomBattles.NeverChosen;
            groups.HidesRemark = () => RandomBattles.HasAllGroups;
            ((GameList)DefinitionCatalog.Find(NewBattler.List)).Create = NewBattler.Create;
            ((GameList)DefinitionCatalog.Find(NewSkill.List)).Create = NewSkill.Create;
            var newItems = (GameList)DefinitionCatalog.Find(NewItem.List);
            newItems.Create = NewItem.Create;
            newItems.FirstNew = NewItem.FirstNew;
            DefinitionCatalog.Register(MessageTexts.Rows, new GameList(MessageTexts.Rows, "message", Enumerable.Repeat("", GameLayout.Get("BattleMessages.Count")))
            {
                Maximum = () => TextStorage.MaximumRows(MessageTexts.Rows),
                Create = (work, index, like) => TextStorage.CopyRow(work, MessageTexts.Rows, index, like),
                Delete = (work, index) => TextStorage.RemoveRow(work, MessageTexts.Rows, index)
            });
            // These portraits come behind the ones of the battlers and the items, in the same tables.
            var portraits = ReadLines("OtherPortraits.txt").ToList();
            int firstPortrait = GameTables.Find("OtherPortraits").Rows - portraits.Count;
            DefinitionCatalog.Register("OtherPortraits", new GameList("OtherPortraits", "portrait", portraits)
            {
                Maximum = () => GameTables.Find("OtherPortraits").Maximum - firstPortrait,
                Create = (work, index, like) => GameTables.WriteRow(work, "OtherPortraits", firstPortrait + index, firstPortrait + like)
            });
            // New ones have to be there for the texts too.
            DefinitionCatalog.Find("OtherPortraits").Changed += (s, e) => TextTable.Current.Added = DefinitionCatalog.Find("OtherPortraits").Items.Where(i => i.Enabled && i.Index >= portraits.Count)
                .GroupBy(i => i.Name).ToDictionary(g => PortraitCode << 8 | firstPortrait + g.First().Index, g => $"<{g.Key.Replace("<", "").Replace(">", "")}>");
            DefinitionCatalog.Register(DialogueTexts.Dialogues, new GameList(DialogueTexts.Dialogues, "dialogue", ReadLines("Dialogues.txt"))
            {
                Maximum = () => TextStorage.MaximumRows(DialogueTexts.Dialogues),
                Create = (work, index, like) => TextStorage.AddRow(work, DialogueTexts.Dialogues, index),
                Delete = (work, index) => TextStorage.RemoveRow(work, DialogueTexts.Dialogues, index)
            });

            foreach (string name in new[] { "Maps", MapLeaders.ListName, "CardSymbols", "Training" })
                DefinitionCatalog.Register(name, new StaticItemSource(ReadLines(name + ".txt")));

            DefinitionCatalog.Register(SoundSets.MusicList, new AudioList(false, Path.Combine(Folder, "AudioEditor_Music.json"), ReadLines(SoundSets.MusicList + ".txt")));
            DefinitionCatalog.Register(SoundSets.SoundList, new AudioList(true, Path.Combine(Folder, "AudioEditor_Sounds.json"), ReadLines(SoundSets.SoundList + ".txt")));

            // The rooms come behind the maps, like in the game.
            foreach (string name in new[] { MapBackgrounds.ListName, Pages.BackgroundPalettesPage.ListName })
                DefinitionCatalog.Register(name, new StaticItemSource(ReadLines("Maps.txt").Concat(ReadLines("Interiors.txt"))));

            foreach (string name in new[] { BattleBackgrounds.ListName, Pages.BattleBackgroundPalettesPage.ListName })
                DefinitionCatalog.Register(name, new StaticItemSource(ReadLines("BattleBackgrounds.txt")));

            // Everything a card is made of. The symbols go first, so that they have the same numbers as in their own list.
            DefinitionCatalog.Register(CardPoses.ListName, new StaticItemSource(ReadLines(CardPoses.Symbols + ".txt").Concat(ReadLines("CardParts.txt"))));

            Characters = File<CharacterItem>("DataEditor", "Characters");
            Portraits = File<PortraitItem>("SpriteEditor", "Portraits");
            foreach (string name in new[] { "System", "Characters", "Battlers", "Flyers", "Attacks" }) File<SpriteItem>("SpriteEditor", name);
            foreach (string name in new[] { "System", "Characters", "Portraits", "Battlers", "GreatApes", "Flyers", "Attacks" }) File<DefinitionItem>("PaletteEditor", name);
            foreach (string name in new[] { "Characters", "Battlers", "Skills", "Items", "Dialogues", "Descriptions" }) File<DefinitionItem>("TextEditor", name);
            DefinitionCatalog.Get(DialogueTexts.List).Addition = new DialogueTexts();
            DefinitionCatalog.Register(DialogueTexts.Choices, new ListPart(DefinitionCatalog.Find(DialogueTexts.List), i => i.Address < TextStorage.BankSize));
            DefinitionCatalog.Register(MessageTexts.MessageList, new MessageTexts(false));
            DefinitionCatalog.Register(MessageTexts.QuoteList, new MessageTexts(true));
            File<PlayerPaletteItem>("PaletteEditor", "Players");
            problem = SkillScripts.Load(Path.Combine(Folder, SkillScripts.FileName), Resource(SkillScripts.FileName));
            if (problem != null) Errors.Add(problem);
            problem = ItemScripts.Load(Path.Combine(Folder, ItemScripts.FileName), Resource(ItemScripts.FileName));
            if (problem != null) Errors.Add(problem);
            problem = AttackGraphics.Load(Path.Combine(Folder, AttackGraphics.FileName), Resource(AttackGraphics.FileName));
            if (problem != null) Errors.Add(problem);
            problem = SkillSlots.Load(Path.Combine(Folder, SkillSlots.FileName), Resource(SkillSlots.FileName));
            if (problem != null) Errors.Add(problem);

            problem = BattlerForms.Load(Path.Combine(Folder, BattlerForms.FileName), Resource(BattlerForms.FileName));
            if (problem != null) Errors.Add(problem);
            problem = HiddenSprites.Load(Path.Combine(Folder, HiddenSprites.FileName), Resource(HiddenSprites.FileName));
            if (problem != null) Errors.Add(problem);
            problem = GameOption.Load(Path.Combine(Folder, GameOption.FileName), Resource(GameOption.FileName));
            if (problem != null) Errors.Add(problem);
            Errors.AddRange(CommandRoutine.All.Select(r => r.Load(Path.Combine(Folder, r.FileName), Resource(r.FileName))).Where(p => p != null));
            problem = BattleBackgrounds.Load(Path.Combine(Folder, BattleBackgrounds.FileName), Resource(BattleBackgrounds.FileName));
            if (problem != null) Errors.Add(problem);
            problem = MapBackgrounds.Load(Path.Combine(Folder, MapBackgrounds.FileName), Resource(MapBackgrounds.FileName));
            if (problem != null) Errors.Add(problem);
            problem = PieceBanks.Load(Path.Combine(Folder, PieceBanks.FileName), Resource(PieceBanks.FileName));
            if (problem != null) Errors.Add(problem);
            problem = EnemyInfo.Load(Path.Combine(Folder, EnemyInfo.FileName), Resource(EnemyInfo.FileName));
            if (problem != null) Errors.Add(problem);
            problem = LevelTables.Load(Path.Combine(Folder, LevelTables.FileName), Resource(LevelTables.FileName));
            if (problem != null) Errors.Add(problem);
            problem = MusicChoice.Load(Path.Combine(Folder, MusicChoice.FileName), Resource(MusicChoice.FileName));
            if (problem != null) Errors.Add(problem);
            problem = SoundSets.Load(Path.Combine(Folder, SoundSets.FileName), Resource(SoundSets.FileName));
            if (problem != null) Errors.Add(problem);
            Errors.AddRange(AddressBook.Load(Folder, Resource));
            BattlerActions = LoadBattlerActions();
            LoadFontTable();
        }

        private static DefinitionFile<T> File<T>(string editor, string name) where T : DefinitionItem, new()
        {
            string fileName = $"{editor}_{name}.json";
            var file = new DefinitionFile<T>(Path.Combine(Folder, fileName), Resource(fileName));
            if (file.LoadError != null) Errors.Add(file.LoadError);
            DefinitionCatalog.Register($"{editor}.{name}", file);
            return file;
        }

        /// <summary>The code in the texts in front of the number of a portrait.</summary>
        private const int PortraitCode = 0xF4;

        private static BattlerActionLayout LoadBattlerActions()
        {
            const string name = "DataEditor_Battlers.json";
            string path = Path.Combine(Folder, name);
            try
            {
                if (System.IO.File.Exists(path) && Parse(System.IO.File.ReadAllBytes(path)) is BattlerActionLayout layout) return layout;
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException)
            {
                Errors.Add($"{name}: {ex.Message}");
            }
            return Parse(Resource(name));

            BattlerActionLayout Parse(byte[] content) =>
                JsonConvert.DeserializeAnonymousType(Encoding.UTF8.GetString(content).TrimStart('\uFEFF'), new { MultiAction = new BattlerActionLayout() })?.MultiAction;
        }

        private static void LoadFontTable()
        {
            try
            {
                TextTable.Current.Load(FontTablePath);
            }
            catch (Exception ex) when (ex is IOException || ex is FormatException || ex is UnauthorizedAccessException)
            {
                Errors.Add($"FontTable.tbl: {ex.Message}");
                TextTable.Current.Replace(DefaultFontTable());
            }
        }

        public static List<KeyValuePair<int, string>> DefaultFontTable() => TextTable.Parse(Resource("DefaultTable.tbl"));

        private static IEnumerable<string> ReadLines(string name) => Encoding.UTF8.GetString(Resource(name)).TrimStart('\uFEFF')
            .Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0);

        private static byte[] Resource(string name)
        {
            using (var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream(name) ?? throw new FileNotFoundException(name))
            using (var memory = new MemoryStream())
            {
                stream.CopyTo(memory);
                return memory.ToArray();
            }
        }
    }
}
