using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using HexTools.Core;
using HexTools.Core.Audio;
using HexTools.Wpf;
using Microsoft.Win32;

namespace DBZ_LotSS_Editor.Pages
{
    /// <summary>The music or the sounds of the game.</summary>
    public partial class AudioPage : UserControl
    {
        private readonly bool _isSound;

        /// <summary>What was played already, because long songs take a moment. The key has a checksum of the memory of the sound processor.</summary>
        private readonly Dictionary<string, SoundSets.Rendering> _rendered = new Dictionary<string, SoundSets.Rendering>();
        private string _shown;
        private int _request;

        public AudioPage(bool isSound)
        {
            _isSound = isSound;
            InitializeComponent();
            FieldHost.SetPage(this, isSound ? "Sound" : "Music");
            Records.ItemSource = isSound ? SoundSets.SoundList : SoundSets.MusicList;
            Records.RecordLoaded += (s, e) => Show();
            // The page lives as long as the program.
            RomDocument.Current.Changed += (s, e) => { if (IsVisible) Show(); };
            IsVisibleChanged += (s, e) => { if (IsVisible) Show(); };
            ExportButton.Click += (s, e) => Export();
            ImportButton.Click += (s, e) => Import();
            ResetButton.Click += (s, e) => Reset();
            PlaceBox.Maximum = 0xFFFFFF;
            PlaceBox.ValueEntered += (s, e) => Move((int)PlaceBox.Value);
            Records.CanEditList = true;
            Records.Editor = new RecordPage.ListEditor
            {
                Insert = Add,
                Remove = Remove,
                Resize = Resize,
                ResetMessage = $"The {Kind}s of the game get their names and their order back, and the ones which you took out of the list return. New {Kind}s stay in the ROM and are at the end."
            };
        }

        private AudioList List => AudioList.Find(_isSound);

        /// <summary>The selected entry, for <see cref="SoundSets"/>.</summary>
        private int Entry => List.EntryAt(Records.SelectedIndex);
        private string Kind => _isSound ? "sound" : "song";
        private IChangeSource Source(string name) => new ChangeSource(name, $"{(_isSound ? "Sound" : "Music")} - {Records.RecordName}");

        /// <summary>True when the selected entry is ready to be played.</summary>
        public bool IsReady => Player.Audio != null;

        private async void Show()
        {
            var rom = RomDocument.Current;
            int index = Entry;
            var memory = rom.IsOpen && index >= 0 ? SoundSets.ReadMemory(rom.Data, rom.HeaderSize, _isSound, index) : null;
            var own = memory == null ? null : SoundSets.FindOwn(rom.Data, rom.HeaderSize, _isSound, index);
            bool isEmpty = own == null && SoundSets.IsEmpty(memory, _isSound, index);
            string key = memory == null ? null : own != null ? $"{index} {own.Address} {own.Chunks} {own.LoopChunks} {own.Rate} {Checksum(rom.Data, rom.HeaderSize + own.Address, own.Size)}" : $"{index} {Checksum(memory, 0, memory.Length)}";
            // Changes of something else do not stop it.
            if (key != null && key == _shown && Player.Audio != null) return;
            _shown = key;
            int request = ++_request;

            ImportButton.IsEnabled = memory != null;
            ExportButton.IsEnabled = false;
            bool isNew = memory != null && SoundSets.IsNew(index);
            ResetButton.Visibility = own != null ? Visibility.Visible : Visibility.Collapsed;
            ResetButton.Content = isNew ? "Remove" : "Use the original";
            ResetButton.ToolTip = isNew ? $"Removes this {Kind}. Whatever plays it gets the one of the game again." : "Removes what you imported, and the game plays its own again";
            Player.Audio = null;
            Place.Visibility = own != null ? Visibility.Visible : Visibility.Collapsed;
            if (own != null) PlaceBox.Value = own.Address;
            Address.Text = memory == null || isEmpty ? "" : DescribeAddress(own, index);
            Info.Text = index < 0 || !rom.IsOpen ? "" : memory == null ? "The music of the game was not found here." : isEmpty ? "The game has no sound with this number." : "One moment…";
            if (memory == null || isEmpty) return;

            if (own != null)
            {
                var clip = SoundSets.Play(rom.Data, rom.HeaderSize, _isSound, own);
                ShowClip(clip, $"{(isNew ? (_isSound ? $"New. In the commands of the skills it is the sound {SoundSets.FindNumber(true, index, out _, out _):X2}." : "New. Choose where it plays under Database: Global, Maps or Groups.") : "Imported,")} {Describe(clip)} {SoundSets.Rates[own.Rate]:N0} Hz, {own.Size / 1024.0:N0} KB in the expanded storage.");
                return;
            }
            if (!_rendered.TryGetValue(key, out var result))
            {
                result = await Task.Run(() => SoundSets.Play(memory, _isSound, index, () => request != _request));
                if (result == null || request != _request) return;
                _rendered[key] = result;
            }
            ShowClip(result.Clip, result.IsEndless ? "Goes on until the game stops it. These are the first seconds." : Describe(result.Clip));
        }

