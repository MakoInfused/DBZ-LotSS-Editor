using System;
using System.Linq;
using HexTools.Core;
using HexTools.Wpf;
using Newtonsoft.Json.Linq;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// Battlers which the original game does not have. All tables with a row for each battler get more rows, see <see cref="GameTables"/>. A new battler starts as a
    /// copy of another one with a name and a list of skills of its own. His portrait has another table, because in the one of the game the items follow the battlers.
    /// </summary>
    internal static class NewBattler
    {
        public const string List = "Battlers", Names = "TextEditor.Battlers";

        // Parts of the settings of the routine for the portraits, with room for every number a battler can have.
        private const int Numbers = 128, Palettes = Numbers * 3, Halves = Palettes + Numbers * 2, Reactions = Halves + Numbers / 8 + 1;

        /// <summary>Battlers of the original game.</summary>
        public static int First => GameTables.Find(List).Rows;

        public static void Create(RomWorkspace work, int battler, int like)
        {
            // The names move first, because one of the tables goes to their old place.
            string name = ((GameList)DefinitionCatalog.Find(List)).NameNew(battler);
            int text = TextStorage.AddRow(work, List, battler, "New " + (battler - First + 1));
            GameTables.WriteRow(work, List, battler, like);
            if (BattlerForms.IsApe(RomDocument.Current, like)) BattlerForms.AllowNewApes(work);
            CopyRest(work, battler, like);
            BattlePowerOptions.CopyBattler(work, battler, like);
            Refusals.CopyBattler(work, battler, like);
            KaiokenUsers.CopyBattler(work, battler, like);

            var notes = RomNotes.Read(work.Data, work.Header);
            if (!notes.Items.TryGetValue(Names, out var items)) notes.Items[Names] = items = new JArray();
            items.Add(JObject.FromObject(new DefinitionItem { Name = name, Offset = HexConvert.ToAddress(text - DefinitionCatalog.Get(Names).TableOffset) }));
            notes.Write(work);
        }

        public static void ResizeSkills(IChangeSource source, int battler, int count) =>
            GameTables.ResizeContents(source, List, battler, count, work => TextStorage.MoveAway(work, Names));

        private static void CopyRest(RomWorkspace work, int battler, int like)
        {
            var data = GameOption.NewBattlers.ReadData(work);
            byte[] Read(string name, int at, int length) => work.Data.Skip(work.Header + GameLayout.Get("Portraits." + name) + at).Take(length).ToArray();
            bool isNew = like >= First;
            (isNew ? data.Skip(like * 3).Take(3) : Read("Pointers", like * 3, 3)).ToArray().CopyTo(data, battler * 3);
            (isNew ? data.Skip(Palettes + like * 2).Take(2) : Read("Palettes", like * 2, 2)).ToArray().CopyTo(data, Palettes + battler * 2);
            int half = (isNew ? data[Halves + like / 8] : Read("Halves", like / 8, 1)[0]) >> like % 8 & 1, at = Halves + battler / 8;
            data[at] = (byte)(data[at] & ~(1 << battler % 8) | half << battler % 8);
            // What he does with his favorite card is a routine of the game for every battler.
            (isNew ? data.Skip(Reactions + like * 2).Take(2) : work.Data.Skip(work.Header + GameLayout.Get("Battlers.Reactions") + like * 2).Take(2)).ToArray().CopyTo(data, Reactions + battler * 2);
            GameOption.NewBattlers.Write(work, data);
        }

        /// <summary>Where the portrait of a battler is: the first byte of one of the three tables, without the header of the file.</summary>
        public static int FindPortraits(string name, int battler)
        {
            var rom = RomDocument.Current;
            int block = battler >= First && rom.IsOpen ? RoutineBlock.Find(rom.Data, rom.HeaderSize, GameOption.NewBattlers.Name) : -1;
            return block < 0 ? GameLayout.Get("Portraits." + name) : block + (name == "Palettes" ? Palettes : name == "Halves" ? Halves : 0);
        }

        /// <summary>The places of the pointers to the portraits of all new battlers.</summary>
        public static int[] GraphicsPointers => DefinitionCatalog.Find(List).Items.Where(i => i.Index >= First && i.Enabled).Select(i => FindPortraits("Pointers", i.Index) + i.Index * 3).ToArray();
    }

    /// <summary>A scope for one of the tables with the portraits of the battlers. The name is the one in GameLayout.json, without its section.</summary>
    public sealed class BattlerPortraitScope : HexScope
    {
        public string Table { get; set; }

        protected override int FindOffset()
        {
            System.Windows.DependencyObject at = this;
            while (at != null && !(at is RecordPage)) at = System.Windows.LogicalTreeHelper.GetParent(at) ?? (at as System.Windows.FrameworkElement)?.TemplatedParent;
            return NewBattler.FindPortraits(Table, (at as RecordPage)?.SelectedIndex ?? 0);
        }
    }
}
