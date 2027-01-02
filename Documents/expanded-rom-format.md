# Expanded ROM format

How the editor stores data which does not fit into its original place, and how it finds that data again.
This is version 1 of the format, used since editor version 0.80.1. It implements the "Dynamic Module Format" from `Roadmap.md`.

## The idea

* A modified ROM has to describe itself. Any copy of the editor, or any other tool, can open it and find everything that was moved.
* The JSON files next to the program only have the addresses of the **original** game. They never change because something was moved.
* A mark at the start of the expanded area says that the ROM is managed by the editor.
* A master table behind it points to one sub table for each kind of data. The sub tables have the addresses, one or many for each entry.

```
0x100000  Header         "LotSS Editor", version
0x100100  Master table   module number, address of its sub table
             |
             +--> Sub table 171, map characters     0x0781F7 -> 0x10B3AF
             +--> Sub table 172, portraits          0x0B0000 -> 0x10A0A5
             +--> Sub table 173, battlers           0x0E0C6E -> 0x10C1AC
             ...
0x108000  The moved data itself
```

## Addresses

All addresses in this document and in the tables are **PC addresses**: offsets in the file, without the 512 byte copier header.
If the size of the file is a multiple of 1024 plus 512, it has such a header, so add 0x200 to get the position in the file.

Numbers with more than one byte have the lowest byte first, so `F7 81 07` is 0x0781F7.

The game itself uses SNES addresses. Its header at 0x007FD5 says that it is a LoROM cartridge, so this is how to convert them:

```
PC   = (bank & 0x7F) * 0x8000 + (address & 0x7FFF)       $0F:81F7 -> 0x0781F7
SNES = bank (PC / 0x8000), address (PC % 0x8000 + 0x8000)
```

## When the format is used

The ROM needs **Expand storage to 4 MB** from the Global page. That makes the file 4 MB large and sets the size at 0x007FD7 to 0x0C.
When a normal 1 MB ROM is expanded, the header and an empty master table are written at the same time.

In a ROM which is not expanded, the table is a small one in the original area. See "Small table" below.

## Map of the expanded area

| Address | Size | What |
|---|---|---|
| 0x100000 - 0x1000FF | 256 bytes | Header |
| 0x100100 - 0x1004FF | 1024 bytes | Master table |
| 0x100500 - 0x107FFF | 31,488 bytes | Sub tables, one after the other |
| 0x108000 - 0x37FFFF | about 2.5 MB | Moved data. Graphics start at the low end. Whole banks for texts start at the high end, with 0x378000 |
| 0x380000 - 0x3EFFFF | 448 KB | Moved data, only used when the rest is full. No text banks, because battery RAM can be in front of these banks |
| 0x3F0000 - 0x3FFFFF | 64 KB | Not used. Banks $7E and $7F are the RAM of the console |

Everything from 0x100000 to 0x107FFF belongs to the table. Bytes there which are not used are `5A`.
They are not `00` or `FF`, because tools which look for free space would take those.

## Header

| Offset | Size | Content |
|---|---|---|
| +0x00 | 12 | `4C 6F 74 53 53 20 45 64 69 74 6F 72`, the text "LotSS Editor" |
| +0x0C | 1 | Version of the format, now `01` |
| +0x0D | 243 | Not used, `5A` |

If the 12 bytes match, the ROM **is managed**. Otherwise it is **unknown**. An editor must not change a table with a higher version than it knows.

## Master table

Starts at 0x100100. Every module has 4 bytes:

| Offset | Size | Content |
|---|---|---|
| +0 | 1 | Module number |
| +1 | 3 | Address of its sub table |

`FF FF` ends the list. Modules without entries are left out. They are sorted by number.
There is room for 255 modules.

### Module numbers

The numbers from the roadmap are the first of a group. The ones behind it are for the different kinds of data in that group.

