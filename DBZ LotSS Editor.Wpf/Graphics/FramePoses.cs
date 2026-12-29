using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// Cuts a tile sheet into frames of the same size. This is for sprites whose assembly in the ROM was not found yet:
    /// the size of a frame is a setting of the sprite list and not part of the game.
    /// </summary>
    internal sealed class FramePoses : IPoseSource
    {
        private const int Columns = TileCodec.SheetWidth / SpriteAssembly.Tile;
        private readonly ImageField _field;
        private readonly byte[] _tiles;
        private readonly List<Pose> _poses = new List<Pose>();

        /// <param name="inOrder">The tiles of a frame follow each other, instead of being a rectangle on the sheet.</param>
        public FramePoses(ImageField field, int width, int height, bool inOrder)
        {
            _field = field;
            if (field.Sheet == null)
            {
                Remark = field.Error ?? "There are no tiles at this address.";
                return;
            }
            int count = Columns * (field.SheetHeight / SpriteAssembly.Tile);
            _tiles = TileCodec.Encode(field.Sheet, count * SpriteAssembly.BytesPerTile, TileEncoding.Planar4Bpp);
            width = Math.Min(width, Columns);
            int across = Columns / width, down = count / Columns / height;
            int frames = inOrder ? count / (width * height) : across * down;
            for (int i = 0; i < frames; i++)
            {
                int first = inOrder ? i * width * height : i / across * height * Columns + i % across * width;
                var pose = new Pose
                {
                    Name = $"Frame {i:D2}",
                    Tiles = _tiles,
                    Palette = field.Palette,
                    Pieces = Enumerable.Range(0, width * height).Select(t => new SpritePiece
                    {
                        X = t % width * 8,
                        Y = t / width * 8,
                        Tile = first + (inOrder ? t : t / width * Columns + t % width)
                    }).ToList()
                };
                if (pose.Render(pose.Bounds).Pixels.Any(p => p != 0)) _poses.Add(pose);
            }
            Remark = _poses.Count == 0 ? "No frame of this size fits on the sheet. Choose a smaller one on the Assembly tab."
                : "How the game puts these sprites together was not found yet. The frames are cut out with the size on the Assembly tab.";
        }

        public IReadOnlyList<Pose> Poses => _poses;
        public string Remark { get; }
        public bool CanEditPieces => false;
        public ColorImage DrawScene(Pose pose) => null;
        public void SavePieces(Pose pose, IReadOnlyList<SpritePiece> pieces) => throw new NotSupportedException();

        public void Import(PoseSheet sheet, IReadOnlyList<IndexedImage> pictures)
        {
            var tiles = _tiles;
            for (int i = 0; i < _poses.Count; i++)
                if (pictures[i] != null)
                    tiles = SpriteAssembly.Retile(_poses[i].Pieces, tiles, pictures[i], sheet.Cell)
                        ?? throw new InvalidOperationException($"{_poses[i].Name} is larger than its tiles. Stay within the frame.");
            if (tiles == _tiles) return;
            if (!_field.Import(TileCodec.Decode(tiles, _field.SheetHeight, TileEncoding.Planar4Bpp), out _)) throw new InvalidOperationException(_field.Error);
        }
    }
}
