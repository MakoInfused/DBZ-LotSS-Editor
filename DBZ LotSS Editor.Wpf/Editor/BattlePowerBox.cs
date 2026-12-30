using HexTools.Wpf;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// The battle power of a battler without its last two digits, which the game cuts off. The last one chooses the random range, see <see cref="RandomBattlePower"/>.
    /// </summary>
    public sealed class BattlePowerBox : HexNumberBox
    {
        public BattlePowerBox()
        {
            // Styles only count for exactly one type.
            SetResourceReference(StyleProperty, typeof(HexNumberBox));
            Multiple = Increment = RandomBattlePower.Step;
        }

        protected override long Decode(long stored) => stored - stored % RandomBattlePower.Step;
        protected override long Encode(long entered, long stored) => entered + RandomBattlePower.AmountOf(stored);
    }
}
