# Options of the game

The switches on the page Global, and what they change in the game. Checked in an emulator with the Overhaul patch 0.98. Addresses are offsets in
the file without the 512 byte header, or SNES addresses when they have a colon.

There are two kinds:

* **Changed bytes.** They work in every ROM. Their addresses are in `GameLayout.json`.
* **Routines.** They go to the expanded storage, or to an address which the user chooses, see `storage-monitor.md`. `GameOptions.json` has the code, the settings in front of it, and the places of the program which
  call it. A routine is only in the ROM while its option is on. When it is turned off, the program gets its original bytes back.

| Module | Option | Settings in front of the routine |
| --- | --- | --- |
| `StartingParty` | Members 3 to 9 of the party in a new game | 7 times character and level, `FF` = nobody |
| `DebugMenu` | Debug menu | The buttons to hold, as in `$43` (A X L R) and `$44` (B Y Select Start and directions), and the words as numbers of the font: 10 with 7 characters and 2 with 28 |
| `EncounterTrick` | Y does not stop random battles | None (one unused byte) |
| `EncounterPause` | No battle right after a battle | How many checks are left out |
| `FlyerPalettes` | Flyer palette, on the page Battlers | A byte for every battler, `FF` = the palette of the flyer |
| `Refusals` | Refuses to fight, Attacks first and Stops fleeing enemies, on the page Battlers | Three lists with the chance of every battler (128) in steps of 1/256, `FF` = always |
| `BabyGohanPalette` | Baby Gohan palette in another bank, on the page Battlers | The SNES address of the palette (3 bytes), see `battler-forms.md` |
| `KaiokenNumber` | Number in the quote, for the Kaioken on the page Skills | 0 = the level of the table, 1 = how many times as strong, rounded down. See `battle-data.md` |
| `EnemyFlight` | Own chance to run away, on the page Groups | A byte for every group (256): the chance in percent, 101 = always, `FF` = the one of the game |
| `ScouterParty` | Scouter stays with its party | None (one unused byte) |
| `ScouterPower` | None. It comes with *Higher limit*, or when a scouter can measure more than 999,999 | 1 = enemies have a fourth byte, the limits of both scouters (4 bytes each), and 1,000,000,000 to 1,000,000 (4 bytes each) |
| `Damage` | Change the formula | How the battle power counts (0 in full, 1 square root, 2 not at all), percent (2 bytes), random part in percent |
| `BigPower` | Higher limit | The highest battle power (4 bytes), the fourth byte for every battler (128), and the fourth byte for 100 rows of the level tables of 13 characters |
| `PowerNumbers` | Narrow digits, Show millions | 1 = in millions from a number on (0 = only without room), digits after the point (0 to 2), 1 = there are 4 bytes, 1 = narrow, the letter for millions, 9 times 7 tiles for narrow digits, and the digits as 8 rows of bits for a distance of 7 and of 6 dots, and the number from which on it is in millions (4 bytes) |

| `NarrowText` | Letters of different widths | Which texts: 1 character stats, 2 menus, 4 dialogues, 8 battle messages, 16 item descriptions, 32 story and system messages. Behind it are the widths and the rows of bits of the letters |

The routines use the RAM from `$1900` to `$1FEF`. The game sets it to 0 when it starts and never uses it.

## Starting party

`03:EA95` creates two characters with `03:B203` and stores the size of the party in `$01BB`. There is no room for more, so the routine takes over
before the size is stored. A character has `20` bytes from `$0B00` on, and there are 9 places.

## Level up

`03:848F` fills HP and KI after every level. *No HP and KI restore on a level up* on the page Global, tab *Party*, jumps over that (`80 0C` instead of `C2 20`). The highest HP and KI still grow.

## Gravity training

A win against the gravity machine always gives 2 levels in the original game, no matter how strong it was. The option changes a few bytes, so that the
training counts like any other battle and gives the experience of the battler (Gravity Machine x10 to x100). The messages for that are already in the game.

