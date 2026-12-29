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

        public EditorPage(string section, string title, Func<FrameworkElement> create)
        {
            Section = section;
            Title = title;
            _create = create;
        }

        public string Section { get; }

        /// <summary>The same object for all pages of a section. Set by the window.</summary>
        public EditorSection Group { get; set; }
        public string Title { get; }
        public string Id => $"{Section}/{Title}";
        public FrameworkElement View => _view ?? (_view = _create());
    }

    /// <summary>The pages of the editor, in the order of the navigation.</summary>
    public static class EditorPages
    {
        public static IReadOnlyList<EditorPage> Create() => new[]
        {
            new EditorPage("Database", "Characters", () => new CharactersPage()),
            new EditorPage("Database", "Battlers", () => new BattlersPage()),
            new EditorPage("Database", "Skills", () => new SkillsPage()),
            new EditorPage("Database", "Items", () => new ItemsPage()),
            new EditorPage("Database", "Shops", () => new ShopsPage()),
            new EditorPage("Database", "Dialogues", () => new DialoguesPage()),
            new EditorPage("Database", "Groups", () => new GroupsPage()),
            new EditorPage("Database", "Maps", () => new MapsPage()),
            new EditorPage("Database", "Global", () => new GlobalPage()),

            new EditorPage("Sprites", "System", () => new SpritePage("SpriteEditor.System", "System Sprites", "PaletteEditor.System", 0, SpriteKind.System)),
            new EditorPage("Sprites", "Characters", () => new SpritePage("SpriteEditor.Characters", "Character Sprites", "PaletteEditor.Characters", GameLayout.Get("MapCharacters.PaletteBank"), SpriteKind.Characters)),
            new EditorPage("Sprites", "Portraits", () => new PortraitsPage()),
            new EditorPage("Sprites", "Battlers", () => new SpritePage("SpriteEditor.Battlers", "Battler Sprites", "PaletteEditor.Battlers", 0, SpriteKind.Battlers)),
            new EditorPage("Sprites", "Flyers", () => new SpritePage("SpriteEditor.Flyers", "Flyer Sprites", "PaletteEditor.Flyers", 0, SpriteKind.Flyers)),

            new EditorPage("Palettes", "System", () => new PalettePage("PaletteEditor.System", "System Palettes", 0, 4)),
            new EditorPage("Palettes", "Players", () => new PlayerPalettesPage()),
            new EditorPage("Palettes", "Characters", () => new PalettePage("PaletteEditor.Characters", "Character Palettes", GameLayout.Get("MapCharacters.PaletteBank"), 16)),
            new EditorPage("Palettes", "Portraits", () => new PalettePage("PaletteEditor.Portraits", "Portrait Palettes", GameLayout.Get("Portraits.PaletteBank"), 16)),
            new EditorPage("Palettes", "Battlers", () => new PalettePage("PaletteEditor.Battlers", "Battler Palettes", 0, 16)),
            new EditorPage("Palettes", "Great Apes", () => new PalettePage("PaletteEditor.GreatApes", "Great Ape Palettes", 0, 16)),
            new EditorPage("Palettes", "Flyers", () => new PalettePage("PaletteEditor.Flyers", "Flyer Palettes", 0, 16)),

            new EditorPage("Text", "Characters", () => new TextPage("TextEditor.Characters", "Character Names", false)),
            new EditorPage("Text", "Battlers", () => new TextPage("TextEditor.Battlers", "Battler Names", false)),
            new EditorPage("Text", "Skills", () => new TextPage("TextEditor.Skills", "Skill Names", false)),
            new EditorPage("Text", "Items", () => new TextPage("TextEditor.Items", "Item Names", false)),
            new EditorPage("Text", "Descriptions", () => new TextPage("TextEditor.Descriptions", "Descriptions", true)),
            new EditorPage("Text", "Dialogues", () => new TextPage("TextEditor.Dialogues", "Dialogues", true))
        };
    }
}
