using System;

namespace DBZ_LotSS_Editor
{
    /// <summary>A number or an option of an effect.</summary>
    internal sealed class EffectKindValue
    {
        public string Name, Hint;

        /// <summary>The text of the box for an option. Null for a number.</summary>
        public string Choice;
        public int Minimum = 1, Maximum = 0xFF;
        public Func<SkillBoost, int> Get;
        public Action<SkillBoost, int> Set;
    }

    /// <summary>An effect which can be added to any skill, once.</summary>
    internal sealed class EffectKind
    {
        public string Name, Hint;
        public Func<SkillBoost, bool> IsOn;

        /// <summary>Turns it on with usual values, or off.</summary>
        public Action<SkillBoost> Add, Remove;
        public EffectKindValue[] Values = new EffectKindValue[0];

        /// <summary>It has a list of battlers instead of values.</summary>
        public bool HasChanges;

        public static readonly EffectKind[] All =
        {
            new EffectKind
            {
                Name = "Change battler", HasChanges = true,
                Hint = "The user becomes another battler until the battle is over, like Goku with the Kaioken. The sprite, portrait, name and skills are the ones of the new battler, but HP and KI stay. The first line which fits counts, and nothing happens when both are the same. For a new form, change a battler which the game does not use on the Battlers page. In the script, “Change battler” can show it during the skill already.",
                IsOn = a => a.Changes.Count > 0, Add = a => a.Changes.Add(new BattlerChange()), Remove = a => a.Changes.Clear()
            },
            new EffectKind
            {
                Name = "More battle power", Hint = "Raises the battle power of the user until the battle is over, right after the skill, also when it misses.",
                IsOn = a => a.Percent > 0 || a.Points > 0, Add = a => { a.Percent = 50; a.IsOnce = true; }, Remove = a => a.Percent = a.Points = 0,
                Values = new[]
                {
                    new EffectKindValue { Name = "More battle power (%)", Hint = "50 makes 150 % of the battle power at that time", Minimum = 0, Maximum = SkillBoost.MostPercent, Get = a => a.Percent, Set = (a, v) => a.Percent = v },
                    new EffectKindValue { Name = "More battle power (points)", Hint = "Is added on top of the percentage. The highest battle power is 9,999,999, or the limit on the Global page.", Minimum = 0, Maximum = SkillBoost.MostPoints, Get = a => a.Points, Set = (a, v) => a.Points = v },
                    new EffectKindValue { Name = "In each battle", Choice = "Only once", Hint = "Nothing happens when the battle power of the battler was raised before in this battle, also by an item. Without this, it goes up with every use.", Get = a => a.IsOnce ? 1 : 0, Set = (a, v) => a.IsOnce = v != 0 }
                }
            },
            new EffectKind
            {
                Name = "More defense", Hint = "Raises the defense until the battle is over, right after the skill, also when it misses.",
                IsOn = a => a.MoreDefense > 0, Add = a => a.MoreDefense = 20, Remove = a => a.MoreDefense = 0,
                Values = new[]
                {
                    new EffectKindValue { Name = "More defense", Hint = "The highest defense is 255.", Get = a => a.MoreDefense, Set = (a, v) => a.MoreDefense = v },
                    new EffectKindValue { Name = "For whom", Choice = "Anybody on this side", Hint = "Chooses one of the battlers on the side of the user at random. Without this, it is for the user.", Get = a => a.IsForAnybody ? 1 : 0, Set = (a, v) => a.IsForAnybody = v != 0 }
                }
            },
            new EffectKind
            {
                Name = "Less defense", Hint = "Lowers the defense of the target until the battle is over, every time the skill hits.",
                IsOn = a => a.LessDefense > 0, Add = a => a.LessDefense = 25, Remove = a => a.LessDefense = 0,
                Values = new[] { new EffectKindValue { Name = "Less defense (%)", Hint = "25 leaves three quarters.", Maximum = 100, Get = a => a.LessDefense, Set = (a, v) => a.LessDefense = v } }
            },
            new EffectKind
            {
                Name = "Stun", Hint = "When the skill hits, the target cannot act for some turns.",
                IsOn = a => a.StunChance > 0, Add = a => { a.StunChance = 50; a.StunRounds = 1; }, Remove = a => a.StunChance = 0,
                Values = new[]
                {
                    new EffectKindValue { Name = "Chance (%)", Hint = "How often it works when the skill hits", Maximum = 100, Get = a => a.StunChance, Set = (a, v) => a.StunChance = v },
                    new EffectKindValue { Name = "Turns", Hint = "They are added when the target is stunned already.", Maximum = SkillBoost.MostRounds, Get = a => a.StunRounds, Set = (a, v) => a.StunRounds = v }
                }
            },
            new EffectKind
            {
                Name = "Drain HP", Hint = "When the skill hits, the user takes HP of the target, up to the own maximum. It never defeats anybody.",
                IsOn = a => a.DrainedHealth > 0, Add = a => a.DrainedHealth = 25, Remove = a => a.DrainedHealth = 0,
                Values = new[] { new EffectKindValue { Name = "Part of the HP (%)", Hint = "Counts from what the target has left after the damage.", Maximum = SkillBoost.MostDrained, Get = a => a.DrainedHealth, Set = (a, v) => a.DrainedHealth = v } }
            },
            new EffectKind
            {
                Name = "Drain KI", Hint = "When the skill hits, the target loses KI. The user does not get it.",
                IsOn = a => a.DrainedKi > 0, Add = a => a.DrainedKi = 25, Remove = a => a.DrainedKi = 0,
                Values = new[] { new EffectKindValue { Name = "Part of the KI (%)", Hint = "Counts from the highest KI of the target.", Maximum = 100, Get = a => a.DrainedKi, Set = (a, v) => a.DrainedKi = v } }
            },
            new EffectKind
            {
                Name = "Use up all KI", Hint = "The user has no KI left after the skill, also when it misses.",
                IsOn = a => a.UsesAllKi, Add = a => a.UsesAllKi = true, Remove = a => a.UsesAllKi = false
            }
        };
    }
}
