using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor
{
    /// <summary>Lets the user pick the palette an image is shown with, and remembers it in the sprite list.</summary>
    internal sealed class PreviewPalette
    {
        private readonly ChoiceBox _box;
        private readonly HexImage _image;
        private readonly Func<string> _source;
        private readonly int _bank;
        private readonly Func<string> _get;
        private readonly Action<string> _set;
        private bool _loading;

        /// <param name="source">Returns the palette list of the selected sprite.</param>
        /// <param name="bank">Added to the addresses in the palette list, unless it is 0. The bank in the sprite list is ignored then, because it is wrong in some files.</param>
        /// <param name="get">Reads the palette of the selected sprite.</param>
        /// <param name="set">Stores the palette of the selected sprite.</param>
        public PreviewPalette(ChoiceBox box, HexImage image, Func<string> source, int bank, Func<string> get, Action<string> set)
        {
            _box = box;
            _image = image;
            _source = source;
            _bank = bank;
            _get = get;
            _set = set;
            _box.SelectionChanged += (s, e) =>
            {
                if (_loading || !(_box.SelectedItem is ChoiceItem item)) return;
                _image.Picture.PaletteOffset = (int)item.Key;
                _set(item.Key == 0 ? null : HexConvert.ToAddress((int)item.Key));
                _image.Reload();
            };
        }

        /// <summary>Call this after another sprite was selected and before the image is loaded.</summary>
        public void Show()
        {
            _loading = true;
            int address = HexConvert.ToInt(_get());
            if (_bank != 0 && address != 0) address = _bank | address & 0xFFFF;
            var items = new List<ChoiceItem> { new ChoiceItem(0, "None (shades of grey)", 6) };
            items.AddRange(DefinitionCatalog.Get(_source()).Items.Select(i => new ChoiceItem((i.Address ?? 0) + _bank, i.Name, 6) { List = _source(), Index = i.Index }));
            var selected = items.FirstOrDefault(i => i.Key == address);
            if (selected == null) items.Add(selected = new ChoiceItem(address, "(not in the list)", 6));
            _box.ItemsSource = items;
            _box.SelectedItem = selected;
            _image.Picture.PaletteOffset = address;
            _loading = false;
        }
    }
}
