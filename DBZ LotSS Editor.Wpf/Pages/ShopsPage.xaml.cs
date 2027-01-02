using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor.Pages
{
    public partial class ShopsPage : UserControl
    {
        private const byte End = 0xFF;

        public ShopsPage()
        {
            InitializeComponent();
            AddWare.Click += (s, e) => Resize(1);
            RemoveWare.Click += (s, e) => Resize(-1);
            Records.RecordLoaded += (s, e) => ShowSharing();
        }

        private static int FindList(int shop)
        {
            var rom = RomDocument.Current;
            int at = rom.HeaderSize + GameLayout.Get("Shops.WarePointers") + shop * 2;
            return rom.CanRead(at, 2) ? rom.HeaderSize + GameLayout.Get("Shops.WareBank") + (rom.Data[at] | rom.Data[at + 1] << 8) : -1;
        }

        private void ShowSharing()
        {
            if (!RomDocument.Current.IsOpen || Records.SelectedIndex < 0) return;
            var items = DefinitionCatalog.Find("Shops").Items;
            var others = items.Where(i => i.Enabled && i.Index != Records.SelectedIndex && FindList(i.Index) == FindList(Records.SelectedIndex)).Select(i => i.Name).ToList();
            WareHint.Text = others.Count == 0 ? "" : $"The same wares are in {string.Join(", ", others)}. A change is for all of them.";
        }

        private void Resize(int change)
        {
            var rom = RomDocument.Current;
            int at = FindList(Records.SelectedIndex);
            if (!rom.IsOpen || at < 0) return;
            int count = rom.Data.Skip(at).TakeWhile(b => b != End).Count(), most = GameTables.Find("Shops").Tables.Max(t => t.Contents?.Room ?? 0);
            if (count + change < 1 || count + change > most)
            {
                FieldHost.Report("Shops", change > 0 ? $"A shop has room for {most} items." : "A shop needs at least one item.");
                return;
            }
            try { GameTables.ResizeContents(new ChangeSource("Wares", $"Shops - {Records.RecordName}"), "Shops", Records.SelectedIndex, count + change); }
            catch (InvalidOperationException ex) { FieldHost.Report("Shops", ex.Message); }
            FieldHost.Reload(Records);
            ShowSharing();
        }
    }
}
