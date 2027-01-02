# New entries in the lists of the game

How the editor adds shops, battlers, skills, items, texts and pictures which the original game does not have. They go to the expanded storage. Without it, they go to
free places of the original ROM, see `storage-monitor.md`.

## The idea

The game reads nearly all of its tables with a complete address in the program. So a table can go anywhere, when all of these places are changed. With the first
new entry of a list, the editor copies its tables to a free place, with room for the highest number of rows, and changes the program. After that a new row
only needs its bytes. `GameTables.json` has the tables, how long a row is, what a new row has in it, and every place of the program.

Other pages, routines of the options and the patches use the new addresses from then on. The original tables stay as they are, but are not used anymore.

| List | In the game | Highest number | Where |
| --- | --- | --- | --- |
| Groups | 112 | 255 | Database: Groups |
| Shops | 34 | 96, with 32 wares each | Database: Shops |
| Battlers | 105 | 128, with 10 skills each | Database: Battlers |
| Skills | 69 | 94 | Database: Skills |
| Items | 40 | 96, new ones from 2A on | Database: Items |
| Dialogues | 366 | 1024 | Database: Dialogues |
| Messages, with the quotes | 338 | 512 | Text: Messages, or “New” beside the quote of a skill |
| Other portraits | 152 with the battlers and characters | 256 | Database: Other Portraits |
| Battle sprites | 33 | 128 | Sprites: Battlers |
| Flyers | 45 | 64 | Sprites: Flyers |
| Portraits, and palettes of battlers | | No limit but the storage | Sprites, Palettes |

A new entry gets the first free number. Every new one can be removed again, and the others keep their numbers, because the game uses them by number. The entries of the
original game cannot be removed.

Characters are a special case with at most three new ones, see `characters.md`.

## What cannot get more entries

* **Statuses:** every one is a bit in the memory, and code which looks at it in many places.
* **Actions:** the program starts them by fixed numbers, so nothing would ever start a new one.
* **Maps:** doors and events lead to a map by its number, and the editor cannot change these yet. There are unused maps which can be changed.

On these pages, the buttons are turned off and their tooltip has the reason.
* **Map characters, system graphics, animations and other palettes:** there is no table which could use a new one. `+` asks for an address, to show something which is already in the ROM.

## Using a new entry

* A **group** is used by the random battles of a map, a **battler** by a group, a **battle sprite**, **flyer**, **portrait** or **palette** by a battler.
* A **shop** needs somebody on a map who opens it.
* A **dialogue** is only shown when something leads to it. The game starts conversations by number. The table at 0x038000 has the 368 conversations, and each of them is a list of
  the numbers of texts. The page Database: Dialogues chooses the text behind each of these numbers. The conversations themselves cannot be changed or added yet.

## Battlers

The program has some lists for battlers which are not tables with a complete address, or which mean something else behind the last battler. Module 29 has a copy of
them with 128 rows, and routines which use it: the portraits and their palettes, which of the two halves a portrait has, and the reaction to a won or lost battle.
The numbers 69 to 7F are free for new ones, because the game uses the highest bit for something else.

## Skills

The program compares the number of a skill with fixed ones in many places. So a new skill (numbers 45 to 5D) *works like* one of the game: seven places of the program
ask the routine of `NewSkills` (module 30) for the number of that one, and use its script and its effect. The name, the KI, the power, the quote and the added effects belong to the new skill. For a script of
its own, let it work like a skill which is not used otherwise, and change the script of that one.

## Items

New items work in the same way with the routine of `NewItems` (module 31). It writes the number of the other item to `$0D7C` as soon as an item runs. The name, the description,
the price, the settings and the portrait belong to the new item. In the original game the pointers for the portraits of the items are in front of the ones for other portraits, so there
is no room between them. The routine has a table for the portraits of all items, with 96 rows: the item each one works like (1 byte), the pointer to the graphics (3), the address of the palette (2), and
one bit for the half. The numbers 28 and 29 are left out, because their descriptions are used for something else.

## Halves of the portraits

Which of two portraits in an entry is shown is a bit in the table at 0x01257C. The program has the bits of the items and of the other portraits twice: it also reads them at 0x01258F and 0x012595.
The editor writes both. Versions before 0.89.0 with added portraits led these places to the wrong bytes, so the portraits of some items showed the wrong half. The
editor offers to repair such a ROM when it is opened. The same goes for new battlers, which did not have rows in the tables at 0x068370 and 0x0683D9.

## Names

The game has no names for groups or graphics. The names of new entries, and the entries of the lists with addresses, are in module 28 as a JSON text with a 0 at the end:

```json
{
  "Names": { "Groups": { "112": "Saibamen, all of them" } },
  "Items": { "SpriteEditor.Portraits": [ { "Name": "New portrait", "Offset": "0x10A0A5" } ] }
}
```

They are part of the ROM and of a patch, so everyone who opens it with the editor sees them.

## Master table of the texts

At 0x038F16 are 8 addresses with 3 bytes, one for each kind of message. Each one leads to a table with 2 bytes for each text, in the same bank. The pages Text: Messages and
Text: Quotes only use these tables, so they show every text and always the current one. The numbers of the texts are the ones in the scripts of the game. The texts of the story and the menus are in the same
tables, and are under Text: Dialogues.

A **quote** is a message with the number of a skill: the table at 0x0E8E3A (`1D:8E3A`) has one byte for each skill. When a quote has a number above 255, or a new skill needs one, the
routine of `SkillQuotes` (module 32) replaces that table with one of 2 bytes.

The codes at the end of a message decide how long it is shown. So a new one starts as a copy of another.

### Portraits in messages

| Texts | Code | Side |
|---|---|---|
| Dialogues, story | `F4`, number | In the window |
| Messages and quotes (the second table, `$0733` = 1) | `F4`, number, side | Beside the window: `00` left, `80` right. Only the highest bit counts |

The routine at 0x00D293 (`01:D293`) reads the third byte only for the messages and quotes. The editor has a text table of its own for them (`BattleText.cs`), with `<Goku A left>` and `<Goku A right>`.
There is only room for one portrait of a message, so the last one is shown. During an attack the game shows the portraits of the fighters itself. A portrait in such a message leaves a gap, and the
next portrait gets wrong colors. So the page Text: Quotes has no buttons for portraits, and the preview of a message with the name of the attacker or the target has a warning.
