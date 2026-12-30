using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor
{
    /// <summary>The characters who can lead the party on the maps. Every map has the number of one of them, no matter who is in the party.</summary>
    internal static class MapLeaders
    {
        public const string ListName = "MapLeaders", Sprites = "SpriteEditor.Characters";

        private static List<SpriteItem> Items => ((DefinitionFile<SpriteItem>)DefinitionCatalog.Get(Sprites)).List.ToList();

        /// <summary>The number of the sprite in its list, or -1. The game loads the sheets of the leader as a set, with his own as the last one.</summary>
        public static int FindSprite(int leader)
        {
            var rom = RomDocument.Current;
            if (!rom.IsOpen || leader < 0 || leader >= GameLayout.Get("MapCharacters.PlayerSets")) return -1;
            var sheets = CharacterSheets.Set(rom.Data, rom.HeaderSize, leader);
            if (sheets.Count == 0) return -1;
            int address = CharacterSheets.Address(rom.Data, rom.HeaderSize, sheets.Last());
            return Items.FindIndex(i => i.Address == address);
        }

        /// <summary>The first frame of the sprite, from the front.</summary>
        public static ImageSource Draw(int leader)
        {
            int sprite = FindSprite(leader);
            var pose = sprite < 0 ? null : new CharacterPoses((DefinitionFile<SpriteItem>)DefinitionCatalog.Get(Sprites), Items[sprite], false).Poses.FirstOrDefault();
            if (pose == null) return null;
            var bounds = pose.Bounds;
            var image = new ColorImage(bounds.Width, bounds.Height);
            image.Draw(pose.Render(bounds), pose.Palette, 0, 0);
            return ImageFile.ToBitmap(image);
        }

        /// <summary>How many maps show this one.</summary>
        public static int CountMaps(int leader)
        {
            var rom = RomDocument.Current;
            int first = rom.HeaderSize + GameLayout.Get("Maps.Leader");
            return DefinitionCatalog.Find("Maps").Items.Count(m => rom.CanRead(first + m.Index * 2, 1) && rom.Data[first + m.Index * 2] == leader);
        }
    }
}
