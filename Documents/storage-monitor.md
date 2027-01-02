# Storage monitor

*Tools > Storage monitor* (F7) shows what every part of the ROM is used for.

## Where it knows it from

The ROM is not searched for data. `StorageMap.json` has the areas of the original game with their type, and the lengths of its compressed graphics. The lists of the
editor add the names, the layouts of the maps say which screens they use, and the address table of the expanded storage says what is there. Only the gaps between all of that are checked for being empty.

| State | Meaning |
| --- | --- |
| Free | `FF` from some place up to the end of a bank, or to the header of the cartridge. The game fills what it does not use like this. Also everything in the expanded storage which is empty and not in the address table |
| Maybe free | At least 32 times `00` or `FF` in the middle of other data, something known with nothing but `FF` in it, the old place of graphics which were moved, and screens which are in no map |
| Used | Everything else. *Not identified* means that there is something, but the editor does not know what |

## What is free in the original game

There are about 22 KB at the ends of the banks. The largest places are `0x09ED89` (4,727 bytes), `0x03EE4C` (4,532 bytes) and `0x0175B0` (2,640 bytes). `0x08A003` has 8,189 bytes which are probably free too.

Removing unused maps does not give much room. A map is only a list of screens, and all seven unused maps use the screens of other maps. Only the layout of the four copies of
*Namek 2: Cave C* is not shared: 44 bytes at `0x037817`. But there are four screens with 512 bytes each which no map uses: `0x059E00`, `0x05E000`, `0x05E800` and `0x061C00`.

## Saved games

The tab *Saved Games* shows the memory of the cartridge. It is about how that memory is laid out, and not about the contents of a saved game. The size is in the header of the ROM
(`0x007FD8`: 3 = 8 KB), and the places are in the program:

| What | Where in the ROM | Original |
| --- | --- | --- |
| Start of the three saved games | `0x01E5EE`, 2 bytes each | `0100`, `0600`, `0B00` |
| Distance to the copy | `0x01E5DE` | `1000` |
| Length, minus 1 | `0x01E5E2` | `04EF` |

Every saved game consists of `$7E2800` to `$7E2BEF`, and then `$0100` to `$01FF`. The last two bytes are the sum of all others. When it is wrong, the game takes the copy. The parts
are in `StorageMap.json`.

| Use | Bytes |
| --- | --- |
| Three saved games with 1,264 bytes | 3,792 |
| Their copies | 3,792 |
| Free: `0000` to `00FF`, `0FF0` to `10FF`, and five times 16 bytes behind the others | 608 |

*Maybe free* within a saved game are bytes which are saved, but which no known part of the program uses: 112 in each, in small pieces.

New characters use a part of the free bytes, as soon as there is one, see `characters.md`.

A character has 32 bytes, so with the copies it takes 192. A cartridge can have more memory: with 5 at `0x007FD8` it has 32 KB, and the saved games stay where they are.

## Without expanded storage

Everything that needs space works without expanded storage as well: texts, graphics, palettes, new entries and routines. With expanded storage, all of it goes there, and the original part of the ROM is left alone.

*Settings > Preferences > Files* has what happens without it:

| Setting | Meaning |
| --- | --- |
| Ask | Before anything is changed, one window shows everything the change has to store: what it is, how many parts and bytes, and a suggested place for each. See below |
| Automatic | It takes the smallest *free* place with enough room, but none which is only *maybe free*. Banks with texts are taken last, because texts can only be there |
| Never | Nothing is stored in the original part |

The address table is then a small one with 1,024 bytes, see `expanded-rom-format.md`.

### The window with the places

The editor first tries the change on a copy of the ROM to find out what it needs (`PlacePlan`), and then asks once. *Use these places* accepts all of them, and *Cancel* changes nothing.
Every question for a place is this window: a change with many parts, a single routine, a routine which the monitor moves, and portraits. `Why` in `AddressTable.json` says what each kind of data is for.

A row can go to another place from the list, or to an own address. The row *Everything* moves all parts together. When something has no place, the change cannot be accepted. Some data
is only found in one bank. When that has no place, the editor stops there, and asks again only if more is needed after it.

A new battle sprite needs the most. A copy of Goku, as the first new sprite of a ROM, takes 14,285 bytes in 17 parts:

| What | Bytes | |
| --- | --- | --- |
| Larger tables | 768 | Only for the first new sprite |
| Table of the editor | 1,024 | Only for the first thing which is stored |
| Assembly | 1,424 | How the tiles of every pose are put together |
| List of the poses | 90 | |
| Tiles of the poses | 10,718 | 12 parts, compressed. Uncompressed, they would be more than 13,000 |
| Names of new entries | 261 | |

The original ROM has about 22,900 free bytes, so there is room for a few sprites. For more, expand the storage.

Poses which have tiles in common are one part (up to 2 KB), and the tiles are in it once. When a pose gets a new picture, it gets a part of its own and the others stay the same.

Some things need a whole empty bank of 32 KB, and the original ROM has none: longer scripts of the skills, commands of the items, own backgrounds of the maps, longer assemblies of
map characters and great apes, and imported music and sounds. A text has to stay in its bank, so without expanded storage there is only as much room for longer texts as that bank has.

## Routines without expanded storage

The routines of the options in `game-options.md` can be at any address with enough room in one bank. Without expanded storage, or when the preferences say that the user enters the
addresses, the editor asks for the place when an option is turned on, in the same window as above. The monitor can move them later.

The address table has their places. A routine which was put into the original area by hand also has 8 bytes in front of it:

| Offset | Size | Content |
| --- | --- | --- |
| +0 | 4 | `4C 6F 54 53`, the letters LoTS |
| +4 | 1 | Number of the module, like in the address table |
| +5 | 2 | Length of the settings and the routine |
| +7 | 1 | `5A` |

The editor finds the routine with the calls in the program (`Patches` in `GameOptions.json`), and looks for the mark in front of the place where they lead. When the option is turned off, its place is filled with `FF` again.
