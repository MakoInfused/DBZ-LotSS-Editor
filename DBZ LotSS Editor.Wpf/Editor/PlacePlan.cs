using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>Something which a change needs a place for.</summary>
    internal sealed class PlacePart
    {
        public string Title, Reason;
        public int Size;

        /// <summary>The start of the only bank where the game can use it, or -1 for any bank.</summary>
        public int Bank = -1;

        /// <summary>-1 as long as it has no place.</summary>
        public int Address = -1;

        /// <summary>The user has typed the address, and something may be there.</summary>
        public bool IsForced;
        public int End => Address + Size;
    }

    /// <summary>
    /// The places for everything which one change stores in a ROM without expanded storage. A change only finds out what it needs while it is made, so it is made twice: the first time
    /// is only a trial which is never written. Then the user sees everything at once, and the second time takes the places he has chosen. A single thing which needs a place has a plan too.
    /// </summary>
    internal sealed class PlacePlan
    {
        /// <summary>The end of a trial. No other kind of exception, because the changes handle those.</summary>
        private sealed class TrialEndException : Exception { }

        private static PlacePlan _current;

        /// <summary>Shows everything and lets the user change it. False when he does not want to.</summary>
        public static Func<PlacePlan, bool> Confirm { get; set; }

        private readonly RomWorkspace _before;

        /// <summary>Parts of an earlier trial which ended too soon. The user has chosen their places already.</summary>
        private readonly List<PlacePart> _known = new List<PlacePart>();
        private bool _isTrial = true;
        private int _next;

        /// <summary>Everything in the order in which it is needed.</summary>
        public List<PlacePart> Parts { get; } = new List<PlacePart>();

        /// <summary>Free regions of the ROM before the change, the safest ones first. They can overlap: one which is only maybe free can have a free one in it.</summary>
        public List<StorageRegion> Regions { get; private set; }

        /// <summary>All regions of the ROM before the change.</summary>
        public IReadOnlyList<StorageRegion> Map { get; private set; }

        /// <summary>What the change is, such as "Add".</summary>
        public IChangeSource Source { get; private set; }
        public RomWorkspace Before => _before;

        /// <summary>What a plan for a single thing is about, or null.</summary>
        public string Title { get; private set; }

        /// <summary>The trial has ended at something without a place, so more can be needed after it.</summary>
        public bool IsCut { get; private set; }

        private PlacePlan(RomWorkspace before) => _before = before;

        /// <summary>A plan for something which does not belong to a larger change.</summary>
        public static PlacePlan Create(PlaceRequest request)
        {
            var plan = new PlacePlan(request.Work) { Title = request.Title };
            plan.Parts.Add(new PlacePart { Title = request.Title, Reason = request.Reason, Size = request.Size, Bank = request.Bank });
            plan.FindRegions();
            plan.Suggest();
            return plan;
        }

        #region Making the change

        /// <summary>Makes a change, which has to be one with a <see cref="RomWorkspace"/> that it commits at the end.</summary>
        /// <exception cref="NoPlaceException">The user did not want any of the places.</exception>
        public static void Run(Action change) => Run(() => { change(); return true; });

        public static T Run<T>(Func<T> change)
        {
            // Nobody should have to choose places for a change which cannot be made.
            if (RomDocument.Current.IsPreview) throw new InvalidOperationException(RomDocument.PreviewMessage);
            if (_current != null || Confirm == null || !RomDocument.Current.IsOpen || ExpandedStorage.IsEnabled(RomDocument.Current) || ExpandedStorage.Use() == OriginalSpace.Never) return change();
            var known = new List<PlacePart>();
            while (true)
            {
                var plan = _current = new PlacePlan(new RomWorkspace());
                plan._known.AddRange(known);
                try { return change(); }
                catch (TrialEndException) { }
                finally { _current = null; }

                // After a place which the user had to find himself, there can be more which he has not seen yet.
                if (plan.Parts.Count > known.Count)
                {
                    if (known.Count == 0) plan.Suggest();
                    bool isSure = plan.Parts.All(p => p.Address >= 0 && plan.StateAt(p.Address, p.Size) == StorageState.Free);
                    if ((ExpandedStorage.Use() != OriginalSpace.Automatic || !isSure) && !Confirm(plan)) throw new NoPlaceException();
                }
                if (plan.IsCut)
                {
                    known = plan.Parts;
                    continue;
                }
                plan._isTrial = false;
                _current = plan;
                try { return change(); }
                finally { _current = null; }
            }
        }

        /// <summary>The place for the next part of the change which is being made, or null when there is no plan for it.</summary>
        public static int? Next(string title, string reason, int size, int bank) => _current?.Take(title, reason, size, bank);

        private int Take(string title, string reason, int size, int bank)
        {
            if (!_isTrial)
            {
                var part = _next < Parts.Count ? Parts[_next++] : null;
                if (part == null || part.Size != size || part.Bank != bank) throw new InvalidOperationException("The change needs other places than in the trial before, so nothing was changed. Please report this.");
                return part.Address;
            }
            if (Regions == null) FindRegions();
            var next = new PlacePart { Title = title, Reason = reason, Size = size, Bank = bank };
            var before = _known.ElementAtOrDefault(Parts.Count);
            if (before != null && before.Size == size && before.Bank == bank)
            {
                next.Address = before.Address;
                next.IsForced = before.IsForced;
            }
            else Place(next, true);
            if (next.Address < 0)
            {
                // The trial needs some address, even when there is no room. What the program only finds in one bank cannot be anywhere else, so it ends here.
                if (bank >= 0)
                {
                    Parts.Add(next);
                    IsCut = true;
                    throw new TrialEndException();
                }
                int bankSize = GameAddress.Layout.FindBankEnd(0), at = Parts.Select(p => p.End).Concat(new[] { ExpandedStorage.NormalSize }).Max();
                next.Address = at % bankSize + size > bankSize ? (at / bankSize + 1) * bankSize : at;
            }
            Parts.Add(next);
            return next.Address;
        }

        /// <summary>The level tables were put together, so the free places of their bank are not the ones from before the change.</summary>
        private bool _keepsBank;

        public static void KeepBank()
        {
            if (_current != null) _current._keepsBank = true;
        }

        /// <summary>True when there is a free place for something which can only be in this bank. The change itself gets the same answer as its trial.</summary>
        public static bool HasPlace(RomWorkspace work, int size, int bank)
        {
            var plan = _current;
            if (plan == null) return StoragePlaces.FindPlaces(work, StoragePlaces.Read(work.Data, work.Header), size, bank).Any(r => r.State == StorageState.Free);
            if (plan._keepsBank) return false;
            if (!plan._isTrial) return plan._next < plan.Parts.Count && plan.Parts[plan._next].Size == size && plan.Parts[plan._next].Bank == bank;
            if (plan.Regions == null) plan.FindRegions();
            return plan._known.Count > plan.Parts.Count || plan.Regions.Where(r => r.State == StorageState.Free && (r.Address & -GameAddress.Layout.FindBankEnd(0)) == bank).Any(r => plan.FindGaps(r).Any(g => g.Length >= size));
        }

        /// <summary>True while a change is only tried. There is more room than the file has then.</summary>
        public static bool IsTrial => _current != null && _current._isTrial;

        /// <summary>Called before a change is written. Ends the trial when the change needs places.</summary>
        public static void Commit(IChangeSource source)
        {
            if (_current == null) return;
            if (_current._isTrial && _current.Parts.Count > 0)
            {
                _current.Source = source;
                throw new TrialEndException();
            }
            // Something which comes after this is a change of its own.
            _current = null;
        }

        #endregion

        #region Places

        private void FindRegions()
        {
            Map = StoragePlaces.Read(_before.Data, _before.Header);
            Regions = StoragePlaces.FindPlaces(_before, Map, 1);
        }

        private static bool Fits(PlacePart part, int address) => part.Bank < 0 || (address & -GameAddress.Layout.FindBankEnd(0)) == part.Bank;

        /// <summary>What is left of a region.</summary>
        /// <param name="without">Parts which do not count, because they get another place.</param>
        public IEnumerable<MemoryChunk> FindGaps(StorageRegion region, ICollection<PlacePart> without = null)
        {
            int at = region.Address;
            if (_keepsBank && LevelTables.IsInBank(at)) yield break;
            foreach (var part in Parts.Where(p => p.Address >= 0 && p.Address < region.End && p.End > region.Address && without?.Contains(p) != true).OrderBy(p => p.Address))
            {
                if (part.Address > at) yield return new MemoryChunk(at, part.Address - at);
                at = Math.Max(at, part.End);
            }
            if (at < region.End) yield return new MemoryChunk(at, region.End - at);
        }

        public int CountFree(StorageRegion region, ICollection<PlacePart> without = null) => FindGaps(region, without).Sum(g => g.Length);

        private bool PutInto(PlacePart part, StorageRegion region)
        {
            if (!Fits(part, region.Address)) return false;
            part.Address = -1;
            var gap = FindGaps(region).FirstOrDefault(g => g.Length >= part.Size);
            if (gap == null) return false;
            part.Address = gap.Address;
            part.IsForced = false;
            return true;
        }

        /// <summary>The smallest region with enough room. What is free for sure comes first, and then banks without texts and level tables, because those cannot be anywhere else.</summary>
        private void Place(PlacePart part, bool usesMaybe)
        {
            part.Address = -1;
            foreach (var region in Regions.Where(r => usesMaybe || r.State == StorageState.Free).OrderBy(r => r.State == StorageState.Free ? 0 : 1).ThenBy(r => part.Bank < 0 && StoragePlaces.IsNeeded(r.Address) ? 1 : 0).ThenBy(r => r.Length))
                if (PutInto(part, region)) return;
        }

        /// <summary>The bytes which are free for sure in the whole ROM before the change.</summary>
        public int CountAllFree() => Regions.Where(r => r.State == StorageState.Free).Sum(r => r.Length);

        /// <summary>
        /// Good places for everything: all of it in one region when there is one which is large enough, and otherwise every group in as few as possible. When that
        /// leaves something without a place which is free for sure, everything goes to the smallest gap it fits into.
        /// </summary>
        public void Suggest()
        {
            if (Title != null)
            {
                // The regions are in a good order already, with the expanded storage first.
                if (!Regions.Any(r => PutInto(Parts[0], r))) Parts[0].Address = -1;
                return;
            }
            Distribute(true);
            if (CountUnsure() == 0) return;
            var together = Parts.Select(p => p.Address).ToList();
            int unsure = CountUnsure();
            Distribute(false);
            if (CountUnsure() < unsure) return;
            for (int i = 0; i < together.Count; i++) Parts[i].Address = together[i];
        }

        // A part without any place is worse than one which is only maybe free.
        private int CountUnsure() => Parts.Sum(p => p.Address < 0 ? Parts.Count + 1 : StateAt(p.Address, p.Size) == StorageState.Free ? 0 : 1);

        private void Distribute(bool staysTogether)
        {
            foreach (var part in Parts)
            {
                part.Address = -1;
                part.IsForced = false;
            }
            // What can only be in one bank comes first.
            foreach (var part in Parts.Where(p => p.Bank >= 0)) Place(part, true);
            var rest = Parts.Where(p => p.Bank < 0).ToList();
            if (staysTogether && TryOne(rest)) return;
            if (!staysTogether)
            {
                foreach (var part in rest.OrderByDescending(p => p.Size)) Place(part, true);
                return;
            }
            foreach (var group in rest.GroupBy(Key).OrderByDescending(g => g.Sum(p => p.Size)).Select(g => g.ToList()))
            {
                var left = group;
                while (left.Count > 0 && !TryOne(left))
                {
                    // As much as possible in one region.
                    var best = Regions.Where(r => r.State == StorageState.Free && !StoragePlaces.IsNeeded(r.Address)).OrderByDescending(r => CountFree(r)).FirstOrDefault();
                    var next = left.Where(p => best == null || !PutInto(p, best)).ToList();
                    if (next.Count == left.Count) break;
                    left = next;
                }
                foreach (var part in left.Where(p => p.Address < 0).OrderByDescending(p => p.Size)) Place(part, true);
            }
        }

        private bool TryOne(List<PlacePart> parts)
        {
            int size = parts.Sum(p => p.Size);
            foreach (var region in Regions.Where(r => r.State == StorageState.Free).OrderBy(r => StoragePlaces.IsNeeded(r.Address) ? 1 : 0).ThenBy(r => r.Length))
                if (FindGaps(region).Any(g => g.Length >= size) && parts.All(p => PutInto(p, region))) return true;
            foreach (var part in parts) part.Address = -1;
            return false;
        }

        /// <summary>Puts as many parts as possible into a region. The others stay where they are.</summary>
        /// <returns>How many are there now.</returns>
        public int Put(IReadOnlyCollection<PlacePart> parts, StorageRegion region)
        {
            var before = parts.ToDictionary(p => p, p => p.Address);
            foreach (var part in parts) part.Address = -1;
            var left = parts.Where(p => !PutInto(p, region)).ToList();
            // Something else can be at the place of these now.
            foreach (var part in left)
                if (before[part] >= 0 && Parts.All(p => p.Address < 0 || p.Address >= before[part] + part.Size || p.End <= before[part])) part.Address = before[part];
            foreach (var part in left.Where(p => p.Address < 0)) Place(part, true);
            return parts.Count - left.Count;
        }

        /// <summary>Puts parts behind each other at an address which the user has typed.</summary>
        /// <returns>Why this is not possible, or null.</returns>
        public string PutAt(IReadOnlyCollection<PlacePart> parts, int address)
        {
            int size = parts.Sum(p => p.Size);
            foreach (var bank in parts.Select(p => p.Bank).Distinct())
                if (StoragePlaces.Check(_before, address, size, bank) is string problem) return problem;
            if (Parts.Except(parts).Any(p => p.Address >= 0 && p.Address < address + size && p.End > address)) return "Another part of this change is there.";
            foreach (var part in parts)
            {
                part.Address = address;
                part.IsForced = true;
                address += part.Size;
            }
            return null;
        }

        /// <summary>The worst state of everything between two addresses.</summary>
        public StorageState StateAt(int address, int size) => Regions.Any(r => r.State == StorageState.Free && r.Address <= address && r.End >= address + size) ? StorageState.Free
            : Map.Any(r => r.State == StorageState.Used && r.Address < address + size && r.End > address) ? StorageState.Used : StorageState.MaybeFree;

        /// <summary>Everything of the game which would be overwritten.</summary>
        public List<StorageRegion> FindUsed(IEnumerable<PlacePart> parts) =>
            Map.Where(r => r.State == StorageState.Used && parts.Any(p => p.Address >= 0 && r.Address < p.End && r.End > p.Address)).ToList();

        /// <summary>Parts with the same key are shown as one.</summary>
        public static string Key(PlacePart part) => $"{part.Title}|{part.Reason}|{part.Bank}";

        #endregion
    }
}