| Number | Group | What | Original address of an entry |
|---|---|---|---|
| 0 | Unknown | Blocks which are used by something not known | Not known |
| 1 | Data | Program code and its tables | Where the program jumps to it |
| 2 | Data | The bank with the scripts of the skills and actions, and their pointer tables | Start of the original bank |
| 3 | Data | The bank with changed items, see `scripts.md` | The small jump to it |
| 4 | Data | The bank with the routine for own map backgrounds, see `map-backgrounds.md` | The first place where the game calls it |
| 5 | Data | The bank with the level tables and what the characters can do. Without expanded storage only the routine and its lists. See `characters.md` | The table |
| 6 | Data | Four banks with the routine for imported music and the two sound sets, see `audio.md` | The first sound set |
| 7 | Data | List and routine for battlers without a sprite, see `battler-forms.md` | The first place where the game calls it |
| 8 | Data | Routine for own backgrounds in battles, see `battle-backgrounds.md` | The first place where the game calls it |
| 9 | Data | Moving colors of maps with own colors, and the routine for them, see `map-backgrounds.md` | The place where the game calls it |
| 10 | Data | Routine for guests in a battle, see `scripts.md` | The first place where the game calls it |
| 11 | Data | Routine for more commands in the scripts of the skills, see `scripts.md` | The place where the game calls it |
| 12 | Data | List and routine for items which turn into another one, see `scripts.md` | The place where the game calls it |
| 13 | Data | List and routine for effects which were added to skills, see `scripts.md` | The place where the game calls it |
| 14 | Data | Assembly of the map characters, a whole bank, see below | Start of the original bank |
| 15 | Data | Assembly of the flyers, a whole bank. Without expanded storage a smaller block, see below | Start of the original bank, or not known |
| 16 | Data | Assembly of the great apes, a whole bank | Start of the original bank |
| 17 | Data | Lists and routine for own music of maps and groups, see `audio.md` | The first place where the game calls it |
| 18 - 26 | Data | Routines and settings of the options on the page Global, see `game-options.md` | The first place where the game calls it |
| 27 | Data | Tables of the game with more rows, see `new-entries.md` | The table |
| 28 | Data | Names of new entries and of lists with addresses, for the editor, see `new-entries.md` | Not known |
| 29 | Data | Routines and lists for battlers behind the last one of the game, see `new-entries.md` | The first place where the game calls it |
| 30 | Data | Routine and lists for new skills, see `new-entries.md` | The first place where the game calls it |
| 31 | Data | Routine and list for new items, see `new-entries.md` | The first place where the game calls it |
| 32 | Data | Routine and table for the quotes of the skills, see `new-entries.md` | The place where the game calls it |
| 33 | Data | Routine and values of new characters, see `characters.md` | The place where the game calls it |
| 34 | Data | Level table of one character: of a new one, or of one of the game without expanded storage | Not known |
| 35 | Data | Routine and lists for battlers who refuse to fight, attack first or stop a fleeing enemy, see `game-options.md` | The first place where the game calls it |
| 36 | Data | Routine which keeps the scouter of every party, see `game-options.md` | The first place where the game calls it |
| 37 | Data | Routine for high battle power in the scouter, see `game-options.md` | The first place where the game calls it |
| 38 | Data | Routine for the scene of a transformation with other characters, see `characters.md` | The first place where the game calls it |
| 39 | Data | Routine and list for more levels with another battler, see `characters.md` | Not known |
| 40 | Data | List of the transformations after the first one, see `characters.md` | Not known |
| 41 | Data | Routine for a Kaioken of everybody, with the list of who can use it. See `battle-data.md` | Not known |
| 42 | Data | Routine and list for groups which run away before a battle, see `game-options.md` | Not known |
| 43 | Data | Address of the palette of Baby Gohan and the routine which uses it, see `battler-forms.md` | The place where the game calls it |
| 44 | Data | Routine which writes the number of the Kaioken for its quote, see `battle-data.md` | The place where the game calls it |
| 149 | Text | New and longer texts of a ROM which is not expanded | Not known |
| 150 | Text | Whole banks with texts and their pointers | Start of the original bank |
| 151 | Text | Character names | The text |
| 152 | Text | Battler names | The text |
| 153 | Text | Skill names | The text |
| 154 | Text | Item names | The text |
| 155 | Text | Descriptions | The text |
| 156 | Text | Dialogues | The text |
| 170 | Sprite | Assembly (lists of pieces) of the battlers | The list |
| 171 | Sprite | Map characters | Graphics |
| 172 | Sprite | Portraits, always two together | Graphics |
| 173 | Sprite | Battlers, one entry for each pose which was moved | Graphics |
| 174 | Sprite | Flyers | Graphics |
| 175 | Sprite | Backgrounds of the great apes | Graphics |
| 176 | Sprite | Backgrounds and effects of attacks | Graphics |
| 177 | Sprite | Tiles, blocks and screens of map backgrounds | The shared ones |
| 178 | Sprite | Tiles, maps and colors of the backgrounds in battles | The tiles, the map or the colors |
| 179 | Palette | New palettes of battlers | Not known |
| 180 | Palette | New palettes of flyers | Not known |
| 200 | Palette | Reserved. The palettes of the game are changed in their place and never moved | |
| 220 | Audio | Imported songs and sounds, see `audio.md` | Where the program has the address of the sound set |