## Debug menu

The menu is still complete in the game (state `$24` = `8A`), but its Japanese words are drawn with the English font. The routine writes the words of
its settings over them. They are English at first, and can be changed on the page Global for a translation. No combination of buttons which opens it was found in the program, so the option adds one.

| Entry | What it opens |
| --- | --- |
| Map | Any map. The story decides who is in the party there. |
| Load | The saved games |
| House | The inside of a house |
| Party | The size of the party |
| Face | A portrait, shown in the menu |
| Battle | A battle against any group of enemies, with the current party. A and B change the number by 1, X and Y by 10. The numbers are the ones of Database: Groups. |
| Sprite | A battler, shown in the menu. A and B change the battler, X and Y the pose. It reacts slowly. |
| Flight, Flyer | A flyer, shown in the menu |
| Scene | One of the scenes of the story |

*Battle* only showed a black screen in the original menu. The option replaces it.

*Sprite* starts the menu again, so the game shows its Japanese words with the English font and what comes behind them in the ROM. The option writes its own words once more and
sends them to the screen (`01:B67A`). They are behind the sprites, so that the battler is in front of them. A ROM with an older version of the option gets this when the option is turned off and on again.

## Damage

`05:B801`. Everything is rounded down after every step.

    damage = (power A x (card A + 4) x power + power A - power B) x 16 / (power B x ((card B + 4) x Defense / 10))

*A* attacks *B*. Power is the battle power, with a quarter more when the card has the own symbol of the battler or the wild one. Z counts as 10.
Counterattacks use 8 instead of 16. The two 4 are at `0x2B826` and `0x2B8AE`, and can be changed in every ROM.

## Battlers who refuse to fight, attack first or stop fleeing enemies

`05:ACDE`, once at the start of every round. In the original game this is only for battler 50 (Vegeta on Namek) in the own party: his number is in the program, at `0x2ACEC`. The
last three bits of the frame counter `$4F` choose one of 8 entries at `05:AD95`.

| `$14EB` | Chance | What |
| --- | --- | --- |
| `80` | 3 of 8 | "I don't want to!" (message 0E8). He loses his turn (`$0B18` = 0). When nobody else has a card, another member with one of the first four places takes his, and it becomes `83`: "Vegeta sent ... in his place!" (0E9) |
| `81`, `82` | 5 of 8 | He fights. In the first such round of a battle, he attacks before everybody else in 4 of 5 cases: "Vegeta attacks first!" (0EA), `$14ED` |

An enemy who runs away is stopped by the first member of the party whose kind is `0F` (every form of Vegeta, but not the great ape) in half of the cases, `05:8CDD`: "Hey, you! Vegeta attacks!" (0ED).
It is a normal attack, so an enemy who survives it stays in the battle. Group 4E is an exception.

The three fields on the page Database: Battlers, tab *Behaviors*, make all of this a chance for every battler. The routine is only in the ROM while a value is different from the original.

* **Refuses to fight:** it goes through the party and takes the first one who refuses, so there is only one in a round. The sentence shows the battler who says it: in the original, the picture of
  Vegeta is in the program at `0x290DE`. Others say "I don't want to!" when somebody takes their place.
* **Attacks first:** the first one in the party with luck, once in a battle, and only when nobody refuses. Everybody has a random number of his own. With 50 % for two of them, the first one attacks first in 50 % of the battles and the second one in 25 %. With 100 %, it is always the first one. His place is in `$1E46`, for `05:8487`. The sentence is only shown for Vegeta, because his name is in it.
* **Stops fleeing enemies:** this is decided at `05:85ED`, before the enemy runs, because the picture of the one who stops him is already loaded there. His place is in `$1E48`, `FFFF` = nobody.
  Others show the usual sentence of an attack.

Dende and great apes have no pictures for the first and the last one. New battlers get the chances of the one they are a copy of.

