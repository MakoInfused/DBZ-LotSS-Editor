# 0.78 battler preview corrections

## Current viewer presentation (2026-09-13)

The tab and preview are named **Poses**, and PNG exports use `_poses.png`.
The 11 shared slot-01 components are omitted; the current viewer does not show
an incomplete-entry banner or a `no standalone pose` notice for them. Earlier
references below to such banners describe a previous implementation. The
regression script checks this omission, 836 renderable slots (847 examined),
all 33 sheets with and without copier headers, and the recovery guard.
Great Ape previews remain components, not a complete animation inventory.


Verified against the English V1.02 ROM using IDA and direct ROM decoding. Addresses
below are SNES addresses unless marked PC; PC offsets exclude the 512-byte copier
header. No emulator automation is involved.

## Frieza form III

Group $1A at $15:80FC points to graphics list $1C:8AF2 and placement list
$14:9278. The placement streams begin at $14:92B0: 28 slots, not a fixed 32.
The next graphics list begins at $1C:8B46, also confirming 28 three-byte entries.

- Graphics slots 05 and 22 both reference $0D:A347. Placement slot 22 references
  the slot-00 layout, so the existing slot-05 placement correction is necessary.
- Slot 23 references $0D:A405 and placement $14:9849; it is distinct.
- Slots 17/18 and 24/25 also share their graphics and placement pointers.

The sheet now shows 25 unique images, retaining all 28 original slot numbers in
the labels. This groups aliases; it does not manufacture additional poses or edit
ROM data. Placement-list bounds also prevent reading stream bytes as pointers,
and permit lists longer than 32 slots.

## Jeice and Burter fallback slots

Jeice's graphics list $1C:8924 repeats slot 05's $1B:C52B pointer in slots
19-22. Slots 19-21 nevertheless use placement $1F:8994 (slot 23's layout),
and 22 uses slot 00's layout. Burter's list $1C:89D5 repeats slot 05's
$14:DF22 pointer in 19-22 and 26, paired with unrelated layouts. Burter 26
even points at $1F:8639, the start of Jeice's placement-pointer list.

Those slots now use the placement belonging to their referenced slot-05
graphics. They remain visible as aliases; distinct slot 23 images are retained.
The decoder is not substituting slot-23 graphics or inventing damage poses.

## Great Ape and Vegeta Great Ape

The former static body mask and hand-drawn armor overlay were not ROM decoding
and have been removed. The old fallback also incorrectly combined scenery maps
with head graphics; it is no longer used.

$05:FDB9 selects graphics actions $91-$94 and palettes $08:ED80/$08:EDC0.
$05:E089 resolves an action through the byte table $1D:92B2 and graphics-pointer
table $05:E0B1. $05:FE0D selects the background map from $17:BC85.

| Component | Action | Graphics | Map | Palette |
| --- | --- | --- | --- | --- |
| Armored torso | $91 | $0E:867E | $17:BC8D | $08:ED80 |
| Armored extended arm | $92 | $0E:8A1C | $17:BE07 | $08:ED80 |
| Unarmored torso | $93 | $0E:8C93 | $17:BF11 | $08:EDC0 |
| Unarmored extended arm | $94 | $0E:8EED | $17:C04F | $08:EDC0 |

These are **2bpp** background tiles with eight four-color subpalettes. Each
16-byte tile stores two eight-byte planes before interleaving. Maps are ordinary
32-column tilemaps, not Mode 7. The decoder at $05:EAA4 reads a destination byte
offset, then tile words; $FFFE starts another run and $FFFF ends the map. Tile
words contain the tile index, palette, priority and horizontal/vertical flips.

The OBJ heads remain 4bpp: $0F:D730 and $0F:DEED, palette $17:C159. Profiles
$28-$2C come from $17:BA09 as selected by $1D:878A. $05:FEAF supplies the stored
orientation's anchor ($74, $40). The preview uses this shared coordinate system
instead of mirroring only the head.

The torso must be composited over the head at the shoulder seam. All 159 armored
torso tile entries and all 135 unarmored torso tile entries have BG priority bit
$2000 set. $05:FEAF emits the head with attribute priority bits $00 (its OR $0C
selects a palette, not OBJ priority). Drawing the head last incorrectly covers
the shoulder with the lower head, especially in head frame 4. The preview now
draws these high-priority torso tiles after the head, preserving transparency.

The viewer shows five head frames on the decoded torso, plus the separately
positioned punch-arm layer. This is a component preview, **not an enumeration of
all battle animation timing, offsets, or combinations**. Five head frames do not
establish that the complete animation has only five poses.

## Verification

### Full-roster repair pass (2026-09-07)

Placeholder slots with the same graphics pointer as canonical slot 00, 05 or 06
now use that canonical placement list. Slot 01 aliases slot 02 when their actual
graphics pointers match. This replaces character-specific fallback exceptions.
The special Bubbles/Yajirobe/Dende groups are excluded from ordinary tail-slot
fallback handling because their sharing is meaningful.

Eleven other slot-01 entries are compressed components shared by a complete
frame's graphics chain. Initially the viewer borrowed that frame's placement
records and displayed the component as `part 01`. This was not a reconstruction
of slot 01 and has been removed. Identification of the shared block is diagnostic
only; those slots are explicitly reported as incomplete in a contact-sheet banner.
IDA `$85:C029-$85:C07A` reads a direct block alone ($85:C054 calls $85:96F3);
only the negative-first-word path iterates a chain. No code on that direct path
adds the other blocks from pose 23. The intended use of the incomplete entries
is not established, and the viewer does not fabricate or substitute a full pose.
Graphics-list boundaries also cap shared placement-list lengths,
preventing Zarbon and Nail from reading the following character's graphics.

Recoome slot 02 has executable patch code inside its compressed graphics in the
English V1.02 ROM (PC $081FD7, 595-byte block). The renderer carries the original
Japanese 1.1 compressed block and substitutes it for preview decoding only when
the loaded block's SHA-256 matches `RecoomeDamagedBlockSha256`. Original and edited
blocks do not trigger this recovery; no ROM bytes are written.

`tools/Test-BattlerSprites.ps1` checks all 847 in-list ordinary slots for graphics
decoding, checks valid placement and tile coverage for 836 directly renderable
slots, and checks that 11 incomplete shared-block entries are explicitly reported;
compares all 33 contact sheets across copier-header variants; and tests the
recovery fingerprint guard. Supplying the original ROM additionally checks every
slot's decoded graphics against it. These checks pass for the local English V1.02
and Japanese 1.1 ROMs. All ordinary contact sheets were visually reviewed.

- Release configuration builds as version 0.78.0.
- All 33 battlers render; ordinary battlers use the runtime renderer rather than
  silently falling back to raw tile sheets.
- Frieza III and both ape sheets are pixel-identical between headered and
  headerless versions of the ROM.
- The three affected sheets were visually inspected after decoding.
