# Music and sounds

What the pages Audio: Music and Audio: Sound show and change. Addresses are offsets in the file without the 512 byte header, SNES addresses
when they have a colon, or addresses in the 64 KB memory of the sound processor ("sound memory"). The editor reads them from `Audio.json`.

## How the game stores them

The game has two sound sets, and sends one of them to the sound processor whenever it changes between the maps and a battle:

| Set | Address | Songs | Sounds |
| --- | --- | --- | --- |
| Maps | `0xC0000` | 14 | 18 |
| Battles | `0xCB8A4` | 8 | 50 |

A set is a list of blocks: length (2 bytes), address in the sound memory (2 bytes) and the data. A length of 0 means that the list goes on at the
start of the next bank. The second 0 is followed by the address where the program starts, `0800`. Each set has its own copy of the program,
the notes and 14 samples. Nothing is a finished recording: the program plays notes with these samples, like a player with instruments.

| Sound memory | Content |
| --- | --- |
| `0800` | The program |
| `1920` | Address of each song, 2 bytes. A song is a list of phrases: `0000` ends it, `00FF` and an address repeat it from there |
| `193C` maps, `1930` battles | Address of each sound, 2 bytes. A sound is a list of up to 8 tracks |
| `4E00`, `4F00` maps, `4C00`, `4D00` battles | Address of each sample, and the instruments |
| `5000` to `C520` | The samples, in the BRR format of the console |

The editor contains no music. To play a song, it runs the program in the ROM with an emulation of the sound chip, which is a part of the toolkit
(`HexTools.Core/Audio`). The end of a song is the moment where it goes back in its list of phrases.

The sounds have the echo of the last song, and there is none before the first song. So the usual song of the set (`UsualSong` in `Audio.json`) is started
and stopped before a sound is recorded. Some sounds have a pause in the middle: a sound is over when the program says so and nothing can be heard any more.

## Imported songs and sounds

There is room for about three seconds of samples in the sound memory, so an imported song cannot be there. It stays in the expanded storage and is
sent piece by piece while it plays. The program of the game still does everything else: for it, an imported song is one very long note. That is why
fading, pausing and stopping work as before.

* The clip is mixed to mono and converted to 8,000, 12,000 or 16,000 samples per second. A second needs 4.4, 6.6 or 8.8 KB.
* One imported song and one imported sound can play at the same time. Another imported sound stops the one before. The sounds of the game are not limited by that.
* The game waits until some songs are over: the start of a battle, victory and the next level. These cannot be repeated.
* A repeated part has to be a multiple of 112 samples. The whole clip is made a tiny bit faster or slower for that.

### In the expanded storage

Module 6 has five banks. Two banks for each sound set, which is a copy with these changes (`Changes` in the file):

| Sound memory | Content |
| --- | --- |
| `08CC` | The program calls the addition while it waits for its timer |
| `0B37`, `0B3B`, `1637`, `163C` | The addresses of the two tables, which are longer now |
| `4D6E` maps, `4A2E` battles | Addresses of the songs 00 to 3F. 00 is silence |
| `C420` maps, `4B00` battles | Addresses of the sounds 01 to 7F |
| `C530` | The addition: receives data and tells the sound chip where to go on |
| `C800` to `CFFF` | The last 2 KB of an imported sound, in 4 parts |
| `E100` | A silent sample, the notes for imported data and the variables |
| `E200` to `FFFF` | The last 7.5 KB of an imported song, in 15 parts |

The fourth bank also has the routine for the main processor at D000 and the list of what is imported at E000: 16 bytes for each number,
songs of the maps, songs of the battles (+400), sounds of the maps (+800) and sounds of the battles (+1000). The fifth bank has the names of the new songs and
sounds (+1000), with 32 bytes for each number. ROMs of older versions have four banks, and the sounds of the battles are at +C00. The first change updates them.

| Offset | Size | Content |
| --- | --- | --- |
| +0 | 3 | SNES address of the data |
| +3 | 2 | Number of pieces with 63 bytes. Pieces do not go over the end of a bank |
| +5 | 3 | SNES address where it is repeated, 0 when it plays once |
| +8 | 2 | Number of pieces which are repeated |
| +10 | 1 | How many pieces are sent in one frame when the game has no time in between |
| +11 | 1 | Sample rate: 0, 1 or 2 |
| +12 | 2 | The address of the original in the sound memory, for “Use the original” |

### New songs and sounds

New entries have numbers behind the ones of the game, and the same number in both sets: songs 0F to 3F, sounds 33 to 7F. Their data is there once, with two records.
A number without an entry plays a song or sound of the game.

### Which song plays where

The program has the song of each kind of map and battle as a number. `Places` in `MusicChoice.json` has their addresses. The kind of a map is a byte for every map at
`0x01641B`. All maps end at `00:8D93` and all battles at `00:905D`. With own music for a single map or group, a routine is called there (module 17). In front of it is a byte
for each of 128 maps (`$01A0`) and 256 groups (`$0EA3`), 0 for the usual song. Rooms (`$01A1` from 80 on) always have the usual one.

### Sending the data

The game does all its work in the interrupt at the start of a frame, and the main program waits for it at 00:80CE. The data is sent there, so the
game does not get slower. Only when there was no time for half a second does the interrupt send some.

The four ports are used like this: the main processor writes a request to port 2, and the sound processor answers there. Then three bytes at a time are in
ports 0, 1 and 3, and a number in port 2 which changes with each step. Before that, the sound processor gives back what was in the ports, and at the end the
main processor writes it again, so the program of the game does not notice.

`Hooks` are the places in the game which are changed. `Original` has the bytes which are there without it. When a patch has changed one of them, the editor
does not install the routine. It is removed again when nothing is imported anymore, and the game uses its own sound sets again.

The address of an imported song or sound can be changed, which moves it there. The routine only goes to the next bank at the end of one, so what fits
into a bank has to be in one, and what is longer has to start at one.
