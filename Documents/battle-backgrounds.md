# Backgrounds of the battles

What the pages Sprites: Backgrounds and Palettes: Backgrounds show and change. Addresses are offsets in the file without the 512 byte header, or SNES
addresses when they have a colon. The editor reads them from `BattleBackgrounds.json`. The pictures of the maps are in `map-backgrounds.md`.

## How the game stores them

There are 15 backgrounds. Each has two pictures, one behind the other. They are 512 pixels wide, so the screen shows half of them.
The front has two halves with an address each. The caves and Goku's spaceship have the same half twice. The spaceship has no back picture.

The tiles are shared: 13 backgrounds have the same ones in front, and all but the spaceship the same ones in the back. A change on the *Tiles* tab is stored once in
the expanded storage, and all backgrounds which shared the tiles before point to it. An imported picture gets tiles of its own.

| Picture | Size | What |
| --- | --- | --- |
| Front | 512 x 168 | The ground. It moves away downwards when a fighter flies up |
| Back | 512 x 512 | The sky. Row 344 is at the top of the screen when both fighters stand |

The table at `0x0E85F1` has 24 bytes for each background, 8 pointers with 3 bytes: the colors of the front and the back, 2 maps for the front, and
4 maps for the back. A map has 32 tiles in a row with 2 bytes each and is compressed. The colors are 8 palettes with 4 colors for each picture. The first one of
each palette is transparent. Behind everything is the very first color of the front.

The tiles have 4 colors. All backgrounds share them, with two exceptions for the front:

| Tiles | Address |
| --- | --- |
| Front | `0x8C000`, King Kai's planet `0x8D691`, Goku's spaceship `0x7779E` |
| Back | `0x8CC45` |

The routine at `05:98C8` chooses the background. In caves, the table at `0x0E9532` has a number for each map. Outside, it depends on the planet and the kind of ground.
The table at `0x0E9555` turns the numbers into the ones of the backgrounds.

## Own backgrounds

An imported picture gets its own tiles, maps and, when they are new, colors in the expanded storage. The pointers in the table are changed. The tiles
need a small routine, because the game has no pointers for them. It is module 8 in the address table:

| Offset | Content |
| --- | --- |
| `0x000` | A copy of the original table, for *Use the original* |
| `0x168` | Two pointers for each background: tiles of the front and the back. 0 for the ones of the game |
| `0x1D0` | The routine, called at `05:9937` and `05:993D` |

There is room for 512 tiles for each picture. This was checked in an emulator: both pictures, the colors and flying up.
