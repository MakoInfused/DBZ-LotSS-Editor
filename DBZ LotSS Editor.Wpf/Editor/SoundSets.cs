using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using HexTools.Core;
using HexTools.Core.Audio;
using HexTools.Wpf;
using Newtonsoft.Json;

namespace DBZ_LotSS_Editor
{
    /// <summary>
    /// The music and the sounds. The game has two sets of them, one for the maps and one for the battles, and sends a whole set to the sound processor.
    /// An imported one is much too long for that, so it stays in the expanded storage and a small routine sends it while it plays.
    /// New songs and sounds are always imported ones. They have the same number in both sets, behind the last one of the game.
    /// Audio.json has the addresses and the routine, Documents/audio.md explains both.
    /// </summary>
    internal static class SoundSets
    {
        public const string FileName = "Audio.json", MusicList = "Music", SoundList = "Sounds", Module = "AudioRoutine", DataModule = "Audio";
        private const int BankSize = 0x8000, MemorySize = 0x10000, LongLength = 3;

        /// <summary>Banks for the two sets. The routine is behind the second one, and the last one has the names of new entries.</summary>
        private const int BankCount = 5, SetBanks = 2, RoutineBank = 3, NameBank = 4;
        private const int NameLength = 32, SoundNames = 0x1000;

        /// <summary>What is sent at once: 7 blocks of samples. A part of the memory of the sound processor has 8 of these.</summary>
        private const int ChunkLength = 7 * BrrCodec.BlockSize, ChunkSamples = 7 * BrrCodec.BlockSamples, PartChunks = 8, ChunksPerBank = BankSize / ChunkLength;
        private const int RecordLength = 16;

        #region Settings

        private sealed class Change
        {
            public string Address { get; set; }

            /// <summary>What the game has there. Null when nothing is there yet.</summary>
            public string Original { get; set; }
            public string Data { get; set; }
        }

        private sealed class SetSettings
        {
            public string Name { get; set; }

            /// <summary>Where the program has the address and the bank of the set.</summary>
            public string Address { get; set; }
            public string Bank { get; set; }

            /// <summary>Tables in the memory of the sound processor.</summary>
            public string Songs { get; set; }
            public int SongCount { get; set; }

            /// <summary>Songs set the echo, which the sounds have as well. This one is usually heard before them.</summary>
            public int UsualSong { get; set; }
            public string Sounds { get; set; }
            public int SoundCount { get; set; }

            /// <summary>Longer tables in a free place, which the program uses as soon as something is imported.</summary>
            public string LongSongs { get; set; }
            public string LongSounds { get; set; }

            /// <summary>The song and the sound which play the imported data, for each sample rate.</summary>
            public List<string> OwnSongs { get; set; }
            public List<string> OwnSounds { get; set; }
            public List<Change> Changes { get; set; }
        }

        private sealed class Hook
        {
            public string Address { get; set; }
            public string Original { get; set; }

            /// <summary>The routine which is called instead, or the changed bytes.</summary>
            public string Entry { get; set; }
            public string Changed { get; set; }
        }

        private sealed class RoutineSettings
        {
            public string Code { get; set; }

            /// <summary>The bytes of the code which are its own bank.</summary>
            public List<int> BankAt { get; set; }
            public string Address { get; set; }

            /// <summary>The list of the imported data: 16 bytes for every number. The sounds have their own part, and so has the second set.</summary>
            public string Table { get; set; }
            public string SoundsAt { get; set; }
            public string SetLength { get; set; }
            public string SoundSetLength { get; set; }
            public List<Hook> Hooks { get; set; }
        }

        private sealed class Settings
        {
            public string Start { get; set; }
            public List<int> Rates { get; set; }
            public string PhrasePointer { get; set; }
            public string PhraseCounter { get; set; }
            public string ActiveSounds { get; set; }
            public string EndSignal { get; set; }

            /// <summary>What the main processor sends to stop a song.</summary>
            public string StopSong { get; set; }

            /// <summary>Where the program of the sound processor has the addresses of its tables: the one of the songs, less 2 bytes, and the one of the sounds.</summary>
            public string SongTableAt { get; set; }
            public string SoundTableAt { get; set; }

            /// <summary>The highest possible numbers.</summary>
            public int LastSong { get; set; }
            public int LastSound { get; set; }

            /// <summary>How loud the game plays imported data, compared to the file.</summary>
            public float MusicVolume { get; set; }
            public float SoundVolume { get; set; }
            public List<SetSettings> Sets { get; set; }
            public RoutineSettings Routine { get; set; }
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
            if (settings?.Sets == null || settings.Sets.Count != 2 || settings.Rates == null || settings.Routine?.Hooks == null || settings.Routine.BankAt == null || settings.Routine.SoundSetLength == null || settings.SongTableAt == null || settings.SoundTableAt == null || settings.LastSong <= 0 || settings.LastSound <= 0 || settings.Sets.Any(s => s.LongSongs == null || s.LongSounds == null)) throw new FormatException("The addresses or the routine are missing.");
            if (settings.Sets.Any(s => s.Changes == null || s.OwnSongs?.Count != settings.Rates.Count || s.OwnSounds?.Count != settings.Rates.Count)) throw new FormatException("Something is missing for one of the sample rates.");
            return settings;
        }

        private static byte[] Bytes(string hex) => Enumerable.Range(0, hex.Length / 2).Select(i => Convert.ToByte(hex.Substring(i * 2, 2), 16)).ToArray();
        private static int At(string address) => HexConvert.ToInt(address);
        private static int U16(byte[] data, int at) => at >= 0 && at + 1 < data.Length ? data[at] | data[at + 1] << 8 : 0;

