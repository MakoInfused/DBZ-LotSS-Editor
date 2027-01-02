# Battler sprites and great apes

What the game stores about how a battler is shown, and what the editor changes when you pick another **Battle Sprite**.
All addresses are PC addresses without the copier header. The numbers are in `Resources/BattlerForms.json`.

## Tables with one entry for each battler

| Address | Size | Content |
|---|---|---|
| 0x0F4B06 | 4 | Battle palette (24 bit SNES address), then the number of the battle sprite |
| 0x068200 | 1 | Kind of the battler, see below |
| 0x00FCA7 | 1 | Size on the overview of a battle. 8 for great apes, which are shown as their portrait |
| 0x00FD10 | 1 | Window on the overview |
| 0x00FD79 | 2 | Position on the overview |
| 0x012597 | 2 | Pieces of the sprite on the overview, as an address in bank $02 |

The last four always belong to the sprite in the original game: battlers with the same sprite have the same values.
If only the sprite is changed, its pieces are in the wrong places on the overview. So the editor changes all of them together.

## Great apes

The game does not decide by the sprite who is a great ape. It looks at the **kind** at 0x068200:

* The highest bit (0x80) is set for a great ape.
* The other bits are the battler it is based on. A great ape based on 0x09 (Gohan) has brown fur, all others have the armor.

| Battler | Kind |
|---|---|
| 0x10 Gohan (Oozaru), 0x4C Golden Oozaru, 0x4D Gohan (Oozaru) | 0x89 |
| 0x11 Vegeta (Oozaru), 0x4F Golden Armored (Oozaru) | 0x8F |

In one place these five numbers are fixed in the program, at 0x00F663. It is used for the overview.
When a battler becomes a great ape or stops being one, the editor replaces this by a shorter routine which reads the kind.
It gives the same result for the original battlers. If other code is there already, the battler is not converted.

## Limits

* **A great ape has to fight alone.** The overview only loads its portrait, so other battlers in the same group are scrambled there.
  The page of the battlers shows a warning with the groups.
* The colors of the great apes are fixed, whatever battle palette is set. They are under Palettes, Great Apes.
* Events of the story still use the battler numbers. When the moon turns Gohan into a great ape, he becomes battler 0x10.

## Baby Gohan

Gohan (battler 0x09) attacks with his head in the scene "Leave my dad ALONE!". In animation 0x5C and in pose 0x1E the game does not use his battle palette,
but the one at 0x0F4E4E, which is also the battle palette of SS Gohan. So changing the colors of SS Gohan changes Baby Gohan too.

| Address | Content |
|---|---|
| 0x02C092 | Checks the battler, the animation and the pose |
| 0x02C0A6 | `A0 4E CE 84 00`: only the lower two bytes of the address. The bank is the one of his battle palette in the table at 0x0F4B06 |

The button **Separate from SS Gohan** (page Battlers, tab Graphics, only for 0x09) unlocks the field **Baby Gohan palette**, where every palette of the list can be chosen. No palette is added.
The palette of Tien has almost the original colors.

* A palette in the same bank as the battle palette of Gohan only changes the two bytes at 0x02C0A7.
* For a palette in another bank, the five bytes jump to a short routine (31 bytes with its mark), which reads the full address in front of it and continues at 0x02C0B1.

When the battle palette of Gohan changes to another bank, the editor writes the palette of Baby Gohan again, so it stays the same. This can add or remove the routine.
**Use the palette of SS Gohan again** goes back to 0x0F4E4E. The same happens when the chosen palette is removed from the list.

## Battlers without a sprite

The original game has no value for this. The battlers 55 to 5F (gravity) have the sprite of Goku in their data, and in a normal battle they are
drawn like that, with wrong colors. They are only used in the gravity training: a kind of battle (bit 7 of `$01D6`) which the story starts with a
command of its own, and which never draws the enemy.

*No sprite in battle* on the page Database: Battlers adds a block of the expanded storage (module 7 in the address table) with a list of 128 bytes,
one for each battler, and a routine behind it. The game calls it where it draws a battler (`05:9B21`) and his shadow (`05:C216`).
`HiddenSprites.json` has the routine and both places. In the gravity training the enemy stays invisible, because the game loads nothing for him there.

## Battlers of the same character

| Battler | When |
| --- | --- |
| 39 | Goku after the training with King Kai |
| 3A | Goku while he uses the Kaioken. The game sets it with the skill, and goes back to 39 when it is over. For others, see *Kaioken* in `battle-data.md` |
| 3D, 41, 44 - 46 | Piccolo, Krillin, Tien, Yamcha and Chiaotzu after the training with King Kai (`03:D203`, table at `0x1D249`) |
| 42, 43, 47 - 49 | Gohan, Krillin, Tien, Yamcha and Chiaotzu with their unlocked potential (`03:CFC8`, table at `0x1CFFC`) |
