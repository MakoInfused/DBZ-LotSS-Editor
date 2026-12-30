# Scripts of skills and items

The editor reads what it knows about the scripts from two JSON files in its `Resources` folder. They can be changed, for example when
a patch adds commands, or to give better names to sounds and graphics. Numbers can be written as `"0x1F"` or as normal numbers.

## Skills: Scripts_Skills.json

Every skill and action has two scripts, one for the user and one for the target. A script is a list of commands: one byte for
the command, and its values behind it.

| Name | Meaning |
| --- | --- |
| `Banks` | How the ROM is divided: size of a bank, first address in it (`Window`), first bank, and the bits of the bank number which count (`Mask`). |
| `Bank`, `BankBytes` | The bank with the scripts, and the places in the program which have its number. |
| `CopyFrom`, `Start`, `End` | What moves together, and where the scripts are in it. |
| `Tables`, `Pointers` | Lists of scripts, and single pointers in the program. |
| `PartNames` | Names for the parts which several scripts share, in the order of their addresses. Only used while there are exactly as many parts as names. |
| `LongJump` | A command which jumps to an address. It is used when a jump gets too far for one byte. |
| `Values` | Lists which explain numbers, see below. |
| `Commands` | The commands. |

A command has a `Code`, `Name`, `Group`, `Description` and `Arguments`. `Ends` means that nothing behind it runs. Without a name it is
shown as unknown. An argument has:

| Name | Meaning |
| --- | --- |
| `Type` | `Number` (without it), `List` (an item of a list of the editor, with `ItemSource`), `Choice` (one of `Choices`), `Check`, `Skip` (jump over a number of bytes) or `Address` (jump to an address). |
| `Length`, `Offset`, `Bits` | Bytes, the first byte behind the command, and the bits which belong to it, such as `"0-3"`. |
| `Minimum`, `Maximum`, `Default`, `Unit`, `IsHex`, `Signed` | How a number is entered. |
| `Values` | The name of a list in `Values`. The number gets a “Choose…” button. |
| `Usual` | This number is not mentioned in the list of commands. |
| `NoJump`, `NoJumpName` | Jumps up to this number mean something else. |
| `Unless` | The argument is missing when another one (`Argument`, and all in `And`) is one of the numbers in `Is`. |

### Names of places

When scripts were moved to the expanded storage, names which the user gave to places are at the end of the bank: for every name its
address (2 bytes), its length (1) and the text (UTF-8). Behind them are the number of these bytes (2) and the letters `NM`.
The game does not read them.

### The lists in Values

Every entry has a `Number`, a `Name` and optionally a `Description`. Numbers which are not in a list can still be entered.

* **Actions:** the scripts which do not belong to a skill, by their number in `Tables`. The names come from the code which starts them, the
  messages, and from watching them. A few are only reached in special cases which were not seen in the running game.
* **Sounds:** the names describe what was measured: length, height and noise. Rename them if you know better ones.
  A few sounds go on until they are stopped, by FF (the last one) or by their number plus 80.
* **Graphics:** what is loaded for an attack, and the place it is made for. The pictures come from the ROM, see “Graphics of attacks”.
* **Poses:** 00 to 19 are the same for every battler. Numbers above are different for each of them. The pictures come from the ROM.
* **Messages:** empty, because the texts come from the ROM. `BattleMessages` in GameLayout.json says where they are.
* **MessageNames:** what is shown for the codes of names and numbers in the messages.

### Battlers who transform

“Change battler” only lasts until the skill is over, and “Update portrait” shows the portrait which belongs to it. What makes a
transformation last is in the program of the game (05:9010 and 05:983A): when Zarbon, Frieza (Form 1) or Frieza (Form 3) was beaten,
it runs “Transform” by itself. Then it looks at the last “Change battler” and starts the next battle:

| Last battler | Group |
| --- | --- |
| Zarbon (Transformed) | 39 |
| Frieza (Form 2) | 54 |
| Any other | 6E |

“Swap bodies” is different. It exchanges both battlers in the battle itself, and makes the user Captain Ginyu.

## Graphics of attacks: AttackGraphics.json

The tiles of all backgrounds, beams and effects are in 27 compressed sets, which several of them share. The file has only addresses:

