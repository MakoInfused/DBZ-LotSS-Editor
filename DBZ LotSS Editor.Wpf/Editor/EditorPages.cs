using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using DBZ_LotSS_Editor.Pages;

namespace DBZ_LotSS_Editor
{
    /// <summary>A category of the navigation, which can be collapsed.</summary>
    public sealed class EditorSection : INotifyPropertyChanged
    {
        private bool _isExpanded = true;

        public EditorSection(string name) => Name = name;

        public string Name { get; }

        public bool IsExpanded
        {
            get => _isExpanded;
            set
            {
                if (_isExpanded == value) return;
                _isExpanded = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsExpanded)));
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
    }

    /// <summary>An entry of the navigation. The page is created when it is opened for the first time.</summary>
    public sealed class EditorPage
    {
        private readonly Func<FrameworkElement> _create;
        private FrameworkElement _view;

        /// <param name="description">The tooltip in the navigation.</param>
        /// <param name="list">The list whose items are edited on this page, if there is one.</param>
        public EditorPage(string section, string title, string description, string list, Func<FrameworkElement> create)
        {
            List = list;
            Section = section;
            Title = title;
            Description = description;
            _create = create;
        }

        public string Section { get; }

        /// <summary>The same object for all pages of a section. Set by the window.</summary>
        public EditorSection Group { get; set; }
        public string Title { get; }
        public string Description { get; }
        public string List { get; }
        public string Id => $"{Section}/{Title}";
        public FrameworkElement View => _view ?? (_view = _create());
    }

    /// <summary>The pages of the editor, in the order of the navigation.</summary>
    public static class EditorPages
    {
        public static IReadOnlyList<EditorPage> Create() => new[]
        {
            new EditorPage("Database", "Characters", "Names, levels and forms of the characters of your party", "DataEditor.Characters", () => new CharactersPage()),
            new EditorPage("Database", "Battlers", "Values, skills and graphics of everybody who fights", "Battlers", () => new BattlersPage()),
            new EditorPage("Database", "Skills", "Names, KI, power and scripts of the skills", "Skills", () => new SkillsPage()),
            new EditorPage("Database", "Items", "Names, prices, uses and scripts of the item cards", "Items", () => new ItemsPage()),
            new EditorPage("Database", "Status", "Icons and rules of the states in battle, such as stunned or Kaioken", Statuses.ListName, () => new StatusPage()),
            new EditorPage("Database", "Shops", "What the shops sell", "Shops", () => new ShopsPage()),
            new EditorPage("Database", "Training", "Which enemies are in the training houses, and how often your party can train", "Training", () => new TrainingPage()),
            new EditorPage("Database", "Dialogues", "Which text belongs to which dialogue of the game", "Dialogues", () => new DialoguesPage()),
            new EditorPage("Database", "Groups", "Which enemies fight together, and what they drop", "Groups", () => new GroupsPage()),
            new EditorPage("Database", "Maps", "Where random battles start, how often, and against which groups", "Maps", () => new MapsPage()),
            new EditorPage("Database", "Actions", "Scripts of what happens in a battle besides the skills: normal attacks, scenes and training", SkillScripts.ActionsList, () => new BattleActionsPage()),
            new EditorPage("Database", "Other Portraits", "Portraits which only appear in dialogues and scenes", "OtherPortraits", () => new OtherPortraitsPage()),
            new EditorPage("Database", "Global", "Starting party, storage, random battle power and other options for the whole game", null, () => new GlobalPage()),

            new EditorPage("Sprites", "System", "The font, the borders and the other graphics of the menus", "SpriteEditor.System", () => new SpritePage("SpriteEditor.System", "System Sprites", "PaletteEditor.System", 0, SpriteKind.System)),
            new EditorPage("Sprites", "Characters", "Characters and objects on the maps", "SpriteEditor.Characters", () => new SpritePage("SpriteEditor.Characters", "Character Sprites", "PaletteEditor.Characters", GameLayout.Get("MapCharacters.PaletteBank"), SpriteKind.Characters)),
            new EditorPage("Sprites", "Maps", "The pictures of the maps and the rooms", MapBackgrounds.ListName, () => new BackgroundsPage()),
            new EditorPage("Sprites", "Portraits", "The faces beside the dialogues and in the menus", "SpriteEditor.Portraits", () => new PortraitsPage()),
            new EditorPage("Sprites", "Battlers", "The poses of the battlers", "SpriteEditor.Battlers", () => new SpritePage("SpriteEditor.Battlers", "Battler Sprites", "PaletteEditor.Battlers", 0, SpriteKind.Battlers)),
            new EditorPage("Sprites", "Flyers", "The small figures which fly over the screen between attacks", "SpriteEditor.Flyers", () => new SpritePage("SpriteEditor.Flyers", "Flyer Sprites", "PaletteEditor.Flyers", 0, SpriteKind.Flyers)),
            new EditorPage("Sprites", "Backgrounds", "What is behind the battlers in battles", BattleBackgrounds.ListName, () => new BattleBackgroundsPage()),
            new EditorPage("Sprites", "Animations", "Backgrounds, beams and effects of the attacks", AttackGraphics.ListName, () => new SpritePage(AttackGraphics.ListName, "Animation Graphics", "PaletteEditor.Attacks", 0, SpriteKind.Attacks)),
            new EditorPage("Sprites", "Cards", "The symbols and values of the cards", CardPoses.Symbols, () => new CardsPage()),

            new EditorPage("Palettes", "System", "Colors of the menus and the cards", "PaletteEditor.System", () => new PalettePage("PaletteEditor.System", "System Palettes", 0, 4)),
            new EditorPage("Palettes", "Players", "Colors of your own characters on the maps", "PaletteEditor.Players", () => new PlayerPalettesPage()),
            new EditorPage("Palettes", "Characters", "Colors of the characters and objects on the maps", "PaletteEditor.Characters", () => new PalettePage("PaletteEditor.Characters", "Character Palettes", GameLayout.Get("MapCharacters.PaletteBank"), 16)),
            new EditorPage("Palettes", "Maps", "Colors of the maps and the rooms", BackgroundPalettesPage.ListName, () => new BackgroundPalettesPage()),
            new EditorPage("Palettes", "Portraits", "Colors of the portraits", "PaletteEditor.Portraits", () => new PalettePage("PaletteEditor.Portraits", "Portrait Palettes", GameLayout.Get("Portraits.PaletteBank"), 16)),
            new EditorPage("Palettes", "Battlers", "Colors of the battlers in battle", "PaletteEditor.Battlers", () => new PalettePage("PaletteEditor.Battlers", "Battler Palettes", 0, 16)),
            new EditorPage("Palettes", "Great Apes", "Colors of the great apes", "PaletteEditor.GreatApes", () => new PalettePage("PaletteEditor.GreatApes", "Great Ape Palettes", 0, 16)),
            new EditorPage("Palettes", "Flyers", "Colors of the flyers", "PaletteEditor.Flyers", () => new PalettePage("PaletteEditor.Flyers", "Flyer Palettes", 0, 16)),
            new EditorPage("Palettes", "Backgrounds", "Colors of the backgrounds in battles", BattleBackgroundPalettesPage.ListName, () => new BattleBackgroundPalettesPage()),
            new EditorPage("Palettes", "Animations", "Colors of the backgrounds, beams and effects of the attacks", "PaletteEditor.Attacks", () => new PalettePage("PaletteEditor.Attacks", "Animation Palettes", 0, 16)),

            new EditorPage("Audio", "Music", "The songs of the maps, scenes and battles", SoundSets.MusicList, () => new AudioPage(false)),
            new EditorPage("Audio", "Sound", "The sounds of the menus, maps and battles", SoundSets.SoundList, () => new AudioPage(true)),

            new EditorPage("Text", "Characters", "Names of the characters of your party", "TextEditor.Characters", () => new TextPage("TextEditor.Characters", "Character Names", false)),
            new EditorPage("Text", "Battlers", "Names of the enemies", "TextEditor.Battlers", () => new TextPage("TextEditor.Battlers", "Battler Names", false)),
            new EditorPage("Text", "Skills", "Names of the skills", "TextEditor.Skills", () => new TextPage("TextEditor.Skills", "Skill Names", false)),
            new EditorPage("Text", "Items", "Names of the items", "TextEditor.Items", () => new TextPage("TextEditor.Items", "Item Names", false)),
            new EditorPage("Text", "Descriptions", "What is said about the items in the menu", "TextEditor.Descriptions", () => new TextPage("TextEditor.Descriptions", "Descriptions", true)),
            new EditorPage("Text", "Dialogues", "Everything that is said in the game, and the texts of the story, the scenes and the menus", "TextEditor.Dialogues", () => new TextPage("TextEditor.Dialogues", "Dialogues", true)),
            new EditorPage("Text", "Messages", "What the game says in a battle", MessageTexts.MessageList, () => new TextPage(MessageTexts.MessageList, "Messages", true)),
            new EditorPage("Text", "Quotes", "What somebody says who uses a skill", MessageTexts.QuoteList, () => new TextPage(MessageTexts.QuoteList, "Quotes", true))
        };
    }
}
