# Cards, battle power and random battles

What the pages Battlers, Maps, Cards and Global of the editor change, and how the game uses it. Addresses are offsets in the file
without the 512 byte header, or SNES addresses when they have a colon. All of them are in `GameLayout.json`. Unless something else is
said, it was checked in the running game.

**All of this was checked with the Overhaul patch 0.98, not with the original game.** The patch changes some of these tables, for example the
frequency of random battles, so the values and the use of groups and battlers can be different in the original.

## Battle power of enemies

The table at `0xF7F2` has eight amounts with 2 bytes: 0, 50, 100, 200, 500, 1000, 2000 and 5000. When a battle starts, the routine at
`01:F719` takes the last digit of the battle power as the number of one of them (8 and 9 are the same as 0 and 1) and adds or subtracts
it. There are only these two results, nothing in between, and enemies next to each other always get different signs.

Before that, the last two digits are cut off, with a mistake: the game reads them as a hexadecimal number. 21 becomes 33, so an enemy with
321 has 288 - 50 or 288 + 50. When the second last digit is 0, it is exact.

A result below 0 becomes a number of almost 17 million. This happens when the amount is larger than the battle power.

## Who goes first

The highest attack value of the cards goes first, then the highest defense value, then the highest Speed, then chance (`05:B20E`, read
from the code). *Speed* also makes attacks miss, see `hit-chance.md`.

## Levels of the characters

The ROM stores for every level how much battle power and KI it *adds*. HP and Speed are whole values. Krillin, Tien, Yamcha and Chiaotzu join
with level 8, and their levels up to that one have whole values. The game never adds up the levels before. So when a new game starts with a
character on a higher level, he only has the battle power and KI which this one level adds.

The tables are at the 13 pointers at `0x1413B`, with 48 rows of 11 bytes each (Dende only 3), and the highest levels at `0x1850E`. Goku, Piccolo and Vegeta can
reach level 47. Their row 48 has the whole values of their transformation. All others can reach level 48, and their last row is a normal one.

Tables which are longer than the original ones, and new tables for characters without one, need the expanded storage. See `characters.md`.

## Cards

A card is put together from stamps, small maps of tiles. The table at `0x15A16` has 2 bytes for each stamp, which point into the same bank.

| Stamp | What it is |
| --- | --- |
| 10 - 17 | Attack value, 1 to 7 and Z |
| 18 - 1F | Defense value |
| 20 - 26 | Symbols 0 to 6 |
| 27 | Empty card, 4 x 6 tiles |
| 29 | Back of a card with the dragon, 4 x 6 tiles, with a palette for every tile |
| 43 | Symbol 7 (Ki) |

A stamp starts with its width and height, both one less, and two bytes which are not used here. Then come the tiles. Symbols have a second
byte for every tile with its palette, all others always use palette 3. The symbol is at column 1 and row 2 of the card, the defense at column
2 and row 4.

The tiles are part of the menu graphics, with the font. The English patch has its own copy of those at `0x088036`. The 8 palettes with 4
colors start at `0x045D44`.

## Random battles

The game has 48 maps. Three tables belong to the battles:

* **Areas:** pointers at `0x154A4`, 2 bytes per map. A list of rectangles with 5 bytes: left, right, top, bottom (in screens of 256 pixels) and the
  number of the area. FF is the end. Area 0 has no battles.
* **Frequency:** `0x1562A`, 4 bytes per map, one for each area. While somebody walks, there is a check about every 2 seconds: a random
  number, which is always one of 1, 3, 5 ... 15, against the frequency. Every check without a battle adds 1 to it until the next battle. Flying
  adds 1, and flying fast 2 (read from the code).
* **Groups:** pointers at `0x156EA`, 2 bytes per map. 8 bytes for each area, beginning with area 1. Some maps share them.

The place in these 8 bytes is a random number too, but it is always even because of when it is taken. So only the places 1, 3, 5 and 7 are
ever used.

Some houses have enemies in them. They are chosen from the 64 bytes at `0x15915`, 8 for each of them. The editor has no page for these yet.

## Who walks on a map

`0x10484`, 2 bytes per map. The first one is the leader: 0 for Goku, 1 for Gohan, 2 for Piccolo. The second one is the set of the other
sprites on the map. It does not matter who is in the party. Scenes can show another leader for a while, which is written into their code.

A leader is the number of a set of sheets at `0x10302`, with the aura and his own sheet. Only these three have frames for walking and flying
into all directions. The game has no table which connects the characters with sprites, so the editor has this in
`DataEditor_Characters.json`.

## Places in a group

`0x13F0B`, 5 bytes per group, FF for nobody. In the battle they stand, from left to right: 4th, 2nd, 1st, 3rd, 5th byte.