        #endregion

        /// <summary>The sample rates to choose from.</summary>
        public static IReadOnlyList<int> Rates => _settings.Rates;

        /// <summary>Bytes which a sound of this length needs.</summary>
        public static int GetSize(TimeSpan duration, int rate) => (int)Math.Ceiling(duration.TotalSeconds * _settings.Rates[rate] / ChunkSamples) * ChunkLength;

        public static int GameCount(bool isSound) => _settings.Sets.Sum(s => Count(s, isSound));
        private static int FirstNew(bool isSound) => _settings.Sets.Max(s => Count(s, isSound)) + 1;
        private static int Last(bool isSound) => isSound ? _settings.LastSound : _settings.LastSong;

        /// <summary>
        /// The set and the number in it for an entry. The ones of the game are numbered from 0 on, with both sets behind each other. For a new one it is the number
        /// in the game and <see cref="New"/>, and the set is the first one, but it is in both.
        /// </summary>
        private static int Split(bool isSound, int index, out int number)
        {
            int first = Count(_settings.Sets[0], isSound);
            if (index >= New)
            {
                number = index - New;
                return 0;
            }
            number = (index < first ? index : index - first) + 1;
            return index < first ? 0 : 1;
        }

        /// <summary>The entries which are not in the original game start here.</summary>
        public const int New = 0x100;
        public static bool IsNew(int index) => index >= New;
        private static IEnumerable<int> SetsOf(bool isSound, int index, int set) => IsNew(index) ? Enumerable.Range(0, _settings.Sets.Count) : new[] { set };

        private static List<int> NewNumbers(byte[] data, int header, bool isSound)
        {
            int banks = FindRoutine(data, header);
            // A ROM of an older version has other places, but nothing new.
            if (banks < 0 || !IsUpToDate(data, header, banks)) return new List<int>();
            return Enumerable.Range(FirstNew(isSound), Last(isSound) - FirstNew(isSound) + 1).Where(n => U16(data, header + Record(banks, isSound, 0, n) + 3) != 0).ToList();
        }

        /// <summary>The new entries of the open ROM with their numbers, in the order of the list.</summary>
        public static IReadOnlyList<KeyValuePair<int, string>> ReadNew(bool isSound)
        {
            var rom = RomDocument.Current;
            if (!rom.IsOpen) return new KeyValuePair<int, string>[0];
            int banks = FindRoutine(rom.Data, rom.HeaderSize);
            return NewNumbers(rom.Data, rom.HeaderSize, isSound).Select(n => new KeyValuePair<int, string>(n, ReadName(rom.Data, rom.HeaderSize, banks, isSound, n))).ToList();
        }

        /// <summary>The number which the game uses for an entry, and whether it is for the maps, the battles or both.</summary>
        public static int FindNumber(bool isSound, int index, out bool isForMaps, out bool isForBattles)
        {
            int set = Split(isSound, index, out int number);
            isForMaps = IsNew(index) || set == 0;
            isForBattles = IsNew(index) || set == 1;
            return number;
        }

        private static int NamePlace(int banks, bool isSound, int number) => banks + NameBank * BankSize + (isSound ? SoundNames : 0) + number * NameLength;

        private static string ReadName(byte[] data, int header, int banks, bool isSound, int number)
        {
            var bytes = data.Skip(header + NamePlace(banks, isSound, number)).Take(NameLength).TakeWhile(b => b != 0).ToArray();
            string name = Encoding.UTF8.GetString(bytes).Trim();
            return name.Length > 0 ? name : $"New {(isSound ? "sound" : "song")} {number:X2}";
        }

        private static byte[] ToName(string name)
        {
            // Not in the middle of a letter.
            name = name.Trim();
            while (Encoding.UTF8.GetByteCount(name) >= NameLength) name = name.Substring(0, name.Length - 1);
            var bytes = Encoding.UTF8.GetBytes(name);
            Array.Resize(ref bytes, NameLength);
            return bytes;
        }

        private static int Count(SetSettings set, bool isSound) => isSound ? set.SoundCount : set.SongCount;

        /// <summary>Where the memory of the sound processor has the address of an entry. The program knows where its table is.</summary>
        private static int Pointer(byte[] memory, bool isSound, int number) =>
            (isSound ? U16(memory, At(_settings.SoundTableAt)) : U16(memory, At(_settings.SongTableAt)) + 2) + (number - 1) * 2;

        #region Sets

        /// <summary>A part of the memory of the sound processor and where the ROM has it.</summary>
        private sealed class Block
        {
            public int Target, Source, Length;
        }

        private static int SetAddress(byte[] data, int header, SetSettings set) =>
            GameAddress.ToOffset(data[header + At(set.Bank)] << 16 | U16(data, header + At(set.Address)));

        /// <summary>Finds the parts of a set. Null when there is something else.</summary>
        private static List<Block> ReadBlocks(byte[] data, int header, SetSettings set)
        {
            if (header + At(set.Bank) >= data.Length) return null;
            var blocks = new List<Block>();
            int at = SetAddress(data, header, set);
            bool wasEnd = false;
            if (at == 0) return null;
            while (header + at + 4 <= data.Length)
            {
                int length = U16(data, header + at);
                at += 2;
                if (length == 0)
                {
                    // The first one leads to the next bank, the second one to the start of the program.
                    if (wasEnd) return U16(data, header + at) == At(_settings.Start) ? blocks : null;
                    wasEnd = true;
                    at = (at + BankSize - 1) & ~(BankSize - 1);
                    continue;
                }
                var block = new Block { Target = U16(data, header + at), Source = at + 2, Length = length };
                at += 2 + length;
                if (block.Target + length > MemorySize || header + at > data.Length || blocks.Count > 200) return null;
                blocks.Add(block);
            }
            return null;
        }