        private string DescribeAddress(SoundSets.OwnSound own, int index)
        {
            var rom = RomDocument.Current;
            if (own != null) return "It is stored in one piece. Another address moves it there.";
            int start = SoundSets.FindStart(rom.Data, rom.HeaderSize, _isSound, index);
            return start < 0 ? "" : $"Starts at {HexConvert.ToAddress(start)}. This is only a list of its parts, which are in many places, and its instruments belong to other {Kind}s as well.";
        }

        private void ShowClip(AudioClip clip, string text)
        {
            Player.Audio = clip;
            ExportButton.IsEnabled = Player.Audio != null;
            Info.Text = Player.Audio != null ? text : "There is nothing to hear.";
        }

        private static string Describe(AudioClip clip)
        {
            string length = AudioView.Format(clip.Duration.TotalSeconds);
            return clip.LoopStart < 0 ? $"{length}, plays once." : clip.LoopStart < clip.SampleRate / 10 ? $"{length}, then it starts again." : $"{length}, then it goes on from {AudioView.Format(clip.LoopStart / (double)clip.SampleRate)}.";
        }

        private static uint Checksum(byte[] data, int start, int length)
        {
            uint sum = 2166136261;
            for (int i = start; i < start + length && i < data.Length; i++) sum = unchecked((sum ^ data[i]) * 16777619);
            return sum;
        }

        private void Export()
        {
            var dialog = new SaveFileDialog { Title = $"Export {Kind}", Filter = AudioFile.SaveFilter, FileName = ExportNames.Create(Records.ItemSource, Records) + ".wav" };
            if (dialog.ShowDialog(Window.GetWindow(this)) != true) return;
            try { Export(dialog.FileName); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Dialog.Error(this, $"The {Kind} could not be exported", ex.Message); }
        }

        public void Export(string path) => Wait(() => AudioFile.Save(path, Player.Audio));

        private void Import()
        {
            var dialog = new OpenFileDialog { Title = $"Import {Kind}", Filter = AudioFile.OpenFilter };
            if (dialog.ShowDialog(Window.GetWindow(this)) == true) Import(dialog.FileName);
        }

        public void Import(string path) => Load(path, -1);

        private void Add(int index)
        {
            var dialog = new OpenFileDialog { Title = $"Add a {Kind}", Filter = AudioFile.OpenFilter };
            if (RomDocument.Current.IsOpen && dialog.ShowDialog(Window.GetWindow(this)) == true) Load(dialog.FileName, index);
        }

        /// <summary>Adds a new entry at this place of the list and selects it.</summary>
        public void Add(int index, string name, AudioClip clip, int rate, TimeSpan? loopStart)
        {
            int entry = -1;
            Wait(() => entry = SoundSets.Add(new ChangeSource("Add", _isSound ? "Sound" : "Music"), _isSound, name, clip, rate, loopStart));
            int last = List.IndexOf(entry);
            if (index < last) SaveList(() => List.Move(last, index));
            Records.Show(List.IndexOf(entry));
        }

        private void SaveList(Action action)
        {
            try { action(); }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Dialog.Error(this, "The list could not be saved", ex.Message); }
        }

