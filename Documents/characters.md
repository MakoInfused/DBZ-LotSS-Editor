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
| `0x0080` | 13 x 3 | Start of the transformation in a battle: group (FF for none), lowest level, 1 = only after somebody was defeated |
| `0x4000` | | The routine |

The max levels stay at their original place. A bank from version 0.85.0 before these tables existed is completed by the first change.

What the routine does:

- **Never fights:** choosing cards skips the character, by hand and automatically. The round starts when everybody else has a card. In the
  original game, Emi together with fewer than five fighters could leave the choice of cards without an end.
- **Transformation:** every character can have one. Goku has his scene when it needs a defeated friend. In all other cases, the character
  changes without a scene when he attacks.
- **Emi joins** with level 1 and the values of her table or base form, once one of them was changed. Before, she has the values of the program.
- **Levels with experience** depend only on the table.

A character without a level table has the values of the base form. Most base forms of the main characters have no values of their own, so the editor
gives them those of the first level when it removes the table.

## Sprites on the maps

The links to the map sprites are only notes of the editor in `DataEditor_Characters.json`. The game loads its map graphics in sheets. Goku, Gohan and
Piccolo have a sheet for walking. A second sheet has pictures for scenes, often together with somebody else. Who walks around on a map
is a value of the map.