        private static byte[] ToMemory(byte[] data, int header, IEnumerable<Block> blocks)
        {
            var memory = new byte[MemorySize];
            foreach (var block in blocks) Buffer.BlockCopy(data, header + block.Source, memory, block.Target, block.Length);
            return memory;
        }

        /// <summary>The memory of the sound processor for this entry. Null when the ROM has none.</summary>
        public static byte[] ReadMemory(byte[] data, int header, bool isSound, int index)
        {
            var blocks = index < 0 ? null : ReadBlocks(data, header, _settings.Sets[Split(isSound, index, out _)]);
            return blocks == null ? null : ToMemory(data, header, blocks);
        }

        /// <summary>Where the ROM has the list of the parts of a song or sound of the game. -1 when it was not found.</summary>
        public static int FindStart(byte[] data, int header, bool isSound, int index)
        {
            var blocks = ReadBlocks(data, header, _settings.Sets[Split(isSound, index, out int number)]);
            if (blocks == null || IsNew(index)) return -1;
            var memory = ToMemory(data, header, blocks);
            int start = U16(memory, Pointer(memory, isSound, number));
            var block = blocks.LastOrDefault(b => start >= b.Target && start < b.Target + b.Length);
            return block == null ? -1 : block.Source + start - block.Target;
        }

        /// <summary>True when the game has nothing for this number.</summary>
        public static bool IsEmpty(byte[] memory, bool isSound, int index)
        {
            const int voices = 8;
            if (memory == null || !isSound) return memory == null;
            Split(true, index, out int number);
            // A list of the tracks. The low byte of the next one is 0 behind the last one.
            int list = U16(memory, Pointer(memory, true, number));
            for (int i = 0; i < voices && (i == 0 || memory[list + i * 2 & 0xFFFF] != 0); i++)
                if (U16(memory, list + i * 2) >= 0x100) return false;
            return true;
        }

        /// <summary>True when the song plays once and the game goes on when it is over.</summary>
        public static bool Ends(byte[] data, int header, int index)
        {
            var memory = ReadMemory(data, header, false, index);
            if (memory == null) return false;
            if (IsNew(index)) return false;
            Split(false, index, out int number);
            int at = FindOwn(data, header, false, index)?.Original ?? U16(memory, Pointer(memory, false, number));
            for (int i = 0; i < 0x100; i++)
            {
                int phrase = U16(memory, at);
                if (phrase == 0) return true;
                if (phrase < 0x100 && phrase > 0x81) return false;
                at += phrase < 0x100 ? 4 : 2;
            }
            return false;
        }

        #endregion

        #region Playing

        /// <summary>What a sound or song of the game sounds like.</summary>
        public sealed class Rendering
        {
            public AudioClip Clip { get; set; }

            /// <summary>True for a sound which only the game stops. The clip has the first seconds then.</summary>
            public bool IsEndless { get; set; }
        }

        /// <summary>Lets the driver of the game play an entry. This takes a moment for long songs, and does not use anything of the page.</summary>
        /// <param name="isCanceled">Asked now and then, to stop early. The result is null then.</param>
        public static Rendering Play(byte[] memory, bool isSound, int index, Func<bool> isCanceled = null)
        {
            const int rate = SnesDsp.SampleRate, startUp = rate / 10, tick = rate / 500, silence = rate / 5;
            const int longestSong = rate * 600, longestSound = rate * 8, endless = rate * 4, inaudible = 16;
            var set = _settings.Sets[Split(isSound, index, out int number)];
            var chip = new Spc700();
            Buffer.BlockCopy(memory, 0, chip.Memory, 0, MemorySize);
            chip.Start(At(_settings.Start));
            for (int i = 0; i < startUp; i++) chip.NextSample(out _, out _);

            if (isSound && set.UsualSong > 0)
            {
                chip.Input[0] = (byte)set.UsualSong;
                for (int i = 0; i < rate / 2; i++) chip.NextSample(out _, out _);
                chip.Input[0] = (byte)At(_settings.StopSong);
                for (int i = 0; i < rate * 2; i++) chip.NextSample(out _, out _);
            }

            chip.Input[isSound ? 1 : 0] = (byte)number;
            int peak = 0;
            List<float> left = new List<float>(), right = new List<float>();
            var places = new Dictionary<int, int>();
            int phrase = At(_settings.PhrasePointer), counter = At(_settings.PhraseCounter), sounds = At(_settings.ActiveSounds), signal = At(_settings.EndSignal);
            int place = -1, loopStart = -1, quiet = 0, end = -1, longest = isSound ? longestSound : longestSong;
            while (left.Count < longest)
            {
                chip.NextSample(out short l, out short r);
                peak = Math.Max(peak, Math.Max(Math.Abs((int)l), Math.Abs((int)r)));
                left.Add(l / 32768f);
                right.Add(r / 32768f);
                if (!isSound && chip.Output[0] == number)
                {
                    // The song starts again when it goes back in its list of phrases, unless it only repeats some of them.
                    int pointer = U16(chip.Memory, phrase), repeats = chip.Memory[counter] < 0x80 ? chip.Memory[counter] : 0;
                    int now = pointer | repeats << 16;
                    if (now != place)
                    {
                        bool isBack = place >= 0 && pointer < (place & 0xFFFF);
                        place = now;
                        if (!places.TryGetValue(now, out int first)) places.Add(now, left.Count);
                        else if (isBack)
                        {
                            loopStart = first;
                            end = left.Count;
                            break;
                        }
                    }
                }
                if (left.Count % tick != 0) continue;
                if (isCanceled?.Invoke() == true) return null;
                // The echo goes on when the notes are over.
                quiet = isSound ? peak <= inaudible ? quiet + tick : 0 : chip.Dsp.Loudest == 0 ? quiet + tick : 0;
                peak = 0;
                if (left.Count <= startUp) continue;
                // Some sounds have a pause in the middle.
                if (isSound ? chip.Memory[sounds] == 0 && quiet >= rate / 20 || quiet > rate * 4 : chip.Output[0] == signal && quiet > silence) break;
            }
            var clip = new AudioClip(rate, left.ToArray(), right.ToArray());
            bool isEndless = isSound && clip.Length >= longest;
            if (isEndless)
            {
                // It goes on until the game stops it.
                clip = clip.Cut(0, endless);
                clip.FadeOut(0.3);
            }
            else if (end < 0) clip = clip.Cut(0, clip.Length - Math.Max(0, quiet - tick));
            else clip.LoopStart = loopStart;
            return new Rendering { Clip = clip, IsEndless = isEndless };
        }

