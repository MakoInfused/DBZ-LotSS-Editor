using System;
using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>Where the turn and action data of the battlers is, from DataEditor_Battlers.json.</summary>
    public sealed class BattlerActionLayout
    {
        public string TurnProfileOffset { get; set; }
        public int TurnProfileCount { get; set; }
        public string SkillPointerOffset { get; set; }
        public int SkillPointerBank { get; set; }
        public string CardSetupActorWordOffset { get; set; }
        public string CardSetupValueProfileOffset { get; set; }
        public int CardSetupValueProfileCount { get; set; }
        public int CardSetupValueProfileLength { get; set; }
        public List<string> TurnProfileLabels { get; set; }
    }

    /// <summary>
    /// How often a battler acts in one turn. A battler has a turn profile (how many turns), and its action list can
    /// contain selectors ($38 to $3E) which add actions depending on the attack value of the drawn card.
    /// </summary>
    public sealed class BattlerActions
    {
        private readonly RomDocument _rom;
        private readonly BattlerActionLayout _layout;

        public BattlerActions(RomDocument rom, BattlerActionLayout layout)
        {
            _rom = rom;
            _layout = layout;
        }

        public static IReadOnlyList<string> SelectorProfiles { get; } = new[]
        {
            "0: broad/default", "1: low/conservative", "2: high/aggressive", "3: uniform", "4: split low/high"
        };

        public IReadOnlyList<string> TurnProfiles => Enumerable.Range(0, _layout.TurnProfileCount)
            .Select(i => i < (_layout.TurnProfileLabels?.Count ?? 0) ? _layout.TurnProfileLabels[i] : $"{i}: profile {i}").ToList();

        private int At(string offset) => _rom.HeaderSize + HexConvert.ToInt(offset);

        // Two battlers share a byte, the even one has the high half.
        public int ReadTurnProfile(int battler)
        {
            int offset = At(_layout.TurnProfileOffset) + battler / 2;
            if (battler < 0 || !_rom.CanRead(offset, 1)) return -1;
            int packed = _rom.Data[offset];
            return battler % 2 == 0 ? packed >> 4 : packed & 0x0F;
        }

        public void WriteTurnProfile(IChangeSource source, int battler, int profile)
        {
            if (ReadTurnProfile(battler) < 0 || profile < 0 || profile >= _layout.TurnProfileCount) return;
            int offset = At(_layout.TurnProfileOffset) + battler / 2, packed = _rom.Data[offset];
            packed = battler % 2 == 0 ? packed & 0x0F | profile << 4 : packed & 0xF0 | profile;
            _rom.Write(source, offset, new[] { (byte)packed });
        }

        public int ReadSelectorProfile(int battler)
        {
            int offset = At(_layout.CardSetupActorWordOffset) + battler * 2;
            if (battler < 0 || !_rom.CanRead(offset, 2)) return -1;
            // The profile is only used when the high half of the first byte is 0.
            if ((_rom.Data[offset] & 0xF0) != 0) return 0;
            int profile = _rom.Data[offset + 1] >> 4;
            return profile < _layout.CardSetupValueProfileCount ? profile : 0;
        }

        public void WriteSelectorProfile(IChangeSource source, int battler, int profile)
        {
            if (ReadSelectorProfile(battler) < 0 || profile < 0 || profile >= _layout.CardSetupValueProfileCount) return;
            int offset = At(_layout.CardSetupActorWordOffset) + battler * 2;
            _rom.Write(source, offset, new[] { (byte)(_rom.Data[offset] & 0x0F), (byte)(_rom.Data[offset + 1] & 0x0F | profile << 4) });
        }

        private List<int> ReadActions(int battler)
        {
            var actions = new List<int>();
            int pointer = At(_layout.SkillPointerOffset) + battler * 2;
            if (!_rom.CanRead(pointer, 2)) return actions;
            int list = _rom.HeaderSize + HexConvert.SnesToPc(_layout.SkillPointerBank << 16 | (int)HexConvert.ReadNumber(_rom.Read(pointer, 2), Endian.Little));
            if (!_rom.CanRead(list, 1)) return actions;
            int count = _rom.Data[list];
            for (int i = 1; i <= count && _rom.CanRead(list + i, 1); i++) actions.Add(_rom.Data[list + i]);
            return actions;
        }

        /// <summary>Describes the extra actions of a battler.</summary>
        public string Describe(int battler)
        {
            if (battler < 0 || !_rom.IsOpen) return "";
            var actions = ReadActions(battler);
            if (actions.Count == 0) return "This battler has no action list.";

            int profile = ReadSelectorProfile(battler);
            var rules = new List<string>();
            for (int i = 0; i < actions.Count; i++)
            {
                if (actions[i] < 0x38 || actions[i] > 0x3E) continue;
                int slots = actions.Skip(i + 1).TakeWhile(a => a == 0xFF).Count();
                rules.Add($"Extra action rule {actions[i] - 0x37}: {Odds(actions[i], profile)} " +
                    $"Uses {slots} follow-up slot{(slots == 1 ? "" : "s")}. (Selector ${actions[i]:X2}, odds profile {profile})");
            }
            return rules.Count == 0 ? "None of its actions can give extra actions." : string.Join(Environment.NewLine, rules);
        }

        private string Odds(int action, int profile)
        {
            int length = _layout.CardSetupValueProfileLength;
            int offset = At(_layout.CardSetupValueProfileOffset) + profile * length;
            if (profile < 0 || !_rom.CanRead(offset, length)) return "The odds are not available.";

            var extra = new int[3];
            foreach (byte attack in _rom.Read(offset, length)) extra[ExtraActions(action, attack)]++;
            return action == 0x39 || action == 0x3A
                ? $"Low cards give no extra action ({extra[0]}/{length}), middle cards give one ({extra[1]}/{length}) and high cards give two ({extra[2]}/{length})."
                : $"High cards give one extra action ({extra[1]}/{length}), other cards give none ({extra[0]}/{length}).";
        }

        private static int ExtraActions(int action, int attack)
        {
            if (action == 0x39 || action == 0x3A) return attack >= 7 ? 2 : attack >= 4 ? 1 : 0;
            return attack >= 6 ? 1 : 0;
        }
    }

    /// <summary>The level tables of the playable characters do not all have the same layout.</summary>
    public sealed class LevelTableRules : ITableRules
    {
        //                                          Goku   Gohan  Picc.  Kril.  Tien   Yamcha Chiao. Vegeta Nail   Tsum.  Mai-ma Dende  Emi
        private static readonly int[] StartRows = { 1,     5,     1,     8,     8,     8,     8,     25,    25,    15,    15,    1,     1 };
        private static readonly int[] MoreRows = { 1,     0,     1,     0,     0,     0,     0,     1,     0,     0,     0,     0,     0 };
        private static readonly bool[] Totals = { false, false, false, true,  true,  true,  true,  false, false, false, false, false, false };
        private static readonly bool[] Disabled = { false, false, false, false, false, false, false, false, true,  true,  true,  false, true };

        private static T Get<T>(T[] values, int record, T other) => record >= 0 && record < values.Length ? values[record] : other;

        public bool IsDisabled(int record) => Get(Disabled, record, true);
        public int ExtraRows(int record) => Get(MoreRows, record, 0);
        public int FirstRow(int record) => Get(StartRows, record, 1) - 1;

        // Everything up to the level a character joins with is stored as a total for some, only that level for others.
        public bool IsTotal(int record, int row) => Get(Totals, record, false) ? row <= FirstRow(record) : row == FirstRow(record);
    }
}
