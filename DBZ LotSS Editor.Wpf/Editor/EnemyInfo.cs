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
    /// The player can look at the values of the enemies in a battle. The program refuses that while certain battlers are the first enemy: it compares their numbers one
    /// after the other, with room for 8. More of them fit into the same place as a list. EnemyInfo.json has both kinds of the code, with "??" for the numbers.
    /// </summary>
    internal static class EnemyInfo
    {
        public const string FileName = "EnemyInfo.json";
        private const string Number = "??";

        private sealed class Settings
        {
            public string Address { get; set; }
            public string Original { get; set; }

            /// <summary>For more battlers. As long as the original code.</summary>
            public string Long { get; set; }

            /// <summary>For places which are not used.</summary>
            public string Nobody { get; set; }
        }

        private static Settings _settings;

        /// <returns>What is wrong with the file, or null.</returns>
        public static string Load(string path, byte[] builtIn)
        {
            string problem = null;
            try
            {
                if (File.Exists(path))
                {
                    _settings = Parse(File.ReadAllText(path));
                    return null;
                }
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException || ex is FormatException)
            {
                problem = $"{FileName}: {ex.Message}";
            }
            _settings = Parse(Encoding.UTF8.GetString(builtIn).TrimStart('\uFEFF'));
            return problem;
        }

        private static Settings Parse(string text)
        {
            var settings = JsonConvert.DeserializeObject<Settings>(text);
            if (settings?.Original == null || settings.Original.Length % 2 != 0 || settings.Original.Length != settings.Long?.Length) throw new FormatException("Both kinds of the code have to be equally long.");
            HexConvert.ToInt(settings.Address);
            HexConvert.ToInt(settings.Nobody);
            return settings;
        }

        private static IEnumerable<string> Split(string code) => Enumerable.Range(0, code.Length / 2).Select(i => code.Substring(i * 2, 2));

        /// <summary>The numbers when the code is there, or null.</summary>
        private static List<int> Read(byte[] data, int header, string code)
        {
            int at = header + HexConvert.ToInt(_settings.Address), nobody = HexConvert.ToInt(_settings.Nobody);
            var parts = Split(code).ToList();
            if (at + parts.Count > data.Length || parts.Where((p, i) => p != Number && Convert.ToByte(p, 16) != data[at + i]).Any()) return null;
            return Enumerable.Range(0, parts.Count).Where(i => parts[i] == Number && data[at + i] != nobody).Select(i => (int)data[at + i]).Distinct().ToList();
        }

        private static List<int> Read(byte[] data, int header) => Read(data, header, _settings.Original) ?? Read(data, header, _settings.Long);

        /// <summary>False when no ROM is open, or when a patch has changed the program there.</summary>
        public static bool CanChange => RomDocument.Current.IsOpen && Read(RomDocument.Current.Data, RomDocument.Current.HeaderSize) != null;

        /// <summary>How many battlers can hide their values.</summary>
        public static int Maximum => Split(_settings.Long).Count(p => p == Number);

        /// <summary>True when the player cannot look at the values while this battler is the first enemy.</summary>
        public static bool IsHidden(int battler) => CanChange && Read(RomDocument.Current.Data, RomDocument.Current.HeaderSize).Contains(battler);

        /// <exception cref="InvalidOperationException">There are too many, or the program was changed there.</exception>
        public static void SetHidden(IChangeSource source, int battler, bool isHidden)
        {
            var work = new RomWorkspace();
            var battlers = Read(work.Data, work.Header) ?? throw new InvalidOperationException("The program is not the one of the original game there, probably because of a patch. So this cannot be changed.");
            if (battlers.Contains(battler) == isHidden) return;
            if (isHidden) battlers.Add(battler);
            else battlers.Remove(battler);
            string code = battlers.Count <= Split(_settings.Original).Count(p => p == Number) ? _settings.Original : _settings.Long;
            if (battlers.Count > Split(code).Count(p => p == Number)) throw new InvalidOperationException($"Only {Maximum} battlers can hide their values. Turn it off for another one first.");
            int next = 0;
            work.Write(HexConvert.ToInt(_settings.Address), Split(code).Select(p => p != Number ? Convert.ToByte(p, 16) : (byte)(next < battlers.Count ? battlers[next++] : HexConvert.ToInt(_settings.Nobody))).ToArray());
            work.Commit(source);
        }
    }
}