        #endregion

        #region Imported ones

        /// <summary>An imported song or sound in the ROM.</summary>
        public sealed class OwnSound
        {
            public int Address { get; set; }
            public int Chunks { get; set; }

            /// <summary>The number of chunks at the end which are played again and again.</summary>
            public int LoopChunks { get; set; }
            public int Rate { get; set; }

            /// <summary>The address in the memory of the sound processor which the entry had before.</summary>
            public int Original { get; set; }
            public int Size => Chunks * ChunkLength;
        }

        private static int FindRoutine(byte[] data, int header) => AddressBook.ReadTable(data, header) is AddressTable table ? AddressBook.FindBlock(table, Module) : -1;

        private static int Record(int banks, bool isSound, int set, int number) => Record(banks, isSound, set, number, At(_settings.Routine.SoundSetLength));

        private static int Record(int banks, bool isSound, int set, int number, int soundSetLength) =>
            banks + RoutineBank * BankSize + (At(_settings.Routine.Table) & BankSize - 1) + (isSound ? At(_settings.Routine.SoundsAt) : 0) + set * (isSound ? soundSetLength : At(_settings.Routine.SetLength)) + number * RecordLength;

        /// <summary>The routine with the number of its bank.</summary>
        private static byte[] CreateRoutine(int banks)
        {
            var code = Bytes(_settings.Routine.Code);
            foreach (int place in _settings.Routine.BankAt) code[place] = (byte)(GameAddress.FromOffset(banks + RoutineBank * BankSize) >> 16);
            return code;
        }

        private static int RoutineAddress(int banks) => banks + RoutineBank * BankSize + (At(_settings.Routine.Address) & BankSize - 1);

        /// <summary>False when an older version of the editor has installed the routine.</summary>
        private static bool IsUpToDate(byte[] data, int header, int banks)
        {
            var code = CreateRoutine(banks);
            int at = header + RoutineAddress(banks);
            if (at + code.Length > data.Length) return false;
            for (int i = 0; i < code.Length; i++)
                if (data[at + i] != code[i]) return false;
            return true;
        }

        public static OwnSound FindOwn(byte[] data, int header, bool isSound, int index)
        {
            int banks = FindRoutine(data, header);
            if (banks < 0 || index < 0) return null;
            int set = Split(isSound, index, out int number);
            if (number == 0) return null;
            // In older versions the sounds of the second set were directly behind the songs.
            int at = header + Record(banks, isSound, set, number, IsUpToDate(data, header, banks) ? At(_settings.Routine.SoundSetLength) : At(_settings.Routine.SetLength));
            return ReadRecord(data, at);
        }

        private static OwnSound ReadRecord(byte[] data, int at)
        {
            if (at + RecordLength > data.Length || U16(data, at + 3) == 0) return null;
            return new OwnSound
            {
                Address = GameAddress.ToOffset(data[at + 2] << 16 | U16(data, at)), Chunks = U16(data, at + 3), LoopChunks = U16(data, at + 8),
                Rate = Math.Min((int)data[at + 11], _settings.Rates.Count - 1), Original = U16(data, at + 12)
            };
        }

        /// <summary>The next chunk. They do not go over the end of a bank.</summary>
        private static int Next(int address) => (address + ChunkLength & BankSize - 1) > BankSize - ChunkLength || (address + ChunkLength & BankSize - 1) == 0 ? (address + ChunkLength + BankSize - 1) & ~(BankSize - 1) : address + ChunkLength;

        private static float Volume(bool isSound) => isSound ? _settings.SoundVolume : _settings.MusicVolume;

        /// <summary>What an imported entry sounds like in the game.</summary>
        public static AudioClip Play(byte[] data, int header, bool isSound, OwnSound own)
        {
            var bytes = new byte[own.Size];
            for (int i = 0, at = own.Address; i < own.Chunks; i++, at = Next(at))
                if (header + at + ChunkLength <= data.Length) Buffer.BlockCopy(data, header + at, bytes, i * ChunkLength, ChunkLength);
            var samples = BrrCodec.Decode(bytes, 0, bytes.Length / BrrCodec.BlockSize);
            var clip = new AudioClip(_settings.Rates[own.Rate], samples);
            int loop = own.LoopChunks > 0 ? (own.Chunks - own.LoopChunks) * ChunkSamples : -1;
            clip = SnesDsp.Play(clip).Scale(Volume(isSound));
            if (loop >= 0) clip.LoopStart = (int)Math.Round(loop * (double)SnesDsp.SampleRate / _settings.Rates[own.Rate]);
            return clip;
        }

