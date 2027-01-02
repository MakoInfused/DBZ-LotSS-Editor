# Characters

The 13 characters of the party (0 Goku to C Emi) are different in many places of the program. *Database: Characters* makes these differences
values which can be changed. The addresses, the routine and the changed places of the program are in `LevelTables.json`.

## In the original game

| What | Where | Who |
| --- | --- | --- |
| Level table | Pointers at `0x1413B`, 11 bytes for each row | 0 to 7 have 48 rows, B has 3. 8, 9, A and C have none |
| Max level | `0x1850E` | 47 for Goku, Piccolo and Vegeta, 48 for the others, 3 for Dende, 0 for those without a table |
| Base form (battler) | `0x00AE5` | All but Emi. Hers is in the program at `0x1BB56` |
| Transformation (battler) | `0x1867B`, 0 for none | Only the first 8 |
| No levels with experience | `0x18426` | 8, 9, A and C |
| Never fights | `0x0BB38` | C |
| Does not stand in for others | `0x181EF`, `0x2AD4E` | B and C |

*Max level* and the length of the table are different things. Experience never leads beyond the max level. A transformation gives the
character the level after it and all values of that row, so Goku's 48th row are the values of the Super Saiyan. The game does not store the length.
The editor gets it from the max level and `HasTransformedRow`.

*Rows in the table* is the length of the whole table, with the rows for other battlers and later transformations. It cannot be shorter than the highest level somebody can reach. More rows at the
end never change a level or a transformation. They are stored as an entry for the battler `FF` in the list of `LevelStages` (see below), which the game never finds because nobody is that battler.
Only a character without transformations and without other battlers does not need that: there, the length itself is longer.

The transformation of Goku starts at `0x28772` when he attacks in group 56 with level 47 or higher, after somebody of the party was defeated in the
same round. The scene for it is only made for him: it needs the name of somebody who was defeated, and stops the game without one. Piccolo
transforms in a scene of the story.

## In the expanded storage

As soon as something is changed which the original places have no room for, the editor adds a bank (module 5 in the address table), and all
level tables move there.

| Offset | Size | What |
| --- | --- | --- |
| `0x0000` | 13 x 2 | Pointers to the level tables |
| `0x0040` | 13 | Rows of each table, 0 for none |
| `0x0050` | 13 | Base form |
| `0x0060` | 13 | Transformation, 0 for none |
| `0x0070` | 13 | 0 = never fights, 1 = does not stand in for others, 2 = fights |
| `0x0080` | 13 x 3 | Start of the transformation in a battle: group (FF for none), lowest level, and when: 0 = always, 1 = after anyone was defeated, 2 = after somebody in the list, 3 = after somebody who is not in it. `80` is added for the scene. `80` is added to the level when it can be any battle |
| `0x00B0` | 16 x 2 | The list for it, a bit for every character (bit 0 = Goku). 16 is the most there can be, because of the save memory |
| `0x00D0` | 16 | How few HP somebody needs to have for it, in 16ths of the highest HP. 0 when they do not count |
| `0x00E0` | 3 | Address of the list with the next transformations, or 0 |
| `0x00E4` | 16 | Who everybody is after the last transformation. The skills and items which transform somebody look here, and do nothing for somebody who is that battler already |
| `0x4000` | | The routine |

The max levels stay at their original place. A bank from version 0.85.0 before these tables existed is completed by the first change.

## Without expanded storage

There is no empty bank then, and it is not needed: only the level tables have to be together, because the list at `0x1413B` has addresses with 2 bytes. So they stay in their
bank (`0x10000` to `0x17FFF`), and only these parts are added:

| What | Bytes | Where |
| --- | --- | --- |
| The lists from `0x0040` to `0x00F3` of the table above, and the routine right behind them | 1,092, once | Any free place |
| The level table of a character who needs more rows than before (module 34) | 11 for each row | A free place in the bank of the level tables |

The first change also gives Gohan a 49th row (539 bytes), because the game has a transformation for him but no values for it.

There is room for 591 rows: 240 in the free end of the bank (from `0x175AE`), and 351 in the original places of the tables (`0x14155` to `0x1506F`), which are free as soon as the tables are
somewhere else. The byte at `0x15070` belongs to a text, so the 35 rows behind it are too short for most tables. All nine characters with a table can have 59 levels, or a few of them more and
the others less. Rows for other battlers and for the next transformations count too. After that, the storage has to be expanded. The next change which needs these tables then moves
everything to a bank of its own.

- The original values stay in the ROM until something else needs their place. Until then, a table which is removed and created again starts with them. After that, it starts with the
  ones of somebody else.
- When there is enough room, but not in one piece, the editor moves the level tables closer together by itself (`LevelTables.Pack`). First only the ones which are not at their original
  place anymore, and then all of them. Everything else which needs a place goes to other banks first.

## The routine

What it does:

- **Never fights:** choosing cards skips the character, by hand and automatically. The round starts when everybody else has a card. In the
  original game, Emi together with fewer than five battlers could leave the choice of cards without an end.
- **Transformation:** every character can have one. It starts when the character attacks. In all cases without the scene below, he just changes.
- **Emi joins** with level 1 and the values of her table or base form, once one of them was changed. Before, she has the values of the program.
- **Levels with experience** depend only on the table.

