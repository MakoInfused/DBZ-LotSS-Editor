using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor
{
    /// <summary>Draws pictures for the lists of battlers, portraits, flyers and cards from the ROM. They are drawn once, until the ROM changes.</summary>
    internal static class ListPictures
    {
        private const string Battlers = "Battlers", BattlerSprites = "SpriteEditor.Battlers", Portraits = "SpriteEditor.Portraits", Flyers = "PaletteEditor.Flyers", Groups = "Groups";
        // The fighting stance.
        private const int UsualPose = 5;
        // Gohan attacks with his head.
        private const int HeadPose = 0x1E;

        private static readonly Dictionary<int, List<BattlerPose>> _poses = new Dictionary<int, List<BattlerPose>>();
        private static readonly Dictionary<Tuple<string, int>, ImageSource> _pictures = new Dictionary<Tuple<string, int>, ImageSource>();

        public static void Connect()
        {
            RomDocument.Current.Changed += (s, e) => Forget();
            RomDocument.Current.Reset += (s, e) => Forget();
            ItemPictures.Find = list =>
            {
                switch (list)
                {
                    case Battlers: return i => Get(list, i, () => DrawBattler(i));
                    case BattlerSprites: return i => Get(list, i, () => GreatApePoses.IsGreatApe(i) ? DrawApe(i) : ReadPoses(i) is var poses && poses.Count > 0 ? Draw(Usual(poses), null) : null);
                    case Portraits: return i => Get(list, i, () => DrawPortraits(i));
                    case Flyers: return i => Get(list, i, () => DrawFlyer(i, i));
                    case Groups: return i => Get(list, i, () => DrawGroup(i));
                    case MapLeaders.ListName: return i => Get(list, i, () => MapLeaders.Draw(i));
                    case CardPoses.Symbols: return i => Get(list, i, () => CardPoses.DrawSymbol(i) is ColorImage image ? ImageFile.ToBitmap(image) : null);
                    default: return null;
                }
            };
        }

        private static void Forget()
        {
            _poses.Clear();
            AttackGraphics.Forget();
            _pictures.Clear();
            ItemPictures.Update();
        }

        private static ImageSource Get(string list, int index, Func<ImageSource> draw)
        {
            if (!RomDocument.Current.IsOpen) return null;
            var key = Tuple.Create(list, index);
            if (!_pictures.TryGetValue(key, out var picture)) _pictures.Add(key, picture = draw());
            return picture;
        }

        private static BattlerPose Usual(List<BattlerPose> poses) => poses.FirstOrDefault(p => p.Slots.Contains(UsualPose)) ?? poses[0];

        /// <summary>The poses of a battler sprite, with its usual colors.</summary>
        public static List<BattlerPose> ReadPoses(int sprite)
        {
            if (_poses.TryGetValue(sprite, out var poses)) return poses;
            if (sprite < 0 || sprite >= BattlerPoses.BattlerCount) return new List<BattlerPose>();
            var items = ((DefinitionFile<SpriteItem>)DefinitionCatalog.Get(BattlerSprites)).List;
            string address = sprite < items.Count ? items[sprite].Palette : null;
            var palette = GameText.ReadPalette(RomDocument.Current, string.IsNullOrEmpty(address) ? 0 : HexConvert.ToInt(address));
            return _poses[sprite] = new BattlerPoses(sprite, "", palette).Poses.Cast<BattlerPose>().ToList();
        }

        private static int Entry(int battler) => RomDocument.Current.HeaderSize + GameLayout.Get("Battlers.Palette") + battler * 4;

        /// <summary>The number of the sprite of a battler, or null.</summary>
        public static int? ReadSprite(int battler) => RomDocument.Current.CanRead(Entry(battler) + 3, 1) ? RomDocument.Current.Data[Entry(battler) + 3] : (int?)null;

        /// <summary>The picture of a battler as he is in battle, for every page and list. So rules such as "no sprite in battle" belong here and not in a page.</summary>
        private static ImageSource DrawBattler(int battler)
        {
            if (HiddenSprites.IsHidden(battler)) return null;
            if (!(ReadSprite(battler) is int sprite)) return null;
            if (GreatApePoses.IsGreatApe(sprite)) return DrawApe(sprite);
            var poses = ReadPoses(sprite);
            if (poses.Count == 0) return null;
            var rom = RomDocument.Current;
            int address = GameAddress.ToOffset((int)HexConvert.ReadNumber(rom.Read(Entry(battler), 3), Endian.Little));
            // Many battlers only differ by their colors, but some sprites have colors of their own.
            bool hasOwn = string.IsNullOrEmpty(((DefinitionFile<SpriteItem>)DefinitionCatalog.Get(BattlerSprites)).List[sprite].FixedPalette);
            return Draw(Usual(poses), hasOwn && address > 0 && rom.CanRead(rom.HeaderSize + address, 32) ? GameText.ReadPalette(rom, address) : null);
        }

        /// <summary>Gohan as he attacks with his head, which has a palette of its own. Another sprite without this pose is shown in its fighting stance.</summary>
        public static ImageSource DrawBabyGohan(int palette)
        {
            if (!(ReadSprite(BabyGohan.Battler) is int sprite) || GreatApePoses.IsGreatApe(sprite)) return null;
            var rom = RomDocument.Current;
            var poses = ReadPoses(sprite);
            if (poses.Count == 0 || !rom.CanRead(rom.HeaderSize + palette, 32)) return null;
            return Draw(poses.FirstOrDefault(p => p.Slots.Contains(HeadPose)) ?? Usual(poses), GameText.ReadPalette(rom, palette));
        }

        /// <summary>The places of the battlers of a group from left to right. The game puts the third one in the middle, and the others around him.</summary>
        public static readonly int[] GroupOrder = { 3, 0, 2, 1, 4 };

        /// <summary>The battlers of a group next to each other, like in a battle.</summary>
        private static ImageSource DrawGroup(int group)
        {
            const int size = 5, none = 0xFF, gap = 4;
            var rom = RomDocument.Current;
            int at = rom.HeaderSize + GameLayout.Get("Groups.First") + group * size;
            if (!rom.CanRead(at, size)) return null;
            var battlers = rom.Read(at, size);
            var pictures = GroupOrder.Select(i => battlers[i]).Where(b => b != none).Select(b => Get(Battlers, b, () => DrawBattler(b))).Where(p => p != null).ToList();
            if (pictures.Count == 0) return null;
            double height = pictures.Max(p => p.Height), left = 0;
            var drawing = new DrawingGroup();
            foreach (var picture in pictures)
            {
                drawing.Children.Add(new ImageDrawing(picture, new System.Windows.Rect(left, height - picture.Height, picture.Width, picture.Height)));
                left += picture.Width + gap;
            }
            var image = new DrawingImage(drawing);
            image.Freeze();
            return image;
        }

        private static ImageSource DrawApe(int sprite) => new GreatApePoses(sprite == GreatApePoses.ArmoredGreatApe, "").Draw() is ColorImage image ? ImageFile.ToBitmap(image) : null;

        private static ImageSource DrawPortraits(int index)
        {
            var list = Definitions.Portraits.List;
            if (index >= list.Count) return null;
            var poses = new PortraitPoses(list[index].Address, null).Poses;
            if (poses.Count == 0) return null;
            const int size = 32, gap = 4;
            var image = new ColorImage(size * 2 + gap, size);
            for (int i = 0; i < 2; i++) image.Draw(PortraitPoses.Assemble(poses[i].Tiles, i == 1), poses[i].Palette, i * (size + gap), 0);
            return ImageFile.ToBitmap(image);
        }

        /// <summary>The list of the palettes has one entry for every flyer.</summary>
        public static ImageSource DrawFlyer(int index, int palette)
        {
            var items = DefinitionCatalog.Find(Flyers).Items;
            var pose = palette < items.Count ? FlyerPoses.Read(index, GameText.ReadPalette(RomDocument.Current, items[palette].Address ?? 0)) : null;
            if (pose == null) return null;
            var bounds = pose.Bounds;
            var image = new ColorImage(bounds.Width, bounds.Height);
            image.Draw(pose.Render(bounds), pose.Palette, 0, 0);
            return ImageFile.ToBitmap(image);
        }

        /// <summary>Shows the selected battler in his fighting stance with his own colors, not only his sprite.</summary>
        public static void ShowBattler(ItemPicture picture, RecordPage records)
        {
            picture.DrawItem = item => records.SelectedIndex < 0 ? null : Get(Battlers, records.SelectedIndex, () => DrawBattler(records.SelectedIndex));
            records.RecordLoaded += (s, e) => picture.Refresh();
        }

        /// <summary>Shows the portrait which the game shows: one of the two, with the selected palette.</summary>
        public static void ShowPortrait(ItemPicture picture, HexComboBox palette, System.Windows.Controls.CheckBox isSecond, RecordPage records)
        {
            picture.DrawItem = item =>
            {
                // Read from the address in the ROM, which is not always in the list.
                var tiles = PortraitPoses.ReadTiles(GameAddress.ToOffset((int)item.Key));
                if (tiles == null || !(palette.SelectedItem is ChoiceItem choice)) return null;
                var image = new ColorImage(32, 32);
                image.Draw(PortraitPoses.Assemble(tiles, isSecond.IsChecked == true), GameText.ReadPalette(RomDocument.Current, GameLayout.Get("Portraits.PaletteBank") + (int)choice.Key), 0, 0);
                return ImageFile.ToBitmap(image);
            };
            // Changes of the ROM draw it again anyway. Other records can have the same portraits.
            records.RecordLoaded += (s, e) => picture.Refresh();
        }

        public static ImageSource Draw(BattlerPose pose, Rgb[] palette = null)
        {
            var bounds = pose.Bounds;
            // Without a fill color, the background stays transparent.
            var image = new ColorImage(bounds.Width, bounds.Height);
            image.Draw(pose.Render(bounds), palette ?? pose.Palette, 0, 0);
            return ImageFile.ToBitmap(image);
        }
    }
}