| Name | Meaning |
| --- | --- |
| `SetPointers`, `SetCount` | The list of pointers to the sets (3 bytes each). |
| `SetNumbers` | One byte for every number of graphics: its set. `SameSet` has the exceptions. |
| `Frames` | The list of pointers to the pictures of effects, which are made of sprites. |
| `Rows` | Rows of tiles which are visible. |
| `Items` | One entry for every background or effect, with its `Id` and `Palette`. |

An effect has `Frames`, the numbers of its pictures. A background has a `Layout`, which says how its tile map is stored, and an
`Address`, or a `Pointer` to it (`PointerLength` 2 or 3):

| Layout | Content |
| --- | --- |
| `Patches` | A position (2 bytes), then tiles (2 bytes each). FFFE starts another piece, FFFF ends. |
| `Packed` | A compressed map of 32 x 32 tiles. |
| `Rows` | Pointers to rows. A row has the number of empty tiles at the border, then the tiles of the left quarter, which are mirrored. |
| `Block` | A position, then tiles until FFFF. Behind the right border it goes on in the next row, under the first tile. |
| `Bytes` | Tiles of one byte, `Width` in a row, from the tile `Start` on. |
| `Fill` | The tile `FirstTile`, `Count` times. |

An import changes the tiles, not the maps. So the same tile can only look the same everywhere, and nothing can be drawn where the map
is empty. Many beams flicker, because the game switches between the first three groups of colors of the palette in every frame.

## Items: Scripts_Items.json

Items are not data in this game, but small pieces of program. A table (`Table`, `Count`) has a pointer to each. Most start with the
same few bytes (`HeadLength`, `HeadCheck`), followed by a list of addresses, one for each step. The game runs one after the other.

A step in `Steps` has an `Id`, the `Addresses` where the game has it, its `Length`, and a checksum (`Check`, CRC-16 without the values).
When the checksum does not match, a patch has changed the step and the editor leaves it alone. `Offset` is the place of a value in the
step. `CanCopy` means that the step also works at another address, which is needed for other values. `Code` is a replacement for steps
which do not, and `Place` a step which only works as this command of the script.

A few items (Vegeta, Escape and others) have no list. Their whole code is one step. The values in it can be changed right away. When such an
item is converted, it gets the steps in `Commands` (their `Id`), or a list with only its own step, so commands can be added in front of it. `Ends` has to be set for every step which can be the last one of a list.

Some values are not plain numbers. “Window” is an entry of the list at 02:E322, which says what windows open together. “Dialogue” is an
entry of the list at 07:8000. Each is a row of words with 2 bytes: Dxxx chooses a list of texts (there are 8, see 07:8F16), numbers below
1000 are texts of it, others are commands, and FFFF is the end. `Conversations` in GameLayout.json has the addresses. Their names are not
in `Values`, because the editor reads the texts from the ROM.

With “Item commands” on the Global page, the routine in `Routine` is installed in a bank of the expanded storage:

| Address in the bank | Content |
| --- | --- |
| 8000 | The routine. |
| `Table` | 4 bytes for every item: the address of its list (0 when the item is unchanged) and the pointer which the game had. |
| behind it | The lists: one byte with the number of steps, then 5 bytes for each: address with the bank (3), and `Id` (2). |

`Hook` is a small jump to it, which is written to free bytes in the bank of the items. Turning the option off restores everything.

### Guests

“Battler joins the party” (`Id` 0107) lets any battler fight until the end of the battle. The original game only has Vegeta (battler 4A), and looks for his
number in several places. A step with `Needs` uses a routine outside of the script: here it is `Guests.json`, module 10 of the address table. The
editor adds it with the first command of this kind and removes it with the last one.

A guest has the number 0D where others have the number of their character (`$0B1C`). The routine changes these places:

| Place | What |
| --- | --- |
| `01:BB2F` | The cursor for the cards skips guests |
| `03:8243` | Every guest gets a card by himself |
| `05:8FBF` | No experience |
| `01:FE81` | The backup of the battle power has only room for characters, so it is not used |
| `01:A989` and others | The name is the one of the battler |
| `06:E8CF` | All guests leave after the battle |

The values are those of the battler, but at most 999 HP and KI, and without the last two digits of the battle power, which are the random range of enemies.

### Transform and more battle power

These commands have code of their own, so the original game is not changed for them:

