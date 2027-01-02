using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>An option which only changes some bytes of the program, so it needs no space.</summary>
    internal sealed class BytePatch
    {
        internal sealed class Place
        {
            public string Address { get; set; }
            public string Original { get; set; }
            public string Changed { get; set; }
        }

        public string Name { get; set; }
        public List<Place> Places { get; set; }

        public bool IsValid => Places?.Count > 0 && Places.All(p => p.Address != null && p.Original != null && p.Original.Length == p.Changed?.Length);

        public bool IsOn(byte[] data, int header) => Places.All(p => Has(data, header, p, p.Changed));

        private static bool Has(byte[] data, int header, Place place, string bytes)
        {
            var expected = HexConvert.FromHexString(bytes);
            int at = header + HexConvert.ToInt(place.Address);
            return at + expected.Length <= data.Length && !expected.Where((b, i) => data[at + i] != b).Any();
        }

        /// <exception cref="InvalidOperationException">The program was changed there.</exception>
        public void Set(RomWorkspace work, bool isOn)
        {
            if (IsOn(work.Data, work.Header) == isOn) return;
            var other = Places.FirstOrDefault(p => !Has(work.Data, work.Header, p, isOn ? p.Original : p.Changed));
            if (other != null) throw new InvalidOperationException($"The program is not the one of the original game there, probably because of a patch (at {other.Address}). So this cannot be changed.");
            foreach (var place in Places) work.Write(HexConvert.ToInt(place.Address), HexConvert.FromHexString(isOn ? place.Changed : place.Original));
        }
    }
}