        /// <summary>Turns a clip into the format of the game.</summary>
        /// <param name="loopStart">The time from which it is repeated, or null when it is played once.</param>
        /// <param name="loopChunks">How many chunks are repeated.</param>
        private static byte[] Encode(AudioClip clip, bool isSound, int rate, TimeSpan? loopStart, out int loopChunks)
        {
            int hertz = _settings.Rates[rate];
            clip = clip.ToMono();
            // As loud as the file, when that is possible. Single peaks may get rounded for it.
            float peak = clip.Peak;
            const float rounded = 1.4f;
            if (peak > 0) clip = clip.Scale(Math.Min(1 / Volume(isSound), rounded / peak));
            clip.Round();

            int length = (int)Math.Round(clip.Duration.TotalSeconds * hertz);
            loopChunks = 0;
            if (loopStart == null) return Fill(BrrCodec.Encode(Limit(clip.Resample(hertz, Math.Max(1, length)).Sharpen()), -1, true), PartChunks * ChunkLength);

            // The repeated part has to be whole chunks. That changes the speed by much less than anybody can hear.
            int chunks = Math.Max(PartChunks, (int)Math.Round(length / (double)ChunkSamples));
            int first = Math.Min(chunks - PartChunks, (int)Math.Round(loopStart.Value.TotalSeconds * hertz / ChunkSamples));
            loopChunks = chunks - Math.Max(0, first);
            return Fill(BrrCodec.Encode(Limit(clip.Resample(hertz, chunks * ChunkSamples).Sharpen()), (chunks - loopChunks) * ChunkSamples / BrrCodec.BlockSamples), ChunkLength);
        }

        private static float[] Limit(AudioClip clip) => clip.Peak > 1 ? clip.Scale(1 / clip.Peak).Channels[0] : clip.Channels[0];

        private static byte[] Fill(byte[] bytes, int unit)
        {
            Array.Resize(ref bytes, (bytes.Length + unit - 1) / unit * unit);
            return bytes;
        }

        /// <summary>Stores a clip for an entry of the lists.</summary>
        /// <exception cref="InvalidOperationException">There is no space, or a patch has changed the code of the game.</exception>
        public static void Write(IChangeSource source, bool isSound, int index, AudioClip clip, int rate, TimeSpan? loopStart)
        {
            var work = new RomWorkspace();
            int banks = Install(work), set = Split(isSound, index, out int number);
            Store(work, banks, isSound, SetsOf(isSound, index, set).ToList(), number, clip, rate, loopStart);
            work.Commit(source);
        }

        /// <summary>Adds a new entry, which can be used on the maps and in battles.</summary>
        /// <returns>The entry.</returns>
        /// <exception cref="InvalidOperationException">There is no space, or a patch has changed the code of the game.</exception>
        public static int Add(IChangeSource source, bool isSound, string name, AudioClip clip, int rate, TimeSpan? loopStart)
        {
            var work = new RomWorkspace();
            int banks = Install(work);
            var known = NewNumbers(work.Data, work.Header, isSound);
            int number = Enumerable.Range(FirstNew(isSound), Last(isSound) - FirstNew(isSound) + 1).Cast<int?>().FirstOrDefault(n => !known.Contains(n.Value))
                ?? throw new InvalidOperationException($"There are {known.Count} new {(isSound ? "sounds" : "songs")}, and the game has no numbers for more.");
            Store(work, banks, isSound, Enumerable.Range(0, _settings.Sets.Count).ToList(), number, clip, rate, loopStart);
            work.Write(NamePlace(banks, isSound, number), ToName(name));
            work.Commit(source);
            return New + number;
        }

        public static void Rename(IChangeSource source, bool isSound, int index, string name)
        {
            var work = new RomWorkspace();
            int banks = FindRoutine(work.Data, work.Header);
            Split(isSound, index, out int number);
            if (banks < 0 || number == 0 || !IsNew(index)) return;
            work.Write(NamePlace(banks, isSound, number), ToName(name));
            work.Commit(source);
        }

        private static void Store(RomWorkspace work, int banks, bool isSound, IReadOnlyList<int> sets, int number, AudioClip clip, int rate, TimeSpan? loopStart)
        {
            var bytes = Encode(clip, isSound, rate, loopStart, out int loopChunks);
            int chunks = bytes.Length / ChunkLength;
            if (chunks > 0xFFFF) throw new InvalidOperationException($"It is too long. At this quality, {AudioView.Format(0xFFFFL * ChunkSamples / _settings.Rates[rate])} are possible.");
            var old = ReadRecord(work.Data, work.Header + Record(banks, isSound, sets[0], number));
            if (old != null) work.Free(old.Address);

            int target = ReserveData(work, At(_settings.Sets[sets[0]].Address), chunks);
            if (target < 0)
                throw new InvalidOperationException($"It needs {bytes.Length / 1024.0:N0} KB, and there is no such space in one piece. A lower quality needs less. " + ExpandedStorage.Advice(RomDocument.Current));
            int at = target, loop = target;
            for (int i = 0; i < chunks; i++, at = Next(at))
            {
                if (i == chunks - loopChunks) loop = at;
                Buffer.BlockCopy(bytes, i * ChunkLength, work.Data, work.Header + at, ChunkLength);
            }

            foreach (int index in sets)
            {
                var set = _settings.Sets[index];
                var memory = ToMemory(work.Data, work.Header, ReadBlocks(work.Data, work.Header, set));
                int pointer = Pointer(memory, isSound, number);
                var record = new List<byte>();
                record.AddRange(HexConvert.WriteNumber(GameAddress.FromOffset(target), LongLength, Endian.Little));
                record.AddRange(HexConvert.WriteNumber(chunks, 2, Endian.Little));
                record.AddRange(HexConvert.WriteNumber(loopChunks > 0 ? GameAddress.FromOffset(loop) : 0, LongLength, Endian.Little));
                record.AddRange(HexConvert.WriteNumber(loopChunks, 2, Endian.Little));
                // How much is sent in one frame when the game has no time in between.
                record.Add((byte)(isSound ? 4 : rate + 2));
                record.Add((byte)rate);
                record.AddRange(HexConvert.WriteNumber(old?.Original ?? U16(memory, pointer), 2, Endian.Little));
                record.AddRange(new byte[RecordLength - record.Count]);
                work.Write(Record(banks, isSound, index, number), record.ToArray());
                WriteMemory(work, set, pointer, HexConvert.WriteNumber(At((isSound ? set.OwnSounds : set.OwnSongs)[rate]), 2, Endian.Little));
            }
        }

