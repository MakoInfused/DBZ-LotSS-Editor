using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor.Pages
{
    /// <summary>
    /// The palettes of a battler sprite whose colors do not come from the battle palette. The list of sprites says which these are.
    /// Empty for all other sprites.
    /// </summary>
    public sealed class FixedPalettes : WrapPanel
    {
        private const int Colors = 16;
        private int _shown = -1;

        /// <summary>One palette. Its fields are at the address of the palette, wherever this is placed.</summary>
        private sealed class Entry : StackPanel, IRecordSelector
        {
            public int RecordIndex => 0;
            public int RecordOffset { get; set; }
            public string RecordName { get; set; }
        }

        public bool HasPalettes => Children.Count > 0;

        /// <summary>Shows the palettes of an entry of the battler sprites.</summary>
        public void Show(int sprite)
        {
            if (sprite == _shown) return;
            _shown = sprite;
            Children.Clear();
            var sprites = ((DefinitionFile<SpriteItem>)DefinitionCatalog.Get("SpriteEditor.Battlers")).List;
            if (sprite < 0 || sprite >= sprites.Count || sprites[sprite].FixedPalettes == null) return;

            string list = "PaletteEditor." + (sprites[sprite].PaletteList ?? "Battlers");
            var names = DefinitionCatalog.Find(list)?.Items.ToList();
            foreach (int address in sprites[sprite].FixedPalettes.Select(HexConvert.ToInt))
            {
                int index = names?.FindIndex(n => n.Address == address) ?? -1;
                string name = index < 0 ? HexConvert.ToAddress(address) : names[index].Name;
                var others = sprites.Where((s, i) => i != sprite && s.FixedPalettes != null && s.FixedPalettes.Any(p => HexConvert.ToInt(p) == address)).Select(s => s.Name).ToList();
                var label = new TextBlock { Text = others.Count == 0 ? name : $"{name} (shared with {string.Join(", ", others)})", Margin = new Thickness(3, 0, 0, 6) };
                label.SetResourceReference(StyleProperty, "Hex.Label");
                Children.Add(new Entry
                {
                    RecordOffset = address,
                    RecordName = name,
                    Margin = new Thickness(0, 0, 32, 20),
                    Children =
                    {
                        label,
                        // The same name as on the page of the palettes.
                        new HexPalette { Colors = Colors, ExportName = () => ExportNames.Create(list, Math.Max(0, index), name) }
                    }
                });
            }
            FieldHost.Reload(this);
        }
    }
}