The numbers and the addresses of the table are in `Resources/AddressTable.json`.

## Sub tables

| Offset | Size | Content |
|---|---|---|
| +0 | 1 | Module number again, to notice damage |
| +1 | 2 | Number of entries |
| +3 | | The entries |

Every entry has a variable length:

| Offset | Size | Content |
|---|---|---|
| +0 | 3 | Original address. `FF FF FF` when it is not known |
| +3 | 1 | Number of blocks, 1 to 255 |
| +4 | 6 for each block | Address (3) and size (3) of the block |

* The **first** block is the current one. That is the address which the lists of the editor show.
* More blocks are there when something was moved more than once and the older block is still used. For example, two battlers share
  a pose, and only one of them got a new picture.
* The size is the space which belongs to the block. The data in it can be shorter, so that it can grow again without moving.
* The original address never changes, however often something is moved.
* All blocks of all sub tables together are the used space. A block is free as soon as it is not in any table.

### Example

Goku's map graphics were moved from 0x0781F7 to 0x10B3AF, where 3391 bytes belong to them:

```
0x100000  4C 6F 74 53 53 20 45 64 69 74 6F 72 01     "LotSS Editor", version 1

0x100100  AB 00 05 10                                Module 171 is at 0x100500
0x100104  FF FF                                      End of the master table

0x100500  AB                                         Module 171
0x100501  01 00                                      1 entry
0x100503  F7 81 07                                   Original address 0x0781F7
0x100506  01                                         1 block
0x100507  AF B3 10                                   Address 0x10B3AF
0x10050A  3F 0D 00                                   3391 bytes
```

### Texts

The game's pointers to texts have only 16 bits. They have no bank, because the game uses the bank of the table they are in.
So the first text which gets longer moves its whole bank: the tables, and all of the texts at the same position in the new bank.
That is an entry in module 150. After that there is a lot of room in the new bank, and the text gets a new place there.
That is an entry in modules 151 to 156, whose blocks are inside of the bank of module 150.

A name which is used by several lists, such as a character who is also a battler, has only one entry.

| Original bank | Texts |
|---|---|
| 0x010000 | All names |
| 0x030000 | Dialogues |
| 0x038000 | Descriptions, messages, quotes, texts of the story |

### Assemblies with a bank of their own

The lists of pieces of the map characters, the flyers and the great apes have pointers with 2 bytes, and the program has the bank as a number. The first list which
gets longer than its place moves all of its kind to an empty bank, at the same place in the bank. The rest of that bank is `FF` and is used for longer lists.
`PieceBanks.json` has the places of the program.

* **Flyers and great apes:** only the number of the bank changes. The pointers in the new bank count, the original ones are not used anymore.
* **Flyers without expanded storage:** the program also has the address of the pointers as a number. So 64 pointers and all assemblies go to one free place of 2,048 bytes, with room for about
  10 more. When it is full, they move to a larger one. They stay like this when the storage is expanded later.
* **Map characters:** about 20 places of the program draw them, but always with `00:849C`, `00:85CF` or `00:85EF`. A small routine at C155 of the new bank changes the bank
  from 02 to the new one there. The program reads the pointers in the original bank, so they are changed in both.

## Where the game looks

The table is for editors. The game does not read it. It uses its own pointers, which the editor changes at the same time:

| Data | Pointers | Format |
|---|---|---|
| Map characters | 0x0103C4, 43 entries of 4 bytes | 16 bit address, then the place in the video memory. The bank is separate, see below |
| Portraits | 0x0123B4, 3 bytes each | 24 bit address for each battler, then for each item |
| Battlers | 0x0A8060, 6 bytes each | 24 bit address of the list of graphics, 24 bit address of the list of assemblies |
| Flyers | 0x020FEF, 45 entries of 2 bytes | Place of a 24 bit address in the same bank |
| Messages | 0x038F16, 8 entries of 3 bytes | 24 bit address of a table with 16 bit addresses |
| Character names | 0x012B66, bank number at 0x00BC0E | 16 bit addresses |
| Battler names | 0x012CE8, bank numbers at 0x00BC4E and 0x00D146 | 16 bit addresses |
| Skill names | 0x012EA6, bank numbers at 0x0186FE and 0x00D139 | 16 bit addresses |
| Item names | 0x0130D9, bank numbers at 0x00C51C and 0x00D153 | 16 bit addresses |

