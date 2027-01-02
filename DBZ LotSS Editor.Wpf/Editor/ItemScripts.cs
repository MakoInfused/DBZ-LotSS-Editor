using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using HexTools.Core;
using HexTools.Wpf;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// What the items do. The game has a list of steps for most of them, which are pieces of its program. With the option "Item commands" on the Global page,
    /// an item can get a list of its own. The steps, their addresses and the routine for that are in Scripts_Items.json.
    /// </summary>
    internal static class ItemScripts
    {
        public const string FileName = "Scripts_Items.json", Module = "ItemCommands";

        public static StepLibrary Library { get; private set; }
        private static int CodeBank;

        public static string Load(string path, byte[] builtIn)
        {
            string problem = null;
            StepFormat format = null;
            if (File.Exists(path))
            {
                try { format = Parse(File.ReadAllBytes(path)); }
                catch (Exception ex) when (ex is Newtonsoft.Json.JsonException || ex is IOException || ex is UnauthorizedAccessException || ex is FormatException)
                {
                    problem = $"{FileName}: {ex.Message}";
                }
            }
            if (format == null) format = Parse(builtIn);
            CodeBank = format.Banks.ToOffset(format.Bank);
            Library = new StepLibrary(RomDocument.Current, format) { FindRoutine = FindRoutine, NameScript = Name, Undo = program => GameOption.Undo(program, CodeBank), Prepare = (source, needs) => CommandRoutine.Guests.Set(source, needs.Contains(CommandRoutine.Guests.Module)) };
            return problem;
        }

        private static StepFormat Parse(byte[] content) => StepFormat.Parse(Encoding.UTF8.GetString(content).TrimStart('\uFEFF'));

        public static string Name(int item)
        {
            var items = DefinitionCatalog.Find("Items").Items;
            return item < items.Count ? items[item].Name : $"Item {item:X2}";
        }

        private static int FindRoutine()
        {
            var rom = RomDocument.Current;
            return ExpandedStorage.IsEnabled(rom) ? AddressBook.ReadTable(rom.Data, rom.HeaderSize) is AddressTable table ? AddressBook.FindBlock(table, Module) : -1 : -1;
        }

        public static bool IsEnabled => Library.IsInstalled;

        /// <summary>Installs the routine, as one undo step.</summary>
        /// <exception cref="InvalidOperationException">There is no space for it.</exception>
        public static void Enable(IChangeSource source)
        {
            var rom = RomDocument.Current;
            if (IsEnabled) return;
            if (!ExpandedStorage.IsEnabled(rom)) throw new InvalidOperationException(ExpandedStorage.NeedsBank(rom, "the commands of all items and the routine for them") + ExpandedStorage.Advice(rom));
            // The game can only reach the routine through a small jump in the bank of the items.
            var hook = ExpandedStorage.FindOriginal(rom.Data, rom.HeaderSize, Library.HookLength).LastOrDefault(c => c.Address >= CodeBank && c.Address + c.Length <= CodeBank + 0x8000);
            if (hook == null) throw new InvalidOperationException("There are no free bytes left in the bank with the code of the items, probably because of a patch.");
            rom.Group(source, r =>
            {
                var work = new RomWorkspace();
                int bank = work.ReserveBank(Module, hook.Address);
                if (bank < 0) throw new InvalidOperationException("There is no empty bank for the item commands. " + ExpandedStorage.Advice(rom));
                work.Commit(source);
                Library.Install(source, bank, hook.Address);
            });
        }

        /// <summary>Gives all items their original code again and removes the routine.</summary>
        public static void Disable(IChangeSource source)
        {
            int bank = FindRoutine();
            if (bank < 0) return;
            RomDocument.Current.Group(source, r =>
            {
                Library.Uninstall(source);
                var work = new RomWorkspace();
                var table = work.ReadTable(false);
                AddressBook.Remove(table, Module, bank);
                work.Save(table);
                work.Commit(source);
            });
        }

        public static void Connect(ScriptEditor editor)
        {
            editor.Library = Library;
            editor.FindValues = (entry, line, argument, view) => argument.Values == Conversations.ListName ? Conversations.List : null;
            editor.NameEntry = entry => Name(entry.Index);
            editor.Banner = entry => entry == null ? null : CreateBanner(editor, entry.Index);
        }

        private static ScriptBanner CreateBanner(ScriptEditor editor, int item)
        {
            IChangeSource Source(string name) => new ChangeSource(name, $"Items - {Name(item)}");
            void Run(Action action)
            {
                try { action(); }
                catch (InvalidOperationException ex) { Dialog.Error(editor, "This change is not possible", ex.Message); }
                editor.Refresh();
            }
            if (Library.IsConverted(item))
                return new ScriptBanner
                {
                    Text = "This item has its own commands. They can be added, removed and moved freely. Where it can be used, and whether an ally or a card is chosen for it, is set under “Effects” on the General tab. The description of the item does not change by itself.",
                    Button = "Use the original code",
                    ButtonHint = "Deletes the commands and brings back the game code of this item",
                    Click = () =>
                    {
                        if (Dialog.Confirm(editor, "Use the original code again?", $"The commands of {Name(item)} will be lost, and the item does the same as in the original game. You can undo this.", "Use the original code"))
                            Run(() => Library.Restore(Source("Original code"), item));
                    }
                };
            if (!Library.HasCommands(item))
            {
                const string single = "This item is a single piece of game code. When it has values, they can be changed right away. ";
                return IsEnabled
                    ? new ScriptBanner
                    {
                        Text = single + "It can get commands of its own, without a change to other items.",
                        Button = "Convert to commands",
                        ButtonHint = "Gives this item its own list of commands, to which others can be added. An item without an effect starts with a text and is used up. It can be changed back.",
                        Click = () => Run(() => Library.Convert(Source("Convert to commands"), item))
                    }
                    : new ScriptBanner { Text = single + "To give it commands of its own, turn on “Item commands” on the Global page first." };
            }
            const string about = "This item runs the original game code, shown here as commands. Values can be changed right away, but the description of the item does not change by itself. ";
            return IsEnabled
                ? new ScriptBanner { Text = about + "To add, remove or move commands, convert it first.", Button = "Convert to commands", ButtonHint = "Replaces the game code of this item with a list of commands which does the same. It can be changed back.", Click = () => Run(() => Library.Convert(Source("Convert to commands"), item)) }
                : new ScriptBanner { Text = about + "To add, remove or move commands, turn on “Item commands” on the Global page first." };
        }

        public static ScriptChoice[] ForItem(int item) => new[] { new ScriptChoice { Entry = item } };
        public static int Count => Library.Program?.Entries.Count ?? 0;
        public static IReadOnlyList<string> ConvertedNames => Library.Converted.Select(Name).ToList();
    }
}