- “Transform” (`Id` 0109, or “Transform for good”, 85, in a skill) uses the table of the transformations, see characters.md. It gets the address of that table from the
  program (`03:85FB`), because the editor can move it. The rest is done by the game (`03:85F0`), as in the story. The backup of the battle power
  (`$7E4C00`) gets the new value, so the character keeps it after the battle.
- “Raise battle power by an amount” (`Id` 0108, or “Raise battle power”, 86, in a skill) multiplies with the percentage and adds the points. In a battle it sets bit 5 of `$0B00`,
  like the original command, or the bit of an enemy in `$1529`, like Power Up (BP). The game brings back the old battle power when the battle is over.

The scripts of the skills have the commands 00 to 84 in the game. A command with `Needs` in `Scripts_Skills.json` uses the routine in `SkillCommands.json`,
module 11 of the address table. `05:CAF0` jumps to it, and it returns to the game for all other commands. The editor adds it with the first command
of this kind and removes it with the last one.

### Items which turn into another one

When item 09 (Launch, blonde) is used, the code at `01:8C63` looks at two bits of a counter. In one of four cases it runs item 1B (brunette) instead, which only
shows a text. The page of the item has the chance and the other item.

Other items can do this as well. As long as only Launch does, or nobody, the numbers are at these places. Otherwise the editor adds the routine in `ItemSwaps.json`
(module 12). It has two bytes for each item: the bits of the counter which have to be 0, and the other item (FF for none). `01:8BDC` jumps to it, before
the player chooses an ally or a card, and Launch’s own code is turned off.

The effect of Launch sets bit 4 of `$0B00` for the chosen ally: until the next round, every
card counts as his favorite one.

## Effects which are not in the scripts

A script only shows a skill. What it does is in the program. `Effects` in `DataEditor_Skills.json` has the numbers which can be changed there:

| Skill | Place | Effect |
| --- | --- | --- |
| 2C Power Up (BP) | `05:A700` | Adds half of the battle power to it, or a quarter for battler 2F. Only once for each fighter in a battle |
| 25 Power Up (Defense) | `05:A34A` | Adds 20 to the defense of a random enemy who can still fight. It does nothing with KI |

The game compares the number of the skill with those which have an effect, one after the other, once before the skill (`05:A291`) and once after it (`05:A581`).
`Effects` also names those without numbers, such as stunning. `IsFixed` is for skills which are made for their effect: it cannot be turned off.

More effects can be added to every skill, and the one of the game can be removed. For that, both places call the routine in `SkillBoosts.json` (module 13).
It has 16 bytes for every skill:

| Byte | Content |
| --- | --- |
| 0 | 1 = without the effect of the game, 2 = battle power only once, 4 = more defense for anybody on that side, 8 = uses up all KI, 10 = the skill does no damage, 20 = the user becomes another battler |
| 1 | More battle power in percent (2 bytes) and points (3 bytes) |
| 6 | More defense |
| 7 | Less defense for the target in percent |
| 8 | Chance of stunning in percent, and the turns |
| 10 | HP which the target loses to the user, in percent of what it has |
| 11 | KI which the target loses, in percent of its maximum |
| 12 | With option 1: the script of a skill whose effect the game uses instead, or 0 |

Behind the rows is a list with 60 entries for the changed battlers: the skill (FF for none), the battler (FF for any), the new battler, and more battle power in percent
(2 bytes). `$7E4C40` has the battlers which the characters had before, and `$7E4C50` the new ones. `06:E876` jumps to a third part of the routine, which brings them back
after the battle, with their defense and favorite card. A fitting entry replaces the Kaioken of the game.

For byte 12, the routine gives the game the number of the other skill (scripts start at 1F). `IsCopy` leaves out effects which another skill has as well. The effects of the
game show their own message instead of the damage, and then there is none. Only the one with `KeepsDamage` does both.

“Only once” uses bit 5 of `$0B00` for allies, and `$1529` for enemies, like Power Up (BP). Stunned fighters have 80 and the number of turns in `$0B19` or `$0E19`.
The game resets defense and stunning after the battle. Without its effect, the game does not recognize the skill, so the routine chooses the message for skills
which do no damage. The editor removes the routine when no skill needs it.

The original code of 2C has no number for the half: it shifts the value. The first change replaces it with code of the same length, which
multiplies with a number and divides by 256. With 128 and 64 the result is the same as before, which was checked in an emulator.