A character without a level table has the values of the base form. Most base forms of the main characters have no values of their own, so the editor
gives them those of the first level when it removes the table.

## Who was defeated

`$1E80` has a bit for everybody of the party who was defeated in this battle. `01:F719` (the enemies of a battle are loaded) sets it to 0, and `03:EF50` (a defeated member is taken out of
the party) sets the bits. So a defeat in an earlier round counts, and one in an earlier battle does not. In the original game, only the same round counted for Goku. ROMs with an older
routine get the new one with the next change of a transformation or level table.

## The scene of Goku

The scene is the script of action 68. The program around it works for everybody, but the script has the battlers 00 and 3B and their poses, and the original could only name seven
friends (`05:AA0B`). Now the message 11E comes once for everybody in `$1E82`, which are the defeated ones who count for the trigger.

When somebody else has the scene, the routine `TransformationScene` (module 38, `GameOptions.json`) is added at `05:CAEA`, where the commands of a script are read. Only in this script, it
changes battler 00 to the one who transforms and 3B to the one he becomes, poses from 1A on to 17 (*Standing firm*), which every battler has, and the message with the name of Frieza to the
one with the name of the enemy. The last message, "I have become a Super Saiyan!", is the same for all. It can be changed under *Text: Messages*.

## More levels after a story change

`LevelStages` (module 39) lets a character go on behind the max level while he is a certain battler, for example Goku up to 47, as 3B up to 60, and as 3C up to 80. The list is behind the
code: character, battler and highest level, and `FF` at the end. It gets a larger place when it is full, and is only there while it has an entry. The program asks for the highest
level at `03:847A` and `03:84FB`.

The rows for these levels are in the level table behind the one of the transformation, which has whole values. The later ones add to it. The transformation still leads to the level
of its own row, so a Goku with a max level of 47 is at 48 then and goes on from there. New rows get values from the editor as a start.

## The next transformations

`TransformationSteps` (module 40) has the transformations after the first one, such as from 3B to 3C. It is only there while it has an entry. Each one has 10 bytes, and `FF` is at the end:

| Byte | What |
| --- | --- |
| 0 | Character |
| 1, 2 | Battler before and after it |
| 3 | Row of the level table with the values, which is the level after it. 0 without levels |
| 4 to 6 | Group, level and when, as in the table at `0x0080` |
| 7 | HP, as at `0x00D0` |
| 8, 9 | The list of who was defeated, as at `0x00B0` |

Only the entry for the battler who the character is now counts, and all its conditions have to be true together. The program looks before every attack, and there is at most one
transformation for an attack. Skills, items and scenes which transform somebody take the next one too, without its conditions. The one which was found is in `$1E90` to `$1E97`: battler, row, group,
level, when, HP and the list. `$1E98` is only used while it looks.

*Starts at level* is the level somebody has after the transformation, so it is the row of the first one. It is at least one above the max level of the character, and follows when
it was right behind the max level and that changes. Every later form starts right behind the one before.

The row of each transformation is right behind the last level which the form before it can reach, so it moves when that changes. Its values move with it. Values which nobody has changed
are made again instead: twice the battle power of the level before, and a quarter more HP and KI.

## New characters

*Database: Characters* can add up to three characters, with the numbers 0D to 0F. The limit comes from the memory in which the game saves: there is no
room for a fourth one without a larger save chip. Everything they need is in the ROM only while there is at least one:

- **`NewCharacters` in `GameOptions.json`** (module 33): a routine with 21 bytes of values in front of it, one for each of the three in every group: battler
  (3), highest level (3), rows of the level table (3), address of the level table (3 x 3 bytes), stands in for others (3).
- **Level tables** (module 34): a block for each character who has one. They do not need the expanded storage and are not part of the bank above.
- **Names**: the table of names gets three more rows. Rows 13 to 43 are other words, so the names are in the rows 44 to 46.
- **Lists of the routine above**: when it is there, they also have the values of the new ones, for transformations and for characters who never fight.

| What | Where |
|---|---|
| Storage while somebody is not in the party | `$7E2BF0`, 32 bytes each |
| Saved games | `0000`, `0050`, `00A0` in the save memory: 25 bytes for each of the three and a sum. The sum contains the one of the saved game |
| Copies | `0FF0`, `1040`, `1090` |

How they behave:

- **Joining:** as a member at the start of a new game (*Global: Party*) or with an event of the game. The values of all rows up to their level are added up.
- **After a scene:** when the story empties the party, they come back as soon as the party walks on a map. This is one routine, called at `00:97E2`.
  They stay away while they are defeated, or in the group which waits.
- **Full party:** when the story adds somebody and there are nine already, a new character makes room. The original game overwrites the first member.
- **Battler 61 (Dende)** has no attacks. The game knows Dende by his number, so the routine checks the battler: such a character heals or rests.
- **Old saved games** can be loaded, without new characters. Saved games which have some need a ROM with the routine.

Guests in a battle have the number 40 now. It was 0D before, which is the first new character. The editor updates their routine and the commands of the
items together with the first new character.

## Sprites on the maps

The links to the map sprites are only notes of the editor in `DataEditor_Characters.json`. The game loads its map graphics in sheets. Goku, Gohan and
Piccolo have a sheet for walking. A second sheet has pictures for scenes, often together with somebody else. Who walks around on a map
is a value of the map.