**The original game stops** when Vegeta refuses and nobody of the party is left who could take his place: the search at `05:AD43` never ends. With the routine, he attacks himself then.

`$1E40` to `$1E49` are used while the routine runs. Older versions are replaced when a value is changed, and keep their chances. This was checked in an emulator, with 256 different moments for each setting.

## Scouters

The items 10 (Scouter A) and 11 (Scouter B). `$01AF` is the one which is on, and `$01AE` is `80` plus what it has been used for.

| What | Where | Original |
| --- | --- | --- |
| Highest battle power | `0x00F410`: 25 bytes of program for both | 22,000 and 300,000. It explodes above that |
| Number of uses | `0x01532D` and `0x015335` | 4 and 7 |
| Bits for counting | `0x015320` and `0x00E830` | `07` |

Using it is the first use, in a battle or on a map. Every start of a battle is one more, and at the last one it stops. So it lasts one battle less than the number: 3 and 6 with the battle it
is used in. The editor shows it like that. For more than 6 battles, it makes the bits for counting `7F`.

The original program has only 2 bytes for the battle power of Scouter A. Above 65,535, the editor writes another version, which is just as long and has 3 bytes for both.

**High battle power:** the original display has 6 digits, and the first one is wrong from 1,000,000 on. `ScouterPower` shows up to 10 digits. With *Higher limit* it also counts with 4 bytes, in `$0740` to `$0743`.
The speed is the fastest one of the game plus a part of the battle power, so that even the highest number only takes some seconds. The limits are in its settings then. The ones in the program are
still written, but not higher than 16,777,215. They are used for enemies without a fourth byte.

**The party changes:** the game never turns the scouter off when the story changes the party, so it goes on for the next one. `ScouterParty` remembers who used it. When a battle starts, or when a scouter
is used, it compares them with the party:

* More than half of them are there: the scouter goes on, and belongs to the ones who are in the party now. At exactly one half, the one who was first in the party has to be there.
* Otherwise, it is put aside with what it has been used for. If no scouter is on, it looks for one which was put aside by this party, and that one goes on where it stopped.

When two parties with a scouter come together, the one which is on is used up first, and the other one after that. There is room for 5 scouters. After that, the oldest one is lost.

It does not change the places where the party changes, because there are many: every part of the story starts with an empty party (`03:EA3C`).

| Address | Bytes | Content |
| --- | --- | --- |
| `$7E2AC2` | 2 | Who the scouter belongs to: a bit for every character |
| `$7E2AC4` | 1 | Who was the first of them |
| `$7E2AC5` | 5 times 5 | Scouters which wait: the same 3 bytes, `$01AE` and `$01AF` |

This is a part of the saved game which nothing else uses (`0x2C2` in each), and the game sets it to 0 when it starts. So old saved games work, and the sum and the safety copy include it.

All of this was checked in an emulator. In the ROM of the test, the parties were put into the memory directly and not by playing the story.

## Random battles

The routine starts at `02:D1F6`.

* The time between two checks is at `0x15222`. The game counts every second frame, so 59 means 2 seconds.
* The game chooses one of the 8 groups of an area with the frame counter `$51`, but it only gets there in even frames. So only four of them ever
  appeared. With `30` at `0x15370`, it uses the random number `$30` instead, and all eight appear.
* `01:80AE` lowers the chance `$0D8A` with every press of Y while flying, even without the fast flight. At 0, there are no battles. Below 0, there
  is one at every check.
* `02:D281` sometimes sets `$01BF`, which starts another battle right after the one which interrupts the fast flight.

## Groups which run away before a battle

`01:F871`, once before every battle. "The enemy runs away!" (`$0EA2` bit 7) ends it before it starts. The game compares a random number from 0 to 100 with a chance:

| Chance | Average battle power of the party |
| --- | --- |
| 10 | Less than the one of the enemies |
| 40 | The same or more |
| 20 | At least twice as much |

