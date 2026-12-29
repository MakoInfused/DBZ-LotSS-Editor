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

        /// <param name="list">The list whose items are edited on this page, if there is one.</param>
        public EditorPage(string section, string title, string list, Func<FrameworkElement> create)
        {
            List = list;
            Section = section;
            Title = title;
            _create = create;
        }

        public string Section { get; }

        /// <summary>The same object for all pages of a section. Set by the window.</summary>
        public EditorSection Group { get; set; }
        public string Title { get; }
        public string List { get; }
        public string Id => $"{Section}/{Title}";
        public FrameworkElement View => _view ?? (_view = _create());
    }

    /// <summary>The pages of the editor, in the order of the navigation.</summary>
    public static class EditorPages
    {
        public static IReadOnlyList<EditorPage> Create() => new[]
        {
            new EditorPage("Database", "Characters", "DataEditor.Characters", () => new CharactersPage()),
            new EditorPage("Database", "Battlers", "Battlers", () => new BattlersPage()),
            new EditorPage("Database", "Skills", "Skills", () => new SkillsPage()),
            new EditorPage("Database", "Items", "Items", () => new ItemsPage()),
            new EditorPage("Database", "Shops", "Shops", () => new ShopsPage()),
            new EditorPage("Database", "Dialogues", "Dialogues", () => new DialoguesPage()),
            new EditorPage("Database", "Groups", "Groups", () => new GroupsPage()),
            new EditorPage("Database", "Maps", "Maps", () => new MapsPage()),
            new EditorPage("Database", "Global", null, () => new GlobalPage()),

            new EditorPage("Sprites", "System", "SpriteEditor.System", () => new SpritePage("SpriteEditor.System", "System Sprites", "PaletteEditor.System", 0, SpriteKind.System)),
            new EditorPage("Sprites", "Characters", "SpriteEditor.Characters", () => new SpritePage("SpriteEditor.Characters", "Character Sprites", "PaletteEditor.Characters", GameLayout.Get("MapCharacters.PaletteBank"), SpriteKind.Characters)),
            new EditorPage("Sprites", "Portraits", "SpriteEditor.Portraits", () => new PortraitsPage()),
            new EditorPage("Sprites", "Battlers", "SpriteEditor.Battlers", () => new SpritePage("SpriteEditor.Battlers", "Battler Sprites", "PaletteEditor.Battlers", 0, SpriteKind.Battlers)),
            new EditorPage("Sprites", "Flyers", "SpriteEditor.Flyers", () => new SpritePage("SpriteEditor.Flyers", "Flyer Sprites", "PaletteEditor.Flyers", 0, SpriteKind.Flyers)),

            new EditorPage("Palettes", "System", "PaletteEditor.System", () => new PalettePage("PaletteEditor.System", "System Palettes", 0, 4)),
            new EditorPage("Palettes", "Players", "PaletteEditor.Players", () => new PlayerPalettesPage()),
            new EditorPage("Palettes", "Characters", "PaletteEditor.Characters", () => new PalettePage("PaletteEditor.Characters", "Character Palettes", GameLayout.Get("MapCharacters.PaletteBank"), 16)),
            new EditorPage("Palettes", "Portraits", "PaletteEditor.Portraits", () => new PalettePage("PaletteEditor.Portraits", "Portrait Palettes", GameLayout.Get("Portraits.PaletteBank"), 16)),
            new EditorPage("Palettes", "Battlers", "PaletteEditor.Battlers", () => new PalettePage("PaletteEditor.Battlers", "Battler Palettes", 0, 16)),
            new EditorPage("Palettes", "Great Apes", "PaletteEditor.GreatApes", () => new PalettePage("PaletteEditor.GreatApes", "Great Ape Palettes", 0, 16)),
            new EditorPage("Palettes", "Flyers", "PaletteEditor.Flyers", () => new PalettePage("PaletteEditor.Flyers", "Flyer Palettes", 0, 16)),

            new EditorPage("Text", "Characters", "TextEditor.Characters", () => new TextPage("TextEditor.Characters", "Character Names", false)),
            new EditorPage("Text", "Battlers", "TextEditor.Battlers", () => new TextPage("TextEditor.Battlers", "Battler Names", false)),
            new EditorPage("Text", "Skills", "TextEditor.Skills", () => new TextPage("TextEditor.Skills", "Skill Names", false)),
            new EditorPage("Text", "Items", "TextEditor.Items", () => new TextPage("TextEditor.Items", "Item Names", false)),
            new EditorPage("Text", "Descriptions", "TextEditor.Descriptions", () => new TextPage("TextEditor.Descriptions", "Descriptions", true)),
            new EditorPage("Text", "Dialogues", "TextEditor.Dialogues", () => new TextPage("TextEditor.Dialogues", "Dialogues", true))
        };
    }
}