        /// <summary>Moves an imported entry to a place which the user chose.</summary>
        /// <exception cref="InvalidOperationException">It cannot be stored there.</exception>
        public static void Move(IChangeSource source, bool isSound, int index, int address)
        {
            var work = new RomWorkspace();
            if (FindOwn(work.Data, work.Header, isSound, index) == null) return;
            int banks = Install(work);
            var sets = SetsOf(isSound, index, Split(isSound, index, out int number)).ToList();
            var own = ReadRecord(work.Data, work.Header + Record(banks, isSound, sets[0], number));
            if (own.Address == address) return;

            int length = GetLength(own.Chunks), first = AddressBook.Layout.End, end = ExpandedStorage.Register;
            if (address < first || address + length > end)
                throw new InvalidOperationException($"It needs {length / 1024.0:N0} KB in the expanded storage, which is from {HexConvert.ToAddress(first)} to {HexConvert.ToAddress(end - 1)}.");
            // The routine goes on at the start of the next bank, and only a song which starts at a bank gets there without a gap.
            int inBank = address & BankSize - 1;
            if (own.Chunks > ChunksPerBank && inBank != 0)
                throw new InvalidOperationException($"It is longer than a bank, so it has to start at one. The next ones are {HexConvert.ToAddress(address - inBank)} and {HexConvert.ToAddress(address - inBank + BankSize)}.");
            if (own.Chunks <= ChunksPerBank && inBank + length > BankSize)
                throw new InvalidOperationException($"It has to fit into one bank. In this one it can start at {HexConvert.ToAddress(address - inBank + BankSize - length)} at the latest, and the next one starts at {HexConvert.ToAddress(address - inBank + BankSize)}.");

            var bytes = new byte[own.Size];
            for (int i = 0, at = own.Address; i < own.Chunks; i++, at = Next(at)) Buffer.BlockCopy(work.Data, work.Header + at, bytes, i * ChunkLength, ChunkLength);
            work.Free(own.Address);
            var used = work.ReadTable(true)?.Blocks.FirstOrDefault(b => b.Address < address + length && b.Address + b.Length > address);
            if (used != null)
                throw new InvalidOperationException($"It needs the space from {HexConvert.ToAddress(address)} to {HexConvert.ToAddress(address + length - 1)}, and there is something else from {HexConvert.ToAddress(used.Address)} to {HexConvert.ToAddress(used.Address + used.Length - 1)}.");
            for (int i = address; i < address + length; i++)
                if (work.Data[work.Header + i] != 0 && work.Data[work.Header + i] != 0xFF)
                    throw new InvalidOperationException($"It needs the space from {HexConvert.ToAddress(address)} to {HexConvert.ToAddress(address + length - 1)}, and there is something else at {HexConvert.ToAddress(i)}.");

            work.Write(address, new byte[length]);
            work.KeepPlace(DataModule, At(_settings.Sets[sets[0]].Address), address, length);
            int loop = address;
            for (int i = 0, at = address; i < own.Chunks; i++, at = Next(at))
            {
                if (i == own.Chunks - own.LoopChunks) loop = at;
                Buffer.BlockCopy(bytes, i * ChunkLength, work.Data, work.Header + at, ChunkLength);
            }
            foreach (int set in sets)
            {
                int record = Record(banks, isSound, set, number);
                work.Write(record, HexConvert.WriteNumber(GameAddress.FromOffset(address), LongLength, Endian.Little));
                if (own.LoopChunks > 0) work.Write(record + 5, HexConvert.WriteNumber(GameAddress.FromOffset(loop), LongLength, Endian.Little));
            }
            work.Commit(source);
        }

        /// <summary>The space for this many chunks, with the ends of the banks which stay empty.</summary>
        private static int GetLength(int chunks)
        {
            int before = (chunks - 1) / ChunksPerBank;
            return before * BankSize + (chunks - before * ChunksPerBank) * ChunkLength;
        }

        /// <summary>Lets the game play its own song or sound again, or removes a new one.</summary>
        public static void Reset(IChangeSource source, bool isSound, int index)
        {
            var work = new RomWorkspace();
            if (FindOwn(work.Data, work.Header, isSound, index) == null) return;
            int banks = Install(work), first = Split(isSound, index, out int number);
            foreach (int i in SetsOf(isSound, index, first).ToList())
            {
                var own = ReadRecord(work.Data, work.Header + Record(banks, isSound, i, number));
                if (own == null) continue;
                var set = _settings.Sets[i];
                var memory = ToMemory(work.Data, work.Header, ReadBlocks(work.Data, work.Header, set));
                WriteMemory(work, set, Pointer(memory, isSound, number), HexConvert.WriteNumber(own.Original, 2, Endian.Little));
                work.Free(own.Address);
                work.Write(Record(banks, isSound, i, number), new byte[RecordLength]);
            }
            if (IsNew(index))
            {
                work.Write(NamePlace(banks, isSound, number), new byte[NameLength]);
                if (!isSound) MusicChoice.Forget(work, number);
            }
            if (!IsUsed(work, banks)) Uninstall(work, banks);
            work.Commit(source);
        }

