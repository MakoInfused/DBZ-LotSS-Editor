using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>A finished picture and what it is made of.</summary>
    public class Pose
    {
        public string Name { get; set; }

        /// <summary>Shown behind the name, which often is only a number. May be null.</summary>
        public string UserName { get; set; }

        public byte[] Tiles { get; set; }
        public List<SpritePiece> Pieces { get; set; }

        /// <summary>Pieces are 16 x 16 pixels instead of 8 x 8.</summary>
        public bool Large { get; set; }
        public Rgb[] Palette { get; set; }

        /// <summary>Where the palette is and who else uses it. Null when new colors cannot be imported together with a picture.</summary>
        public PosePalette PaletteSource { get; set; }

        /// <summary>2bpp for parts which are a background. Their pieces are on a grid and choose one of 8 palettes with 4 colors.</summary>
        public TileEncoding Encoding { get; set; } = TileEncoding.Planar4Bpp;
        public bool IsBackground => Encoding == TileEncoding.Planar2Bpp;

        /// <summary>The pieces can only be on every eighth pixel.</summary>
        public bool IsGrid { get; set; }
        public int TileCount => Tiles.Length / TileCodec.BytesPerTile(Encoding);

        /// <summary>Something the user should know before editing, or null.</summary>
        public string Note { get; set; }

        public SpriteBounds Bounds => SpriteBounds.Of(Pieces, Large ? 16 : 8);
        public IndexedImage Render(SpriteBounds bounds) => SpriteAssembly.Render(Pieces, Tiles, bounds, Large, Encoding);
        public override string ToString() => UserName == null ? Name : $"{Name}: {UserName}";
    }

    /// <summary>The poses of one entry of a sprite list. The tabs of the graphics pages show these.</summary>
    public interface IPoseSource
    {
        IReadOnlyList<Pose> Poses { get; }

        /// <summary>Why there are no poses, or a remark about them.</summary>
        string Remark { get; }

        bool CanEditPieces { get; }

        /// <summary>Draws a pose together with what belongs to it, or returns null when it stands alone.</summary>
        ColorImage DrawScene(Pose pose);

        /// <summary>Saves changed pieces. Throws <see cref="InvalidOperationException"/> when that is not possible.</summary>
        void SavePieces(Pose pose, IReadOnlyList<SpritePiece> pieces);

        /// <summary>Takes over a new picture for every pose. Null entries stay as they are. Throws <see cref="InvalidOperationException"/>.</summary>
        void Import(PoseSheet sheet, IReadOnlyList<IndexedImage> pictures);
    }

    /// <summary>Poses whose names are part of a list of the editor, so that the user can change them.</summary>
    public interface INamedPoses
    {
        /// <summary>The name to start with when the user changes it.</summary>
        string EditableName(Pose pose);

        /// <summary>Tells the user what will be changed.</summary>
        string RenameHint(Pose pose);

        /// <summary>Changes the name and saves the list. An empty one brings back the default.</summary>
        void Rename(Pose pose, string name);
    }

    /// <summary>All poses in a grid, one image pixel per pixel, so that the picture can be edited and read back.</summary>
    public sealed class PoseSheet
    {
        private const int MaximumWidth = 1024;
        private readonly IReadOnlyList<Pose> _poses;

        public PoseSheet(IReadOnlyList<Pose> poses)
        {
            _poses = poses;
            // Room for drawing a little outside of what is there now. All cells share the origin.
            var bounds = poses.Select(p => p.Bounds).Aggregate((a, b) => a.Union(b));
            Cell = new SpriteBounds(bounds.Left - 8, bounds.Top - 8, bounds.Right + 8, bounds.Bottom + 8);
            Columns = Math.Max(1, Math.Min(poses.Count, MaximumWidth / Cell.Width));
        }

        public SpriteBounds Cell { get; }
        public int Columns { get; }
        public int Rows => (_poses.Count + Columns - 1) / Columns;
        public int Width => Columns * Cell.Width;
        public int Height => Rows * Cell.Height;

        /// <summary>True when every pose has the same colours, so that one palette is enough.</summary>
        public bool HasOnePalette => _poses.All(p => p.Palette.SequenceEqual(_poses[0].Palette));

        public IndexedImage Render()
        {
            var sheet = new IndexedImage(Width, Height);
            for (int i = 0; i < _poses.Count; i++)
                _poses[i].Render(Cell).CopyTo(sheet, 0, 0, Cell.Width, Cell.Height, i % Columns * Cell.Width, i / Columns * Cell.Height);
            return sheet;
        }

        public ColorImage RenderColors()
        {
            var sheet = new ColorImage(Width, Height);
            for (int i = 0; i < _poses.Count; i++)
                sheet.Draw(_poses[i].Render(Cell), _poses[i].Palette, i % Columns * Cell.Width, i / Columns * Cell.Height);
            return sheet;
        }

        /// <summary>Cuts an edited sheet into poses. Unchanged ones are null.</summary>
        public IReadOnlyList<IndexedImage> Split(IndexedImage sheet)
        {
            CheckSize(sheet.Width, sheet.Height);
            return _poses.Select((pose, i) =>
            {
                var picture = new IndexedImage(Cell.Width, Cell.Height);
                sheet.CopyTo(picture, i % Columns * Cell.Width, i / Columns * Cell.Height, Cell.Width, Cell.Height, 0, 0);
                if (picture.Pixels.Any(p => p >= pose.Palette.Length)) throw new FormatException($"{pose.Name} uses more than {pose.Palette.Length} colors.");
                return picture.Pixels.SequenceEqual(pose.Render(Cell).Pixels) ? null : picture;
            }).ToList();
        }

        /// <summary>The same for an image without a palette. Transparent pixels are 0.</summary>
        public IReadOnlyList<IndexedImage> Split(ColorImage sheet)
        {
            CheckSize(sheet.Width, sheet.Height);
            return _poses.Select((pose, i) =>
            {
                var current = pose.Render(Cell);
                var picture = new IndexedImage(Cell.Width, Cell.Height);
                bool changed = false;
                for (int y = 0; y < Cell.Height; y++)
                    for (int x = 0; x < Cell.Width; x++)
                    {
                        int at = y * Cell.Width + x, pixel = sheet.Pixels[(i / Columns * Cell.Height + y) * sheet.Width + i % Columns * Cell.Width + x];
                        if ((pixel >> 24 & 0xFF) < 128)
                        {
                            changed |= current.Pixels[at] != 0;
                            continue;
                        }
                        ushort color = ColorImage.Unpack(pixel).ToSnes();
                        // The same color can be in the palette twice, so what is there now goes first.
                        byte index = current.Pixels[at];
                        if (index == 0 || pose.Palette[index].ToSnes() != color)
                        {
                            // The first color of every palette is transparent.
                            int colors = TileCodec.Colors(pose.Encoding);
                            index = (byte)Math.Max(0, Enumerable.Range(1, pose.Palette.Length - 1).FirstOrDefault(c => c % colors != 0 && pose.Palette[c].ToSnes() == color));
                            if (index == 0) throw new FormatException($"{pose.Name} uses the color {ColorImage.Unpack(pixel)}, which is not in its palette.");
                            changed = true;
                        }
                        picture.Pixels[at] = index;
                    }
                return changed ? picture : null;
            }).ToList();
        }

        public void CheckSize(int width, int height)
        {
            if (width != Width || height != Height)
                throw new FormatException($"The sheet has to be {Width} x {Height} pixels. Export it first and keep its size and layout.");
        }
    }
}
