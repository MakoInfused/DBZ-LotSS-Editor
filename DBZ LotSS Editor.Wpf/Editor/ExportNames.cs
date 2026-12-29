using System.IO;
using System.Linq;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor
{
    /// <summary>The names which are suggested for exported files: list, number as it is shown in the list, and name. For example Flyers_00_Goku.</summary>
    internal static class ExportNames
    {
        /// <param name="definition">Name of the list, such as SpriteEditor.Flyers.</param>
        /// <param name="name">Used in place of the name of the selected entry.</param>
        public static string Create(string definition, RecordPage records, string name = null) => Create(definition, records.SelectedIndex, name ?? records.RecordName);

        public static string Create(string definition, int index, string name)
        {
            var invalid = Path.GetInvalidFileNameChars();
            return string.Concat($"{definition.Substring(definition.IndexOf('.') + 1)}_{index:X2}_{name}".Select(c => invalid.Contains(c) ? '-' : c));
        }
    }
}
