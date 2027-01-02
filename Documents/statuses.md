# Statuses in battle

What is behind the small icons, for the page Database: Status. Addresses are offsets in the file without the 512 byte header, or SNES addresses when they have
a colon. `Statuses.json` has everything the page uses.

A battler has 32 bytes. Allies start at `$0B00`, enemies at `$0E00`. `$0C36` and `$0C37` only exist for Goku. The menus draw the icons with the routine at `01:C067`. Each
icon there is a number with 2 bytes: 10 bits for the tile in the graphics of the menus, then 3 bits for the colors (8 groups of 4, from 0x045D44 on).

| Status | Where it is | Icon | More |
| --- | --- | --- | --- |
| Stunned | `$0B19`, `$0E19`: bit 7, turns in the lower bits | 0x00C074 | Skills with the effect *Stun*, Grandpa Gohan |
| Battle power raised | `$0B00`: bit 5 | 0x00C085 | *More battle power*, Kaio, Guru |
| Spirit Bomb | `$0C37`: bit 7, bit 6 when it is thrown, charges in the lower 4 bits | 0x00C091 | Ready with 5 charges: 0x00B1C7, 0x0188E2, 0x018D3E and 0x02AB36, each with 80 added |
| Kaioken | `$0C36`: bit 7 | 0x00C09D | 10 KI more for everything: 0x029CE9 (use) and 0x009EDD (check) |
| Turn chosen | `$0B18`: bit 7 | 0x00C0A9 | |
| Attacks all enemies | `$0B18`: bit 3 | 0x00C0BC | The favorite card, or Launch |

The page shows a preview of the icon. The tile and the palette can be chosen, and the picture itself is changed under Sprites: System. The game always takes the icons from the graphics of the menus, so these cannot be
chosen.

The effects of the skills and the commands of the items are described in `scripts.md`.
