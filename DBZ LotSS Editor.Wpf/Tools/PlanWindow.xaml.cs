using System.Collections.Generic;
using System.Linq;
using System.Windows;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor.Tools
{
    /// <summary>Shows everything which a change stores in the ROM at once, and lets the user choose where it goes. Every question for a place is this window.</summary>
    public partial class PlanWindow : Window
    {
        private readonly PlacePlan _plan;
        private readonly List<Need> _needs;
        private bool _loading;

        /// <summary>Parts which belong together, or everything.</summary>
        private sealed class Need
        {
            public List<PlacePart> All;
            public string Title { get; set; }
            public string Why { get; set; }
            public string Parts => All.Count.ToString("N0");
            public string Size => All.Sum(p => p.Size).ToString("N0");
            public string Largest => All.Max(p => p.Size).ToString("N0");
            public string Target { get; set; }
            public string State { get; set; }
        }

        private sealed class Place
        {
            public StorageRegion Region;
            public int Count;
            public string Address { get; set; }
            public string Size { get; set; }
            public string Fits { get; set; }
            public string Left { get; set; }
            public string State { get; set; }
            public string Why { get; set; }
        }

        internal PlanWindow(PlacePlan plan)
        {
            InitializeComponent();
            ThemeManager.Register(this);
            _plan = plan;
            _needs = plan.Parts.GroupBy(PlacePlan.Key).Select(g => g.ToList()).Select(g => new Need { All = g, Title = g[0].Title, Why = Explain(g) }).ToList();
            if (_needs.Count > 1) _needs.Insert(0, new Need { All = plan.Parts, Title = "Everything", Why = "All of the rows below. Choose a place for this row to put everything there." });
            string owner = StoragePlaces.TitleOf(plan.Source?.ChangeOwner ?? ""), name = plan.Source?.ChangeName ?? "";
            Heading.Text = plan.Title ?? (owner == "" ? "Where should this go?" : $"{owner} \u2013 {name}");
            int parts = plan.Parts.Count;
            bool isExpanded = ExpandedStorage.IsEnabled(RomDocument.Current);
            string size = $"{plan.Parts.Sum(p => p.Size):N0} bytes{(parts > 1 ? $" in {parts:N0} parts" : "")}", free = $"{plan.CountAllFree():N0} free bytes in total";
            Description.Text = (plan.IsCut ? $"This change stores at least {size}. The editor cannot find out if it needs more before everything here has a place. " : plan.Title != null ? $"This needs {size} in one piece. " : $"This change stores {size}. ")
                + (isExpanded ? $"The ROM is expanded and has {free}. " : $"The ROM is not expanded, so {(parts > 1 ? "they go" : "it goes")} to free places of the original game, which has {free}. ")
                + (plan.Parts.FirstOrDefault(p => p.Address < 0) is PlacePart lost ? $"No free place has enough room for: {lost.Title} ({lost.Size:N0} bytes). " : parts > 1 ? "The editor suggests a place for everything. To change one, select a row here and then a place for it in the list below. " : "The editor suggests a place. You can select another one in the list below. ")
                + (isExpanded ? "" : "If you want to add more than a few things, “Expand storage to 4 MB” on the page Global gives you much more room, and the editor does not have to ask.");
            Address.Maximum = plan.Before.Data.Length - plan.Before.Header - 1;
            Needs.ItemsSource = _needs;
            Needs.SelectionChanged += (s, e) => { if (!_loading) ShowPlaces(); };
            Places.SelectionChanged += (s, e) =>
            {
                if (_loading || !(Places.SelectedItem is Place place) || !(Needs.SelectedItem is Need need)) return;
                _plan.Put(need.All, place.Region);
                ShowAll();
            };
            Address.ValueEntered += (s, e) =>
            {
                if (!(Needs.SelectedItem is Need need)) return;
                string problem = _plan.PutAt(need.All, (int)Address.Value);
                ShowAll();
                if (problem == null) return;
                Result.Text = problem;
                Result.SetResourceReference(ForegroundProperty, "Hex.Error");
            };
            SuggestButton.Click += (s, e) =>
            {
                _plan.Suggest();
                ShowAll();
            };
            AcceptButton.Click += (s, e) => Accept();
            _loading = true;
            // What has no place is what the user has to look at.
            Needs.SelectedItem = _needs.FirstOrDefault(n => n.All != plan.Parts && n.All.Any(p => p.Address < 0)) ?? _needs[0];
            _loading = false;
            ShowAll();
        }

        private static string Explain(List<PlacePart> parts)
        {
            string bank = parts[0].Bank < 0 ? "" : $"The game only finds it in the bank from {HexConvert.ToAddress(parts[0].Bank)}.";
            string text = $"{parts[0].Reason} {bank}".Trim();
            return text == "" ? null : text;
        }

        private static string NameOf(StorageState state) => state == StorageState.Free ? "Free" : state == StorageState.Used ? "In use" : "Maybe free";

        private void ShowAll()
        {
            foreach (var need in _needs)
            {
                var placed = need.All.Where(p => p.Address >= 0).OrderBy(p => p.Address).ToList();
                int missing = need.All.Count - placed.Count;
                // Parts behind each other are one place.
                int places = placed.Where((p, i) => i == 0 || placed[i - 1].End != p.Address).Count();
                need.Target = placed.Count == 0 ? "No place" : HexConvert.ToAddress(placed[0].Address) + (missing > 0 ? $", {missing:N0} without a place" : places > 1 ? $" and {places - 1:N0} more" : "");
                var states = placed.Select(p => _plan.StateAt(p.Address, p.Size)).ToList();
                need.State = missing > 0 ? "\u2013" : NameOf(states.Contains(StorageState.Used) ? StorageState.Used : states.Contains(StorageState.MaybeFree) ? StorageState.MaybeFree : StorageState.Free);
            }
            _loading = true;
            Needs.Items.Refresh();
            _loading = false;
            ShowPlaces();
            Check();
        }

        /// <summary>Every region with room for a part of the selected row.</summary>
        private void ShowPlaces()
        {
            if (!(Needs.SelectedItem is Need need)) return;
            PlacesTitle.Text = _needs.Count > 1 && need == _needs[0] ? "Places for everything" : $"Places for: {need.Title}";
            Explanation.Text = need.Why;
            Explanation.Visibility = need.Why == null ? Visibility.Collapsed : Visibility.Visible;
            var rows = new List<Place>();
            foreach (var region in _plan.Regions)
            {
                int fits = CountFits(need.All, region, out int left);
                if (fits > 0)
                    rows.Add(new Place
                    {
                        Region = region, Count = fits, Address = HexConvert.ToAddress(region.Address), Size = _plan.CountFree(region, need.All).ToString("N0"), Fits = fits == need.All.Count ? "All" : $"{fits:N0} of {need.All.Count:N0}",
                        Left = left.ToString("N0"), State = region.Name, Why = region.Description
                    });
            }
            // The safest ones first, and of those the ones which take the most.
            rows = rows.OrderBy(r => r.Region.State == StorageState.Free ? 0 : 1).ThenByDescending(r => r.Count).ThenByDescending(r => r.Region.Length).ToList();
            _loading = true;
            Places.ItemsSource = rows;
            Places.SelectedItem = rows.FirstOrDefault(r => need.All.All(p => !p.IsForced && p.Address >= r.Region.Address && p.End <= r.Region.End));
            if (Places.SelectedItem != null) Places.ScrollIntoView(Places.SelectedItem);
            Address.Value = need.All.Where(p => p.Address >= 0).Select(p => p.Address).DefaultIfEmpty(0).Min();
            _loading = false;
        }

        /// <summary>How many parts have room in a region, in their order.</summary>
        private int CountFits(List<PlacePart> parts, StorageRegion region, out int left)
        {
            var gaps = _plan.FindGaps(region, parts).Select(g => g.Length).ToList();
            int count = 0;
            foreach (var part in parts.Where(p => p.Bank < 0 || p.Bank == (region.Address & -GameAddress.Layout.FindBankEnd(0))))
            {
                int gap = gaps.FindIndex(g => g >= part.Size);
                if (gap < 0) continue;
                gaps[gap] -= part.Size;
                count++;
            }
            left = gaps.Sum();
            return count;
        }

        private void Check()
        {
            int missing = _plan.Parts.Count(p => p.Address < 0);
            var used = _plan.FindUsed(_plan.Parts);
            bool isMaybe = _plan.Parts.Any(p => p.Address >= 0 && _plan.StateAt(p.Address, p.Size) == StorageState.MaybeFree);
            AcceptButton.IsEnabled = missing == 0;
            Result.Text = missing > 0 ? $"There is no room for {(missing == 1 ? "one part" : $"{missing:N0} parts")}. You can make room in the storage monitor, enter the address of something you do not need, or expand the storage on the page Global."
                : used.Count > 0 ? $"Something is used by {Join(used)}."
                : isMaybe ? "Everything has a place, but some of it is only maybe free: it looks empty, but the game could still use it. Test the game afterwards."
                : "Everything has a place, and all of it is free.";
            Result.SetResourceReference(ForegroundProperty, missing > 0 || used.Count > 0 ? "Hex.Error" : isMaybe ? "Hex.Text" : "Hex.TextMuted");
        }

        private static string Join(List<StorageRegion> regions)
        {
            const int most = 3;
            var names = regions.Select(r => r.Name == "Not identified" ? "something the editor does not know" : r.Name).Distinct().ToList();
            return string.Join("; ", names.Take(most)) + (names.Count > most ? $" and {names.Count - most} more" : "");
        }

        private void Accept()
        {
            if (_plan.Parts.Any(p => p.Address < 0)) return;
            var used = _plan.FindUsed(_plan.Parts);
            if (used.Count > 0 && !Dialog.Confirm(this, "Overwrite this?", $"Something is used by {Join(used)}. Whatever needs it will be broken in the game, or the game stops. You can undo this.", "Overwrite")) return;
            DialogResult = true;
        }

        /// <summary>The same for a single thing.</summary>
        /// <returns>The address, or null when the user does not want any.</returns>
        internal static int? Choose(Window owner, PlaceRequest request)
        {
            var plan = PlacePlan.Create(request);
            return Confirm(owner, plan) ? plan.Parts[0].Address : (int?)null;
        }

        /// <returns>False when the user does not want any of it.</returns>
        internal static bool Confirm(Window owner, PlacePlan plan) => new PlanWindow(plan) { Owner = owner }.ShowDialog() == true;
    }
}