The game has only one fixed bank for all map characters. When the first of them is moved, the editor adds a small routine with a table,
which has a bank for every sheet. The calls to it are at 0x00083B and 0x01B352. That is the entry in module 1.

The original addresses above are the ones of the game. When a table gets more rows, the table itself moves as well, and module 27 has its new address.

These addresses are in `Resources/GameLayout.json` and `Resources/TextStorage.json`.

## What the editor does

**Opening a ROM**
1. It reads the table, and shows the first block of an entry instead of the original address.
2. For originals without an entry it checks the game's own pointers. `Resources/OriginalAddresses.json` has the pointers for every
   original address. If none of them has the original address anymore, the new one is the address of the data.

**Moving data**
1. Find free space from 0x108000 on: a long row of `00` or `FF` which is not in any block of the table.
2. Write the data there, and change the pointers of the game.
3. Put the new block in front of the others in its entry, or add an entry with the original address.
4. If nothing points to the old block anymore, fill it with `00` and take it out of the table.

If the new data fits into the size of the current block, it stays there, and the table does not change.
All of this is one step for undo.

The routines of the options can also be put into the original area by hand. They have a mark in front of them then, see `storage-monitor.md`.

## Small table

A ROM with 1 MB gets this when the editor adds something for the first time. It is the same format in 0x400 bytes, at any free place of the original area:

| Address | Content |
|---|---|
| 0x007FB8 | `5A`, then the address of the small table (3 bytes). These 4 bytes are in front of the cartridge header and are not used by the game |
| Table + 0x000 | Header, the same as at 0x100000 but only 16 bytes |
| Table + 0x010 | Master table |
| Table + 0x070 | Sub tables, up to 0x400 |

All blocks are in the original area. When the ROM is expanded later, its entries go into the large table, and the small one is removed. The data stays where it is.

## Without a table

* **ROMs which are not expanded, and have no small table:** the editor has not moved anything there. Older versions of the editor moved things into places of the original game which looked empty, such as the rows for Vegeta's levels 1 to 16. Those are found with the pointers.
* **ROMs from version 0.80.0:** that version put data at 0x100000 and had only a list of the used space at 0x3F0000. It wrote the new
  addresses into the JSON files, so another copy of the editor could not find them. When such a ROM is opened, the editor finds
  everything with the pointers and offers to add the table. Whatever is between 0x100000 and 0x107FFF is moved behind it. For battler
  poses the original address is often not known then. The list at 0x3F0000 is removed. Addresses which that version wrote into the
  JSON files are replaced with the original ones, also when the data was moved again since then.
* **ROMs with other data at 0x100000:** the editor does not overwrite what it does not know. It works without the table and finds
  everything with the pointers.

Do not move anything in a managed ROM with version 0.80.0. That version does not know the table and does not update it.

## Reading the table with a script

```python
import sys

rom = open(sys.argv[1], "rb").read()
rom = rom[len(rom) % 1024:]                       # without the copier header
number = lambda at, size: int.from_bytes(rom[at:at + size], "little")

if rom[0x100000:0x10000C] != b"LotSS Editor":
    sys.exit("This ROM is not managed by the editor.")
print("Version", rom[0x10000C])

at = 0x100100
while rom[at:at + 2] != b"\xFF\xFF":
    module, table = rom[at], number(at + 1, 3)
    entries, position = number(table + 1, 2), table + 3
    print(f"Module {module} at 0x{table:06X}, {entries} entries")
    for _ in range(entries):
        original, blocks = number(position, 3), rom[position + 3]
        position += 4
        places = []
        for _ in range(blocks):
            places.append(f"0x{number(position, 3):06X} ({number(position + 3, 3)} bytes)")
            position += 6
        print(f"  {'not known' if original == 0xFFFFFF else f'0x{original:06X}'} -> {', '.join(places)}")
    at += 4
```