        private void Remove(int index)
        {
            if (SoundSets.IsNew(List.EntryAt(index))) Reset();
            else if (Dialog.Confirm(this, $"Take this {Kind} out of the list?", $"This only changes the list. The game still has “{Records.RecordName}” and plays it as before. “Reset the whole list” brings it back.", "Take it out"))
                SaveList(() => List.Remove(index));
        }

        /// <summary>Removes entries at the end, or adds silent ones, which can be replaced by an import.</summary>
        private void Resize(int count)
        {
            int before = List.Items.Count;
            if (count == before) return;
            var removed = Enumerable.Range(Math.Min(count, before), Math.Max(0, before - count)).Select(List.EntryAt).ToList();
            int gone = removed.Count(SoundSets.IsNew);
            if (removed.Count > 0 && !Dialog.Confirm(this, $"Remove {removed.Count} from the end?", (gone > 0 ? $"{gone} new {Kind}{(gone == 1 ? " is" : "s are")} removed from the ROM. You can undo that. " : "")
                + (gone < removed.Count ? $"{removed.Count - gone} of the game {(removed.Count - gone == 1 ? "is" : "are")} only taken out of the list." : ""), "Remove")) return;
            var source = new ChangeSource("Number of items", _isSound ? "Sound" : "Music");
            try
            {
                Wait(() => RomDocument.Current.Group(source, r =>
                {
                    foreach (int entry in removed.Where(SoundSets.IsNew)) SoundSets.Reset(source, _isSound, entry);
                    var silence = new AudioClip(SoundSets.Rates[0], new float[SoundSets.Rates[0] / 10]);
                    for (int i = before; i < count; i++) SoundSets.Add(source, _isSound, "", silence, 0, null);
                }));
            }
            catch (InvalidOperationException ex) { Dialog.Error(this, "Not everything was changed", ex.Message); }
            SaveList(() =>
            {
                foreach (int entry in removed.Where(e => !SoundSets.IsNew(e))) List.Remove(List.IndexOf(entry));
            });
            Records.Show(List.Items.Count - 1);
        }

        /// <param name="place">Where the new entry goes, or -1 to replace the selected one.</param>
        private void Load(string path, int place)
        {
            bool isNew = place >= 0;
            const double shortest = 0.02;
            try
            {
                AudioClip clip = null;
                Wait(() => clip = AudioFile.Load(path));
                if (clip.Duration.TotalSeconds < shortest || clip.Peak == 0) throw new FormatException("There is nothing to hear in this file.");
                if (!AskOptions(clip, isNew, out int rate, out var loopStart)) return;
                if (isNew) Add(place, Path.GetFileNameWithoutExtension(path), clip, rate, loopStart);
                else Import(clip, rate, loopStart);
            }
            catch (Exception ex) when (ex is IOException || ex is FormatException || ex is NotSupportedException || ex is UnauthorizedAccessException || ex is InvalidOperationException)
            {
                Dialog.Error(this, $"The {Kind} was not imported", ex.Message);
            }
        }

        public void Import(AudioClip clip, int rate, TimeSpan? loopStart) =>
            Wait(() => SoundSets.Write(Source("Import"), _isSound, Entry, clip, rate, loopStart));

        /// <summary>Moves the selected entry, which has to be an imported one.</summary>
        public void Move(int address)
        {
            try { Wait(() => SoundSets.Move(Source("Address"), _isSound, Entry, address)); }
            catch (InvalidOperationException ex)
            {
                if (SoundSets.FindOwn(RomDocument.Current.Data, RomDocument.Current.HeaderSize, _isSound, Entry) is SoundSets.OwnSound own) PlaceBox.Value = own.Address;
                Dialog.Error(this, $"The {Kind} cannot be moved there", ex.Message);
            }
        }

        private static void Wait(Action action)
        {
            Mouse.OverrideCursor = Cursors.Wait;
            try { action(); }
            finally { Mouse.OverrideCursor = null; }
        }

