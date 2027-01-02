# Backgrounds of the maps

What the page Sprites: Maps shows and changes. Addresses are offsets in the file without the 512 byte header, or SNES addresses when
they have a colon. The editor reads them from `MapBackgrounds.json`.

## How the game stores them

There is no picture for every map. A map is a grid of screens, and nearly everything is shared:

| Data | Address | Content |
| --- | --- | --- |
| Layouts | pointers at `0x372DE`, 2 bytes per map | Width and height in screens, then the number of each screen |
| Screens | addresses at `0x371EE`, 2 bytes per screen | The upper two bytes of the address. A screen has 16 x 16 blocks, 2 bytes each |
| Blocks | `0x4EFB0` outside, `0x47A00` inside | 2 x 2 tiles, stored as a tile map which is 32 tiles wide. The upper byte of a tile comes first |
| Tiles | `0x40D4C` outside, `0x43F20` inside | One compressed set for all outdoor maps and caves, one for all rooms |
| Walls | `0x36035` outside, `0x36575` inside | One byte for each tile of a block |
| Ground | `0x86D8` | One byte for each block |
| Colors | pointers at `0x37876`, 3 bytes per map | 4 palettes with 16 colors, for the palettes 2 to 5 of the console |

The numbers 00 to 2F are maps, 30 to 3F are rooms. See below for the third palette, which changes.

## Maps with their own background

When a picture is imported, the map gets its own tiles, blocks, walls and screens in the expanded storage. Screens which did not change
are still the ones of the game. A map can have 432 tiles, as many as the largest set of the game, because other data is behind them.

A bank of the expanded storage has a small routine and its tables (module 4 in the address table):

| Address in the bank | Content |
| --- | --- |
| 8000 | The routine |
| 8200, 8500, 8800, 8B00 | 3 bytes per map: address of the tiles, blocks, walls and ground. 0 for maps which use the ones of the game |
| 8E00 | 2 bytes per map: the list of its screens in this bank |
| 9000 | The lists: 2 bytes for every screen of the map, like in the table of the game |
| C000 | Own colors, 128 bytes per map |
| E000 | 3 bytes per map: the address of the colors which it had before |

`Hooks` are the places where the game calls the routine. `Original` has the bytes which are there without it. When a patch has changed one
of them, the editor does not install the routine. It is removed again when no map needs it.

This was checked in an emulator: loading maps and rooms, walls and walking, going in and out.

## Tiles and assembly

The page has the same tabs as the other sprites:

* **Tiles:** the whole set of tiles. Each one is shown with the palette which it has most often on this map, and keeps it with an import.
* **Assembly:** which block is at a place, and the tile, the palette and the direction of each of its four parts. A change is for every place with the same block, or only for one.
  Walls and ground stay as they are.
* **Spritesheet:** the whole map as one picture.

All of them give the map its own background, as described above. This was checked in an emulator with a changed tile and a changed block.

## The palette which changes

On outdoor maps, the routine at `06:EBC1` replaces the third palette every 8 frames, which moves the water. It goes through four steps: the palette itself, the
colors at `+C0` behind the start of the palettes, those at `+E0`, and those at `+C0` again. Only the palettes at `0x65100` (Earth) and `0x65200` (Namek) have these.
They have all 16 colors, but only one to three are different. The editor changes the same color in all steps together.

The game always takes the ones of Earth or Namek, so a map with own colors would lose its third palette after a moment. Such a map gets
own steps in module 9 of the address table: 64 bytes for each of the 48 maps, 48 bytes which say who has them, and a routine which is called at `06:EBEA`.
This was checked in an emulator.
