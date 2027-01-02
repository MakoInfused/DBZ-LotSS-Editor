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

## Kaioken

`05:AB60` raises the battle power. It runs for every skill with the quote 00E, and not because of the number of the skill (33). With another quote, the Kaioken does not raise anything.

    battle power x (1 + n / 2)

*n* is in the table at `0xE8E7B`: 38 rows for the levels 11 to 48, with a byte for each attack value of the card (1 to 7, Z). Lower levels use the first row. So the highest number 20 is 11 times
the battle power, and not 20 times. Using it again starts from the battle power before the Kaioken (`$01EB`), so it is not multiplied twice. No message shows *n* (`$01EF`; the code `F8` in a text shows the digits at `$1610`, which are from the last damage then), but the aura has four
sizes: from 4, 10 and 16 on it gets larger (`05:D30D`).

The page Database: Skills shows n x 50 as *More battle power (%)*.

**Number in the quote** on the page Database: Skills adds the routine `KaiokenNumber` (module 44). The six bytes at `0x2ABA0`, right after *n* was read, jump to it. It writes the digits to `$1610`, so the quote shows
them for the code `F8`. Its setting is 0 for *n*, or 1 for 1 + n / 2 without the half, so 1900 % is 20. It works together with the other options for the Kaioken and the higher limit.

**Levels above 48:** the original game reads what is behind the table. Level 49 with card 1 has 64 there, which is 33 times the battle power. *Levels above 48 use the last row* changes 35
bytes at `0x2AB75` (`KaiokenLevels` in `GameOptions.json`).

This was checked in an emulator with levels from 5 to 99, with and without the higher limit of the battle power.

### For others than Goku

The original game always makes the user battler 3A and later 39, and has one set of values for it: `$0C36` (bit 7 = on, bit 6 = chosen in this round), `$01EE` (the same before the attack),
`$01EF` (*n*) and `$01EB` (battle power before). The menu and the KI costs only look at character 0.

*Choose who can use it* on the page Database: Skills adds the routine `Kaioken` (module 41, `GameOptions.json`, 1,406 bytes, 30 changed places). It has 128 bytes in front of it, one for each battler:
the battler he becomes, his own number when he keeps his look, or FF when he cannot use it. For somebody with FF, the skill does nothing.

- Every character has his own values in `$1F00`, 8 bytes for each: the four from above, the fourth byte of the battle power for the higher limit, and the battler from before (with 80 while he has the
  Kaioken). `$1F80` is the one whose values are in the places of the game. The routine changes them before the game looks there, so most of the original program stays as it is. `$1F81` is A5 when all this is valid.
- The numbers for the KI and the sign on the page Database: Status count for everybody.
- The script of the skills 33 and 34 has the poses 21 and 25, which only the sprite of Goku has. Battlers with another sprite stand firm (pose 17) instead.
- After the question in the menu, without enough KI, after the battle, and after a transformation, it is over. The battler and the battle power from before come back, except after a transformation.
- A copy of the skill with a new number does not start it. *Change battler* on skill 33 still works for battlers who have an entry there, but not together with this list.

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

## Item drops

`05:B131`, after a won battle. The table at `0xE934E` has 4 bytes for every group: chance and item, twice. The chances are parts of 16. With one random number `r` from 0 to 15:

* The first item is found when `r` is lower than its chance.
* Otherwise the chance is taken away from `r`, and the second item is found when the rest is lower than its chance.
* When the first one is found, the second one is only found with a chance of 16.

Two groups have one more item in the program: 36 gets item 02 when nothing else was found (`05:B183`), and 68 always gets 0B as well (`05:B194`). A party with 24 items finds nothing. What was found is in
`$14F6` to `$14F8`, `FF` = nothing. The table grows together with the one of the groups. Enemies never drop Zeni (`$01B4`, 999 at most).

## Training houses

A house with a trainer (object 0F, 1A or 1E) offers two kinds of training. `$01D6` has bit 6 during it, and both use up one of the trainings in `$01E4`.

* **How often:** `0x1F04F`, one byte for each map (32). It is copied to `$01E4` when the story brings the party to a map (`03:F040`).
* **Enemies:** `02:D8B1` compares the number of the house with 12 numbers. Each of them has 8 groups at `0x15915`, all with the same chance. All other houses share a 13th row.
* **Fight:** the fee (`$10C6`) is at `03:A631`, 5 numbers for the highest level in the party, with the limits at `03:A5AA`, `A5B0`, `A5B6` and `A5BC`. It is paid at the start, and the party needs twice as much.
  After every win, it can stop or go on, 10 fights at most (`03:DA7E`). When it stops, it gets the fee and half of it for every win (`03:A636`). Running away costs the fee again. There are no items.
* **Raise KI:** free. `05:9366` has what is added to the highest KI, and `05:9352`, `9357`, `935C` and `9361` how many button presses (`$14CC`) each step needs.

Checked in an emulator in house 08, with the original numbers and with others. The pages are *Database: Training* and *Global*, tab *Training*.

## Who walks on a map

`0x10484`, 2 bytes per map. The first one is the leader: 0 for Goku, 1 for Gohan, 2 for Piccolo. The second one is the set of the other
sprites on the map. It does not matter who is in the party. Scenes can show another leader for a while, which is written into their code.

A leader is the number of a set of sheets at `0x10302`, with the aura and his own sheet. Only these three have frames for walking and flying
into all directions. The game has no table which connects the characters with sprites, so the editor has this in
`DataEditor_Characters.json`.

## Places in a group

`0x13F0B`, 5 bytes per group, FF for nobody. In the battle they stand, from left to right: 4th, 2nd, 1st, 3rd, 5th byte.

## The window with the values of the enemies

In the menu of a battle, X shows health, KI and battle power of the enemies. At `01:97B5` the program compares the first enemy with 8 battlers, all forms
of Frieza, and only plays a sound for them. So this belongs to the battler and not to the group. It counts while this battler is the first enemy and not
defeated. *Database: Battlers* can change it: up to 8 battlers fit into the original code, and up to 18 as a list in the same place (`EnemyInfo.json`).
