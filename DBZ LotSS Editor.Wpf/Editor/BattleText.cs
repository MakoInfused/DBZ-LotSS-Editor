using System.Collections.Generic;
using System.Linq;
using HexTools.Core;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// The codes of the messages in battles and the quotes of the skills. They are the ones of all texts, but a portrait has one byte more: on which side of the window it is.
    /// The program at 01:D2DC only reads that byte for the texts of this table.
    /// </summary>
    internal static class BattleText
    {
        public const int Left = 0x00, Right = 0x80;
        private const int FirstPortrait = 0xF400, LastPortrait = 0xF4FF;

        public static TextTable Table { get; } = new TextTable();

        static BattleText()
        {
            TextTable.Current.Changed += (s, e) => Update();
            Update();
        }

        private static bool IsPortrait(int code) => code >= FirstPortrait && code <= LastPortrait;

        private static void Update() => Table.Replace(TextTable.Current.Entries.Where(e => !IsPortrait(e.Key))
            .Concat(TextTable.Current.Entries.Where(e => IsPortrait(e.Key) && e.Value.Length > 0).SelectMany(e => new[]
            {
                new KeyValuePair<int, string>(e.Key << 8 | Left, Name(e.Value, "left")),
                new KeyValuePair<int, string>(e.Key << 8 | Right, Name(e.Value, "right"))
            })).ToList());

        private static string Name(string portrait, string side) => $"<{portrait.Replace("\\n", "").Trim('<', '>')} {side}>";
    }
}
