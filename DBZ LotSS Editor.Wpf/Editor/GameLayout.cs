using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Reflection;
using System.Windows;
using System.Windows.Markup;
using HexTools.Core;
using Newtonsoft.Json;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// Where things are in the ROM, from GameLayout.json. All addresses are without the 512 byte header of some files.
    /// The editor has no game data of its own: whatever it shows is read from the ROM at these places.
    /// </summary>
    public static class GameLayout
    {
        public const string FileName = "GameLayout.json";

        private static readonly Dictionary<string, int> Defaults = new Dictionary<string, int>(), Values = new Dictionary<string, int>();

        /// <param name="builtIn">Used for everything which is missing in the file.</param>
        /// <returns>What is wrong with the file, or null.</returns>
        public static string Load(string path, byte[] builtIn)
        {
            Defaults.Clear();
            Values.Clear();
            Read(builtIn, Defaults);
            if (!File.Exists(path)) return null;
            try
            {
                Read(File.ReadAllBytes(path), Values);
                return null;
            }
            catch (Exception ex) when (ex is JsonException || ex is IOException || ex is UnauthorizedAccessException || ex is FormatException)
            {
                Values.Clear();
                return $"{FileName}: {ex.Message}";
            }
        }

        private static void Read(byte[] content, Dictionary<string, int> target)
        {
            var sections = JsonConvert.DeserializeObject<Dictionary<string, Dictionary<string, string>>>(Encoding.UTF8.GetString(content).TrimStart('\uFEFF'));
            if (sections == null) return;
            foreach (var section in sections)
                foreach (var entry in section.Value ?? new Dictionary<string, string>())
                    target[section.Key + "." + entry.Key] = HexConvert.ToInt(entry.Value);
        }

        /// <summary>The address in the open ROM. Tables which got more rows are somewhere else.</summary>
        /// <param name="name">Section and name, for example Characters.Name.</param>
        public static int Get(string name) => GameTables.Locate(name, GetOriginal(name));

        private static int GetOriginal(string name) =>
            Values.TryGetValue(name, out int value) || Defaults.TryGetValue(name, out value) ? value
                : throw new KeyNotFoundException($"{FileName} has no entry {name}.");
    }

    /// <summary>Uses an address of <see cref="GameLayout"/> in XAML: Offset="{local:Address Characters.Name}".</summary>
    [MarkupExtensionReturnType(typeof(int))]
    public sealed class AddressExtension : MarkupExtension
    {
        public AddressExtension() { }
        public AddressExtension(string name) => Name = name;

        [ConstructorArgument("name")]
        public string Name { get; set; }

        public override object ProvideValue(IServiceProvider serviceProvider)
        {
            // The pages live as long as the program, and the address can be another one in the next ROM.
            if (serviceProvider?.GetService(typeof(IProvideValueTarget)) is IProvideValueTarget place && place.TargetObject is DependencyObject target)
            {
                string name = Name;
                if (place.TargetProperty is DependencyProperty dependency) GameTables.Moved += (s, e) => target.SetValue(dependency, GameLayout.Get(name));
                else if (place.TargetProperty is PropertyInfo property) GameTables.Moved += (s, e) => property.SetValue(target, GameLayout.Get(name));
            }
            return GameLayout.Get(Name);
        }
    }
}
