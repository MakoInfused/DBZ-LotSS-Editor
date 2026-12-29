using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// Adds names from the sprite list to poses which only have a number. The number stays visible, because remarks and messages refer to it.
    /// </summary>
    internal sealed class NamedPoses : IPoseSource, INamedPoses
    {
        private readonly IPoseSource _source;
        private readonly DefinitionFile<SpriteItem> _file;
        private readonly SpriteItem _item;

        public NamedPoses(IPoseSource source, DefinitionFile<SpriteItem> file, SpriteItem item)
        {
            _source = source;
            _file = file;
            _item = item;
            if (item.PoseNames == null) return;
            foreach (var pose in source.Poses)
                pose.UserName = Keys(pose).Select(k => item.PoseNames.TryGetValue(k, out string name) ? name : null).FirstOrDefault(n => n != null);
        }

        // The game can use the same picture for several numbers, which are shown as one pose.
        private static List<string> Keys(Pose pose) =>
            pose is BattlerPose battler ? battler.Slots.Select(s => s.ToString("D2")).ToList() : new List<string> { pose.Name };

        public IReadOnlyList<Pose> Poses => _source.Poses;
        public string Remark => _source.Remark;
        public bool CanEditPieces => _source.CanEditPieces;
        public ColorImage DrawScene(Pose pose) => _source.DrawScene(pose);
        public void SavePieces(Pose pose, IReadOnlyList<SpritePiece> pieces) => _source.SavePieces(pose, pieces);
        public void Import(PoseSheet sheet, IReadOnlyList<IndexedImage> pictures) => _source.Import(sheet, pictures);

        public string EditableName(Pose pose) => pose.UserName ?? "";
        public string RenameHint(Pose pose) => $"Name to show behind “{pose.Name}”. Leave it empty for none.";

        public void Rename(Pose pose, string name)
        {
            var before = _item.PoseNames;
            var names = before == null ? new SortedDictionary<string, string>() : new SortedDictionary<string, string>(before);
            var keys = Keys(pose);
            foreach (string key in keys) names.Remove(key);
            if (name.Trim().Length > 0) names[keys[0]] = name.Trim();
            _item.PoseNames = names.Count > 0 ? names : null;
            try { _file.Commit(); }
            catch
            {
                _item.PoseNames = before;
                throw;
            }
        }
    }
}