        private bool AskOptions(AudioClip clip, bool isNew, out int rate, out TimeSpan? loopStart)
        {
            const int largeSong = 1024 * 1024;
            var rom = RomDocument.Current;
            int index = Entry;
            bool mustEnd = !isNew && !_isSound && SoundSets.Ends(rom.Data, rom.HeaderSize, index);
            bool repeats = !mustEnd && (!_isSound || !isNew && ( Player.Audio?.LoopStart >= 0 || _rendered.TryGetValue(_shown ?? "", out var shown) && shown.IsEndless));

            var window = new DialogWindow(this, isNew ? $"Add this {Kind}?" : $"Import this {Kind}?");
            window.AddMessage($"{AudioView.Format(clip.Duration.TotalSeconds)} long. It is stored in the expanded storage and plays in mono{(isNew ? "" : $", in place of the {Kind} of the game")}.");

            string[] names = { "Low", "Medium", "High" };
            var quality = new ComboBox { Margin = new Thickness(0, 4, 0, 0) };
            for (int i = 0; i < SoundSets.Rates.Count; i++)
                quality.Items.Add($"{(SoundSets.Rates.Count == names.Length ? names[i] + ": " : "")}{SoundSets.Rates[i]:N0} Hz, {SoundSets.GetSize(clip.Duration, i) / 1024.0:N0} KB");
            int best = SoundSets.Rates.Count - 1;
            quality.SelectedIndex = best > 0 && SoundSets.GetSize(clip.Duration, best) > largeSong ? best - 1 : best;
            window.Add(new TextBlock { Text = "Quality", Margin = new Thickness(0, 14, 0, 0) });
            window.Add(quality);

            var repeat = new CheckBox { Content = "Repeat it", IsChecked = repeats, IsEnabled = !mustEnd, Margin = new Thickness(0, 14, 0, 0) };
            window.Add(repeat);
            if (mustEnd) window.AddMessage("The game waits until this one is over, so it cannot be repeated. A long one makes the game wait longer.");
            var from = new TextBox { Text = (Math.Max(0, clip.LoopStart) / (double)clip.SampleRate).ToString("0.###", CultureInfo.CurrentCulture), Margin = new Thickness(0, 4, 0, 0), ToolTip = "What is in front of this time plays only once. 0 repeats everything." };
            var fromLabel = new TextBlock { Text = "Repeat from this second on", Margin = new Thickness(0, 10, 0, 0) };
            if (!mustEnd)
            {
                window.Add(fromLabel);
                window.Add(from);
            }
            void ShowFrom() => from.IsEnabled = fromLabel.IsEnabled = repeat.IsChecked == true;
            repeat.Click += (s, e) => ShowFrom();
            ShowFrom();

            double start = 0;
            window.AddButton(isNew ? "Add" : "Import", true, false, () =>
            {
                if (repeat.IsChecked == true && (!TryParse(from.Text, out start) || start < 0 || start > clip.Duration.TotalSeconds - 0.1))
                {
                    Dialog.Message(window, "This is not possible", $"The time to repeat from has to be between 0 and {clip.Duration.TotalSeconds - 0.1:0.#} seconds.");
                    return;
                }
                window.DialogResult = true;
            });
            window.AddButton("Cancel", false, true);
            bool accepted = window.ShowDialog() == true;
            rate = quality.SelectedIndex;
            loopStart = repeat.IsChecked == true ? TimeSpan.FromSeconds(start) : (TimeSpan?)null;
            return accepted;
        }

        /// <summary>Both a point and a comma are fine.</summary>
        private static bool TryParse(string text, out double value) => double.TryParse(text.Trim().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out value);

        private void Reset()
        {
            if (SoundSets.IsNew(Entry))
            {
                if (Dialog.Confirm(this, $"Remove this {Kind}?", $"“{Records.RecordName}” is removed from the ROM. {(_isSound ? "Scripts which play it play another sound then." : "Maps, groups and places with it get the song of the game again.")} You can undo this.", "Remove")) ResetSelected();
                return;
            }
            if (!Dialog.Confirm(this, $"Use the original {Kind}?", $"The game plays its own {Kind} again, and the one you imported is removed. You can undo this.", "Use the original")) return;
            ResetSelected();
        }

        public void ResetSelected()
        {
            try { SoundSets.Reset(Source("Original"), _isSound, Entry); }
            catch (InvalidOperationException ex) { Dialog.Error(this, "This change is not possible", ex.Message); }
        }
    }
}
