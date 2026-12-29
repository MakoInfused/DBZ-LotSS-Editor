# Battler sprites and great apes

What the game stores about how a battler is shown, and what the editor changes when you pick another **Battle sprite**.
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
| 0x11 Vegeta (Oozaru), 0x4F Vegeta (Oozaru) | 0x8F |

In one place these five numbers are fixed in the program, at 0x00F663. It is used for the overview.
When a battler becomes a great ape or stops being one, the editor replaces this by a shorter routine which reads the kind.
It gives the same result for the original battlers. If other code is there already, the battler is not converted.

## Limits

* **A great ape has to fight alone.** The overview only loads its portrait, so other battlers in the same group are scrambled there.
  The page of the battlers shows a warning with the groups.
* The colors of the great apes are fixed, whatever battle palette is set. They are under Palettes, Great Apes.
* Events of the story still use the battler numbers. When the moon turns Gohan into a great ape, he becomes battler 0x10.