        private static void WriteMemory(RomWorkspace work, SetSettings set, int address, byte[] bytes)
        {
            var blocks = ReadBlocks(work.Data, work.Header, set);
            for (int i = 0; i < bytes.Length; i++)
            {
                // A part can be split at the end of a bank.
                var block = blocks.Last(b => address + i >= b.Target && address + i < b.Target + b.Length);
                work.Write(block.Source + address + i - block.Target, new[] { bytes[i] });
            }
        }

        private static int ReserveData(RomWorkspace work, int from, int chunks)
        {
            return chunks <= ChunksPerBank ? work.Reserve(DataModule, from, GetLength(chunks)) : work.ReserveBanks(DataModule, from, GetLength(chunks), ExpandedStorage.Register);
        }

        #endregion

        #region Routine

        private static int Install(RomWorkspace work)
        {
            int banks = FindRoutine(work.Data, work.Header);
            if (banks >= 0) return IsUpToDate(work.Data, work.Header, banks) ? banks : Update(work, banks);
            var rom = RomDocument.Current;
            if (!ExpandedStorage.IsEnabled(rom)) throw new InvalidOperationException(ExpandedStorage.NeedsBank(rom, "copies of both sound sets of the game with room for more, and the routine which plays them", BankCount) + "The imported music or sound itself comes on top of that. " + ExpandedStorage.Advice(rom));
            var routine = _settings.Routine;
            foreach (var hook in routine.Hooks)
                if (!work.Data.Skip(work.Header + At(hook.Address)).Take(Bytes(hook.Original).Length).SequenceEqual(Bytes(hook.Original)))
                    throw new InvalidOperationException($"The code which plays the music is not the one of the original game, probably because of a patch (at {hook.Address}). So nothing can be imported.");

            // Everything is read before the first change.
            var sets = _settings.Sets.Select(s => ReadBlocks(work.Data, work.Header, s)).ToList();
            for (int i = 0; i < sets.Count; i++)
            {
                var set = _settings.Sets[i];
                if (sets[i] == null) throw new InvalidOperationException("The music of the game was not found, probably because of a patch. So nothing can be imported.");
                var memory = ToMemory(work.Data, work.Header, sets[i]);
                foreach (var change in set.Changes.Concat(CreateTables(memory, set).Select(t => new Change { Address = $"0x{t.Key:X4}", Data = string.Concat(t.Value.Select(v => v.ToString("X2"))) })))
                {
                    int address = At(change.Address), length = change.Data.Length / 2;
                    bool isFree = sets[i].All(b => address >= b.Target + b.Length || address + length <= b.Target);
                    if (change.Original == null ? isFree || memory.Skip(address).Take(length).All(v => v == 0) : memory.Skip(address).Take(length).SequenceEqual(Bytes(change.Original))) continue;
                    throw new InvalidOperationException($"The program of the sound processor is not the one of the original game, probably because of a patch (at {change.Address}). So nothing can be imported.");
                }
            }

            int from = SetAddress(work.Data, work.Header, _settings.Sets[0]);
            banks = work.ReserveBanks(Module, from, BankCount * BankSize, 0x380000);
            if (banks < 0) throw new InvalidOperationException($"There are no {BankCount} empty banks for the music. " + ExpandedStorage.Advice(rom));
            for (int i = 0; i < sets.Count; i++)
            {
                int target = banks + i * SetBanks * BankSize, snes = GameAddress.FromOffset(target);
                WriteSet(work, target, _settings.Sets[i], sets[i]);
                work.Write(At(_settings.Sets[i].Address), HexConvert.WriteNumber(snes & 0xFFFF, 2, Endian.Little));
                work.Write(At(_settings.Sets[i].Bank), new[] { (byte)(snes >> 16) });
            }

            int bank = banks + RoutineBank * BankSize;
            work.Write(RoutineAddress(banks), CreateRoutine(banks));
            foreach (var hook in routine.Hooks)
            {
                const byte call = 0x22, nothing = 0xEA;
                var bytes = Enumerable.Repeat(nothing, Bytes(hook.Original).Length).ToArray();
                if (hook.Changed != null) bytes = Bytes(hook.Changed);
                else
                {
                    bytes[0] = call;
                    HexConvert.WriteNumber(GameAddress.FromOffset(bank) & 0xFF0000 | At(hook.Entry), LongLength, Endian.Little).CopyTo(bytes, 1);
                }
                work.Write(At(hook.Address), bytes);
            }
            return banks;
        }