These can be changed on the page Global, tab *Battles*. They are at `01:F8B1` (less), `01:F8F8` (the same or more) and `01:F8D0` (twice as much). 101 = always.

Nothing of this happens when the story starts the battle (`$01AE` bit 7), or when `$0EA2` has bit 5. Once in 32 battles, it is "Looks like an easy fight!" instead (bit 6).

Battles of the debug menu set bit 5, so they do not count as random ones. `$1907` remembers that until the game is back on the map, and then both are cleared.
A debug menu of an older version does not do that yet: *Update the debug menu* on the page Global replaces it, and keeps its words and buttons.

*Own chance to run away* on the page Groups replaces the number at `01:F8FA`. The routine is only in the ROM while a group has its own chance. Checked in an emulator with 24 battles for 0 and 100 %.

## Enemies who run away during a battle

`05:BC5B` decides it before the turn of an enemy. Every battler has a byte in the table at `0x683D9` with two reasons, one in each half. They are on the page Battlers, tab *Behaviors*, *As an Enemy*:

| Reason | Chance | Original game |
| --- | --- | --- |
| 0, 8 | Never | |
| 1 After three rounds | 100 % | Right |
| 2 A quarter of the HP or less | 25 % | Compares with a wrong number |
| 3 A tenth of the HP or less | 25 % | Compares with a wrong number |
| 4 No KI left | 100 % | Checks the wrong enemy |
| 5 Vegeta is there and stronger | 50 % | Leaves out a part of the battle power |
| 6 Somebody of the party is stronger | 25 % | The same, and only looks at the first one |
| 7 One of the group was defeated | 50 % | Right |

All of them which look at the enemy take the one in the middle, and not the one who acts. *Fix the reasons to run away during a battle* on the page Global, tab *Battles* (`FlightReasons` in `GameOptions.json`) changes `05:BC70`, `05:BCA7`,
`05:BCFF` and `05:BD05`, and needs no space. The program was simulated with all 256 random numbers for every reason, before and after the fix. Only the one with no KI was also seen in an emulator.

## When the party runs away

*Run* in the menu of a battle is decided at `03:80BA`. The game compares a random number from 0 to 100 with a chance: "You ran!" when it is lower, or else "You were unable to escape!" (`$0C41` bit 7).

| Average battle power of the party | Chance | Address |
| --- | --- | --- |
| Less than the one of the enemies | 25 | `03:80D8` |
| The same or more | 40 | `03:80E7` |
| At least twice as much | 50 | `03:80FA` |
| At least four times as much | 77 | `03:80FF` |

These can be changed on the page Global, tab *Party*. 101 = always. The chance does not change with the number of tries. It does not count when `$0C41` has bit 6 (never gets away) or bit 5 (always does), which
some scenes of the story set, and after "Looks like an easy fight!" (`$0EA2` bit 6, always). Checked in an emulator with 0 and 101 for each of the four.

The original game compares the averages in the wrong order here too, see *Chance to run away* below.

## Battle power with four bytes

The original game has 3 bytes at `07` to `09` of every battler (32 bytes each: allies from `$0B00`, enemies from `$0E00`, and the two who fight at
`$1400` and `$1440`). Items stop at 9,999,999. Everything else can go up to 16,777,215, and training beyond that starts again at 0.

With *Higher limit*, byte `1F` of the battler is the fourth byte. The game copies battlers as a whole, so it goes along into battles and saved games.
The game used it for the position of the chosen skill (`03:87AD`), until all commands of a round are confirmed (`01:9E5C`). That is now at `$1A40`.
About 45 places are changed: levels, training, items, transformations, skills, the copies outside of battles (`$7E4C00`, fourth bytes at `$1B50`),
random enemies, flight before a battle, comparisons, and what is shown.

* **Damage** only depends on how the two compare, so both are halved until they fit into 3 bytes.
* **Saved games** get the mark `34 50` at `$7E2BE8`. Without it, the fourth byte is from the original game and is set to 0. The original game can still
  load the new ones, but only knows the lower 3 bytes.
