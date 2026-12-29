using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using HexTools.Core;
using Newtonsoft.Json;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// How the buttons below a message are arranged, from TextButtons.json. The buttons themselves come from the font table:
    /// every entry which is not on a keyboard has one. This file can only group them and give them better names.
    /// </summary>
    internal sealed class TextButtons
    {
        public const string FileName = "TextButtons.json";

        public sealed class Group
        {
            public string Name { get; set; }

            /// <summary>Single codes, in the order they are shown.</summary>
            public List<string> Codes { get; set; }

            /// <summary>A range of codes. Without this and <see cref="Codes"/> it is for everything that is left.</summary>
            public string From { get; set; }
            public string To { get; set; }

            /// <summary>Set to take only entries which are written in brackets, or only the others.</summary>
            public bool? InBrackets { get; set; }

            /// <summary>What to draw from the ROM: Portrait, Tile, or nothing.</summary>
            public string Picture { get; set; }

            public IEnumerable<int> Select(IEnumerable<int> codes, TextTable table)
            {
                var found = Codes != null ? Codes.Select(HexConvert.ToInt).Where(codes.Contains)
                    : From != null ? codes.Where(c => c >= HexConvert.ToInt(From) && c <= HexConvert.ToInt(To ?? From))
                    : codes;
                return InBrackets == null ? found : found.Where(c => table.Entries[c].StartsWith("<", StringComparison.Ordinal) == InBrackets);
            }
        }

        public sealed class Button
        {
            public string Code { get; set; }
            public string Name { get; set; }
            public string Description { get; set; }

            /// <summary>Another code which is inserted behind it.</summary>
            public string FollowedBy { get; set; }
        }

        public List<Group> Groups { get; set; } = new List<Group>();
        public List<Button> Buttons { get; set; } = new List<Button>();

        public static TextButtons Current { get; private set; } = new TextButtons();

        public Button Find(int code) => Buttons.FirstOrDefault(b => HexConvert.ToInt(b.Code) == code);

        /// <param name="builtIn">Used when the file is missing or damaged.</param>
        /// <returns>What is wrong with the file, or null.</returns>
        public static string Load(string path, byte[] builtIn)
        {
            string problem = null;
            try
            {
                if (File.Exists(path))
                {
                    Current = Parse(File.ReadAllBytes(path));
                    return null;
                }
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException || ex is FormatException)
            {
                problem = $"{FileName}: {ex.Message}";
            }
            Current = Parse(builtIn);
            return problem;
        }

        private static TextButtons Parse(byte[] content)
        {
            var file = JsonConvert.DeserializeObject<TextButtons>(Encoding.UTF8.GetString(content).TrimStart('\uFEFF')) ?? new TextButtons();
            file.Groups = file.Groups ?? new List<Group>();
            file.Buttons = file.Buttons ?? new List<Button>();
            // Reports wrong numbers now and not when they are needed.
            foreach (string code in file.Groups.SelectMany(g => (g.Codes ?? new List<string>()).Concat(new[] { g.From, g.To }))
                .Concat(file.Buttons.SelectMany(b => new[] { b.Code, b.FollowedBy })).Where(c => c != null)) HexConvert.ToInt(code);
            return file;
        }
    }
}