        /// <summary>Installs the routine of this version instead of an older one, with everything what was imported.</summary>
        private static int Update(RomWorkspace work, int old)
        {
            var records = new List<Tuple<bool, int, int, byte[]>>();
            foreach (bool isSound in new[] { false, true })
                for (int set = 0; set < _settings.Sets.Count; set++)
                    for (int number = 1; number <= Count(_settings.Sets[set], isSound); number++)
                    {
                        int at = work.Header + Record(old, isSound, set, number, At(_settings.Routine.SetLength));
                        if (U16(work.Data, at + 3) != 0) records.Add(Tuple.Create(isSound, set, number, work.Data.Skip(at).Take(RecordLength).ToArray()));
                    }
            Uninstall(work, old);
            int banks = Install(work);
            foreach (var record in records)
            {
                var set = _settings.Sets[record.Item2];
                var own = ReadRecord(record.Item4, 0);
                work.Write(Record(banks, record.Item1, record.Item2, record.Item3), record.Item4);
                var memory = ToMemory(work.Data, work.Header, ReadBlocks(work.Data, work.Header, set));
                WriteMemory(work, set, Pointer(memory, record.Item1, record.Item3), HexConvert.WriteNumber(At((record.Item1 ? set.OwnSounds : set.OwnSongs)[own.Rate]), 2, Endian.Little));
            }
            return banks;
        }

        /// <summary>
        /// The tables for all numbers. The ones without an entry play one of the game, which only happens when somebody uses the number of a removed one.
        /// </summary>
        private static IEnumerable<KeyValuePair<int, byte[]>> CreateTables(byte[] memory, SetSettings set)
        {
            // The song 0 is silence, which the program plays at the start. It is in front of the table.
            byte[] Table(string from, int first, int count, int last, int other) => Enumerable.Range(first, last - first + 1)
                .SelectMany(n => memory.Skip(At(from) + ((n <= count ? n : other) - 1) * 2).Take(2)).ToArray();
            yield return new KeyValuePair<int, byte[]>(At(set.LongSongs) - 2, Table(set.Songs, 0, set.SongCount, _settings.LastSong, Math.Max(1, set.UsualSong)));
            yield return new KeyValuePair<int, byte[]>(At(set.LongSounds), Table(set.Sounds, 1, set.SoundCount, _settings.LastSound, 1));
        }

        /// <summary>Copies a set to two banks, with the changes for the imported data.</summary>
        private static void WriteSet(RomWorkspace work, int target, SetSettings set, List<Block> blocks)
        {
            const int head = 4;
            var parts = blocks.Select(b => new KeyValuePair<int, byte[]>(b.Target, work.Data.Skip(work.Header + b.Source).Take(b.Length).ToArray())).ToList();
            var changes = set.Changes.Select(c => new KeyValuePair<int, byte[]>(At(c.Address), Bytes(c.Data))).Concat(CreateTables(ToMemory(work.Data, work.Header, blocks), set));
            foreach (var change in changes.ToList())
            {
                int address = change.Key;
                var bytes = change.Value;
                var part = parts.FirstOrDefault(p => address >= p.Key && address + bytes.Length <= p.Key + p.Value.Length);
                if (part.Value != null) bytes.CopyTo(part.Value, address - part.Key);
                else parts.Add(new KeyValuePair<int, byte[]>(address, bytes));
            }

            int at = target, end = target + BankSize;
            bool isSecond = false;
            void Add(int address, IEnumerable<byte> bytes, int length)
            {
                work.Write(at, HexConvert.WriteNumber(length, 2, Endian.Little).Concat(HexConvert.WriteNumber(address, 2, Endian.Little)).Concat(bytes).ToArray());
                at += head + length;
            }
            foreach (var part in parts)
            {
                int done = 0;
                // The end of the bank needs two more bytes.
                int room = end - at - head - 2;
                if (part.Value.Length > room)
                {
                    if (isSecond) throw new InvalidOperationException("The music of this ROM is too long.");
                    if (room > 0)
                    {
                        Add(part.Key, part.Value.Take(room), room);
                        done = room;
                    }
                    work.Write(at, new byte[2]);
                    isSecond = true;
                    at = end;
                    // Behind the second set is the routine.
                    end += _settings.Sets.IndexOf(set) == 0 ? BankSize : At(_settings.Routine.Address) & BankSize - 1;
                    if (part.Value.Length - done > end - at - head * 2) throw new InvalidOperationException("The music of this ROM is too long.");
                }
                Add(part.Key + done, part.Value.Skip(done), part.Value.Length - done);
            }
            if (!isSecond)
            {
                work.Write(at, new byte[2]);
                at = end;
            }
            work.Write(at, new byte[2].Concat(HexConvert.WriteNumber(At(_settings.Start), 2, Endian.Little)).ToArray());
        }

        private static bool IsUsed(RomWorkspace work, int banks) => new[] { false, true }.Any(isSound => Enumerable.Range(0, _settings.Sets.Count)
            .Any(set => Enumerable.Range(1, Last(isSound)).Any(n => ReadRecord(work.Data, work.Header + Record(banks, isSound, set, n)) != null)));

        /// <summary>Removes the routine, and the game uses its own sets again.</summary>
        private static void Uninstall(RomWorkspace work, int banks)
        {
            foreach (var hook in _settings.Routine.Hooks) work.Write(At(hook.Address), Bytes(hook.Original));
            // The game still has its own sets, and the table has the address of the first one. The second one follows it.
            int from = AddressBook.FindOriginal(work.ReadTable(false), Module);
            if (from < 0) throw new InvalidOperationException("The original music was not found.");
            foreach (var set in _settings.Sets)
            {
                int snes = GameAddress.FromOffset(from);
                work.Write(At(set.Address), HexConvert.WriteNumber(snes & 0xFFFF, 2, Endian.Little));
                work.Write(At(set.Bank), new[] { (byte)(snes >> 16) });
                var last = ReadBlocks(work.Data, work.Header, set)?.LastOrDefault() ?? throw new InvalidOperationException("The original music was not found.");
                from = last.Source + last.Length + 4;
            }
            work.Free(banks);
        }

        #endregion
    }
}