* **Chance to run away:** the original game compares the averages of both sides in the wrong order, so the chances are wrong as soon as one is above
  65,535. With this option they are right.
* **Battlers** and **levels** have the fourth byte in the settings of the routine. The level tables themselves stay as they are, with 3 bytes. When the
  option is turned off, a level which adds more adds 16,777,215.
* **Items** have copies of their commands. All of them are written again with the current code when one of these options is changed, so older ones know the
  fourth byte as well.

## Unlock item and training limit

This only changes a few bytes at `0x00DF71` and `0x00E576`, and needs no space. Items like Kaio and Guru stop at 16,777,215 instead of 9,999,999, so a character with 9,999,999 gets stronger.
Training stops there as well, and does not start again at 0. It works with and without *Higher limit*: together, both go up to the highest battle power of that option. The commands of the editor and
the added effects of skills use the same limit. They notice it by the byte at `01:DF74`.

## Numbers for the battle power

The game has room for 7 digits: in the status menu, in battle, in the panel of a fight and at the training. The original game leaves out the first
digit from 10,000,000 on.

* **Narrow digits** are part of the routine `NarrowText`, which is added for them if necessary. They have a distance of 7 dots for up to 8 digits, and 6 dots for 9. They are drawn into tiles of the font with Japanese characters which
  the English game does not use (`5D` to `7A`, `1E` to `31`, `37` to `3A`, `44`, `48` to `4F`), for up to 9 numbers at once. The editor makes them from
  the font of the ROM. Letters of your own at these places, for example for a translation, are overwritten while the game runs.
* **Millions:** `16M`, `16.7M` or `16.77M`, without rounding. From 1,000M on there is only room for one digit after the point. They are used from any number of at least 1,000,000 on. Numbers without room are always shown like this.

## System graphics

*Database: Global*, tab *Menus*, has the graphics of all menus: the font, the windows, the cards and the status icons. The game unpacks its own from `0x040000`. The English
translation lets it do that, and copies others over them: `00:C704` jumps to its code, which calls `10:A000`. That checks whether these graphics were unpacked, and copies 0x1800 bytes from the address
at `0x08201D`.

* **Original graphics:** the byte at `0x08200F` is `80` instead of `D0`, so the copy is always skipped. Nothing else changes, and the texts are still the English ones. They are shown with Japanese characters then.
* **Others:** every entry of *Sprites: System* without compression, with all of it in one bank. Its address is written to `0x08201D`.

Letters of different widths and narrow digits are drawn over Japanese characters which the English graphics still have. The original graphics need these for Japanese texts, so both are turned
off when they are chosen.

## Letters of different widths

The game draws one tile of 8 dots for every letter. With this option each letter only takes the room it needs, so more text fits into a line. The kinds of
text can be chosen one by one, and all together are every text of the game:

| Kind | What |
| --- | --- |
| Character stats | HP, KI, BP, level, speed and experience, in the status menu, the lists of the party and in battle |
| Menus | All menus with their lists: names, skills, items, shops, saved games |
| Dialogues | What characters say on the maps and in the story |
| Battle messages | Attacks, levels, found items, and what battlers say |
| Item descriptions | The texts of the page Text: Descriptions |
| Story and system messages | The narrator, people in houses, wishes, "Nothing there!" |

* **Widths** come from the letters in the ROM: the dots which are used, and one more as a gap. Digits are all equally wide. After a change of the font, turn a kind off
  and on again.
* **Tiles.** Every picture of a letter over a border of tiles is a new tile. They are drawn over characters of the font which the English game does not
  use (the same as for narrow digits), and in menus over the pictures of the cards while no card is shown. When none is left, the rest of a text has the original width.
* **Line breaks** stay where they are in the text. The preview of the editor and its check for long lines use the real widths.
* **Fights.** The numbers in the panel of a fight keep their width, because that panel has its own graphics.
