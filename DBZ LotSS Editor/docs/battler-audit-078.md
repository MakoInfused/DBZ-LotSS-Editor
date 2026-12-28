# Battler preview audit — 0.78

## Current viewer presentation (2026-09-13)

The tab and preview are named **Poses**, and PNG exports use `_poses.png`.
The 11 shared slot-01 components are omitted; the current viewer does not show
an incomplete-entry banner or a `no standalone pose` notice for them. Earlier
references below to such banners describe a previous implementation. The
regression script checks this omission, 836 renderable slots (847 examined),
all 33 sheets with and without copier headers, and the recovery guard.
Great Ape previews remain components, not a complete animation inventory.


## Repair verification (2026-09-07)

### Slot 01 conclusion: no standalone pose in the affected entries

Further inspection confirms that all 11 affected slot-01 entries reuse layout
00 (Dodoria and both Zarbons) or layout 02 (the other eight), and reference a
shared graphics component rather than a standalone graphics bank. They do not
provide an independent, complete pose 01. This is also true in Japanese 1.1,
not just the English patch. Other characters with actual full slot-01 artwork
are unaffected.

For normal Zarbon, graphics `$15:E0DD` contain 7 tiles, while the reused layout
`$15:C05D` needs tiles 0-24. For transformed Zarbon, `$17:CE8A` contains 6 tiles,
while reused layout `$15:C528` needs tiles 0-24. All 37 normal-Zarbon compressed
blocks cover `$0AD522-$0AFFA9` contiguously: there is no unreferenced compressed
full-frame block between them. Transformed Zarbon has 34 referenced blocks;
the sole internal gap at `$0BD6D6` is a 66-byte compressed block with a 64-byte
decoded size (two tiles), not a complete graphics bank. Candidate renders
retaining each prior graphics bank and uploading slot 01 over its beginning
remain scrambled. The editor now states that these entries have no standalone
pose; it does not pretend a complete frame was reconstructed.

This conclusion concerns standalone table entries, not a claim that these bytes
are never used elsewhere by an animation. The historical correction follows.

The earlier claim that all 847 slots were repaired was too broad. Eleven slot-01
entries were made drawable by borrowing a subset of pose 23's (or pose 19's)
placements. That demonstrated graphics sharing, not a complete pose 01.

IDA inspection of `$85:C029-$85:C07A` confirms that a direct compressed block is
decoded alone; this path does not append the other chunks from pose 23 or fill
the missing body from a prior frame. The editor now omits those misleading
fragments and displays a visible incomplete-entry notice on the affected sheets.
It does not replace slot 01 with pose 23 or claim a recovered full sprite.

Current regression result: 847 entries checked, 836 directly renderable entries
(including aliases), and 11 incomplete shared-block entries explicitly reported.
The whole roster still passes header/headerless rendering and graphics-recovery
guard checks. The intended use of those incomplete entries remains unverified;
they must not be called unused simply because they cannot form standalone poses.

The baseline findings below are retained as history, not the status of the repaired build.

- Corrected placeholder graphics/layout pairings by graphics-pointer identity, including Jeice and Burter 19-22 and fallback slots elsewhere. Genuine aliases retain all slot numbers in their labels.
- Initially displayed 11 shared slot-01 components using placements borrowed from complete frames. This presentation has been removed; see the correction above.
- Bounded shared layout lists by each character's graphics list. Zarbon 28 and Nail 28/29 were three out-of-list reads, not missing poses.
- Recovered Recoome 02 only when the loaded compressed block matches the known English V1.02 overwrite fingerprint. The original Japanese 1.1 block supplies preview graphics; the ROM is not modified.
- The initial 847-slot coverage result included borrowed placements for 11 components and did not prove completeness. All 31 ordinary contact sheets were visually reviewed. All 33 menu entries render identically with and without a copier header.
- Every ordinary slot's decoded graphics matches the local Japanese 1.1 ROM after the targeted repair. Regression checks also confirm that the repair does not activate for original or edited graphics.
- This verifies the table-driven previews, not every game animation state. Nappa 27 remains a close-up with unusual framing; matching original graphics alone does not prove its animated presentation. Great Ape previews remain five head frames plus a separate punch-arm layer, not a complete animation inventory.

Reproduce with `tools/Test-BattlerSprites.ps1 -RomPath <English-ROM> -OriginalRomPath <Japanese-1.1-ROM>` after building Release. No emulator or desktop automation is used.

## Baseline before repairs

Audit of the pre-repair Release build against the English V1.02 ROM. Slot numbers below are **decimal, zero-based**, matching the preview labels. The initial audit did not change the editor or ROM.

## Findings

- Checked all 33 menu entries: 31 ordinary battlers plus the two Great Ape composites.
- Examined 850 ordinary-battler slots using the current placement-list boundaries.
- 54 slots across 21 characters are skipped: 53 fail tile coverage, one has an invalid layout. These are missing **from the preview**, not proof that unique artwork is absent from the ROM.
- 104 slots render identically to earlier slots and are grouped as aliases. Some duplicates repeat a corrupt preview; duplication alone does not certify correctness.
- 692 distinct rendered images remain; several are visibly scrambled. A successful render is not a correctness check.
- 25 of the 31 ordinary battlers have skipped slots and/or a visually identified assembly problem. Piccolo, Frieza III/IV, Bubbles, Yajirobe and Dende had no additional assembly problem identified in this pass.
- The Great Ape entries show five head frames and a separate punch-arm component each. Full animation completeness and animated positioning remain unverified, particularly Vegeta's head/armor relationship.

## All characters

“Skipped” lists slots that the current renderer omits. “Visual finding” lists malformed rendered poses; shared-slot labels may group several listed slots into one image. A dash means no additional issue identified, not proof that all game animation states are covered.

| ID | Character | Slots examined | Distinct images | Skipped | Visual finding |
| --- | --- | ---: | ---: | --- | --- |
| 00 | Goku | 40 | 37 | — | 38 |
| 01 | Piccolo | 30 | 27 | — | — |
| 02 | Raditz | 28 | 22 | 27 | 19–22 |
| 03 | Saibaman | 27 | 21 | — | 19–20 |
| 04 | Gohan | 31 | 28 | — | 22, 29 |
| 05 | Krillin | 31 | 25 | 21, 30 | 19–20, 22 |
| 06 | Tien | 32 | 26 | 20, 31 | 19, 21–22 |
| 07 | Yamcha | 30 | 24 | 20, 29 | 19, 21–22 |
| 08 | Chiaotzu | 32 | 27 | — | 01, 19–22, 30–31 |
| 09 | Nappa | 29 | 23 | 20, 28 | 19, 21–22; 27 needs separate graphics check |
| 0A | Vegeta | 37 | 33 | 22, 35 | — |
| 0B | Appule | 26 | 21 | 01 | 19–22 |
| 0C | Banan | 26 | 21 | 01 | 19–22 |
| 0D | Kui | 28 | 22 | 01, 20, 27 | 19, 21–22 |
| 0E | Dodoria | 29 | 23 | 01, 20, 28 | 19, 21–22 |
| 0F | Zarbon | 29 | 23 | 01, 20, 28 | 19, 21–22 |
| 10 | Zarbon (Transformed) | 29 | 23 | 01, 20, 28 | 19, 21–22 |
| 11 | Nail | 30 | 20 | 01, 19, 20, 21, 27, 28, 29 | — |
| 12 | Guldo | 29 | 22 | 19, 20, 21, 27 | 01 |
| 13 | Recoome | 29 | 21 | 01, 19, 20, 21, 28 | 02 |
| 14 | Burter | 27 | 19 | 01 | — |
| 15 | Jeice | 29 | 21 | 01, 28 | — |
| 16 | Ginyu | 30 | 24 | 19, 20, 21 | 01 |
| 17 | King Kai | 26 | 19 | 01, 19, 20, 21 | — |
| 18 | Frieza (Form 1) | 40 | 35 | 01 | 19–22 |
| 19 | Frieza (Form 2) | 28 | 23 | 01, 27 | — |
| 1A | Frieza (Form 3) | 28 | 25 | — | — |
| 1B | Frieza (Form 4) | 32 | 29 | — | — |
| 1C | Bubbles | 4 | 4 | — | — |
| 1D | Yajirobe | 3 | 3 | — | — |
| 1E | Dende | 1 | 1 | — | — |
| 1F | Great Ape | Component preview | 5 heads + arm | Full animation set not enumerated | Static seam corrected previously; animation completeness unverified |
| 20 | Armored Great Ape | Component preview | 5 heads + arm | Full animation set not enumerated | ROM armor decoded; animated alignment unverified |

## Main issues

- **Recoome:** slots 01, 19–21 and 28 are skipped. Slot 02 is visibly scrambled. Slot 05's native sprite decodes as an intact standing pose. The earlier fix covered only slot 22.
- **Repeated graphics / different layouts:** Raditz, Saibaman, Krillin, Tien, Yamcha, Chiaotzu, Nappa, Appule, Banan, Kui, Dodoria, both Zarbons and Frieza I still have malformed previews around slots 19–22. The current per-character corrections are incomplete.
- **Other visible mismatches:** Goku 38; Gohan 22/29; Chiaotzu 01; Guldo 01; Ginyu 01.
- **Skipped first frames:** Appule, Banan, Kui, Dodoria, both Zarbons, Nail, Recoome, Burter, Jeice, King Kai and Frieza I/II omit slot 01. These need tracing, not automatic removal as duplicates.
- **Shared graphics can be legitimate:** Bubbles uses shared tiles with distinct layouts to form four intact poses. Frieza I slots 29–35 each select a single tile from a seven-tile bank; these may be animation components and are not classified as missing full-body poses without checking their runtime use.
- Nappa 27 is a large close-up with unusual framing; its intended runtime use needs a separate check. It is not counted as a confirmed corrupt pose here.

## Duplicate slot mappings

These are measured pixel-identical results from the current decoder (after its existing layout overrides), not claims that every alias is a correct or independently usable game pose.

| Character | Repeated slot → displayed slot |
| --- | --- |
| Goku | 18 → 17; 22 → 05; 25 → 24 |
| Piccolo | 18 → 17; 22 → 00; 25 → 24 |
| Raditz | 02 → 01; 18 → 17; 20 → 19; 21 → 19; 25 → 24 |
| Saibaman | 02 → 01; 18 → 17; 20 → 19; 21 → 05; 25 → 22; 26 → 05 |
| Gohan | 18 → 17; 25 → 24; 29 → 22 |
| Krillin | 02 → 01; 18 → 17; 20 → 19; 25 → 24 |
| Tien | 02 → 01; 18 → 17; 21 → 19; 25 → 24 |
| Yamcha | 02 → 01; 18 → 17; 21 → 19; 25 → 24 |
| Chiaotzu | 18 → 17; 21 → 20; 25 → 24; 30 → 19; 31 → 19 |
| Nappa | 02 → 01; 18 → 17; 21 → 19; 25 → 24 |
| Vegeta | 18 → 17; 25 → 24 |
| Appule | 18 → 17; 20 → 19; 21 → 19; 25 → 24 |
| Banan | 18 → 17; 20 → 19; 21 → 19; 25 → 24 |
| Kui | 18 → 17; 21 → 19; 25 → 24 |
| Dodoria | 18 → 17; 21 → 19; 25 → 24 |
| Zarbon | 18 → 17; 21 → 19; 25 → 24 |
| Zarbon (Transformed) | 18 → 17; 21 → 19; 25 → 24 |
| Nail | 18 → 17; 22 → 00; 25 → 24 |
| Guldo | 18 → 17; 22 → 05; 25 → 24 |
| Recoome | 18 → 17; 22 → 06; 25 → 24 |
| Burter | 18 → 17; 19 → 05; 20 → 05; 21 → 05; 22 → 05; 25 → 24; 26 → 05 |
| Jeice | 18 → 17; 19 → 05; 20 → 05; 21 → 05; 22 → 05; 25 → 24 |
| Ginyu | 18 → 17; 22 → 05; 25 → 24 |
| King Kai | 18 → 17; 22 → 05; 25 → 24 |
| Frieza (Form 1) | 18 → 17; 20 → 19; 21 → 19; 25 → 24 |
| Frieza (Form 2) | 18 → 17; 22 → 05; 25 → 24 |
| Frieza (Form 3) | 18 → 17; 22 → 05; 25 → 24 |
| Frieza (Form 4) | 18 → 17; 22 → 05; 25 → 24 |
| Bubbles | None |
| Yajirobe | None |
| Dende | None |

## Reused graphics with a different selected layout

Candidates for tracing, **not automatic bugs**. Some are valid articulation or component frames. Already corrected aliases with matching selected layouts do not appear below.

| Character | Slot | Same graphics as | Graphics pointer | Selected layout | Current outcome |
| --- | ---: | ---: | --- | --- | --- |
| Goku | 38 | 05 | $1C:8BBE | $15:8176 | unique |
| Raditz | 19 | 05 | $1D:AC27 | $15:9244 | unique |
| Raditz | 20 | 05 | $1D:AC27 | $15:9244 | duplicate |
| Raditz | 21 | 05 | $1D:AC27 | $15:9244 | duplicate |
| Raditz | 22 | 05 | $1D:AC27 | $15:8F16 | unique |
| Raditz | 27 | 05 | $1D:AC27 | $15:931C | invalid layout |
| Saibaman | 19 | 05 | $07:D7A0 | $15:9514 | unique |
| Saibaman | 20 | 05 | $07:D7A0 | $15:9514 | duplicate |
| Saibaman | 21 | 05 | $07:D7A0 | $15:9552 | duplicate |
| Saibaman | 26 | 05 | $07:D7A0 | $15:9552 | duplicate |
| Gohan | 22 | 05 | $1D:968D | $15:95AF | unique |
| Gohan | 29 | 05 | $1D:968D | $15:95AF | duplicate |
| Krillin | 19 | 05 | $14:9FA7 | $14:86A2 | unique |
| Krillin | 20 | 05 | $14:9FA7 | $14:86A2 | duplicate |
| Krillin | 21 | 05 | $14:9FA7 | $14:86DA | tiles missing for layout |
| Krillin | 22 | 05 | $14:9FA7 | $14:84C1 | unique |
| Krillin | 30 | 05 | $14:9FA7 | $14:86DA | tiles missing for layout |
| Tien | 19 | 05 | $1F:98B3 | $15:9B68 | unique |
| Tien | 20 | 05 | $1F:98B3 | $15:9BB8 | tiles missing for layout |
| Tien | 21 | 05 | $1F:98B3 | $15:9B68 | duplicate |
| Tien | 22 | 05 | $1F:98B3 | $15:98A4 | unique |
| Tien | 31 | 05 | $1F:98B3 | $15:9BB8 | tiles missing for layout |
| Yamcha | 19 | 06 | $0D:8442 | $15:A066 | unique |
| Yamcha | 20 | 06 | $0D:8442 | $15:A0BE | tiles missing for layout |
| Yamcha | 21 | 06 | $0D:8442 | $15:A066 | duplicate |
| Yamcha | 22 | 06 | $0D:8442 | $15:9D56 | unique |
| Yamcha | 29 | 06 | $0D:8442 | $15:A0BE | tiles missing for layout |
| Chiaotzu | 02 | 01 | $1D:C9AF | $15:A284 | unique |
| Chiaotzu | 19 | 05 | $1D:C865 | $15:A39B | unique |
| Chiaotzu | 20 | 05 | $1D:C865 | $15:A363 | unique |
| Chiaotzu | 21 | 05 | $1D:C865 | $15:A363 | duplicate |
| Chiaotzu | 22 | 05 | $1D:C865 | $15:A22A | unique |
| Chiaotzu | 30 | 05 | $1D:C865 | $15:A39B | duplicate |
| Chiaotzu | 31 | 05 | $1D:C865 | $15:A39B | duplicate |
| Nappa | 19 | 05 | $1D:D77E | $15:A83B | unique |
| Nappa | 20 | 05 | $1D:D77E | $15:A8AB | tiles missing for layout |
| Nappa | 21 | 05 | $1D:D77E | $15:A83B | duplicate |
| Nappa | 22 | 05 | $1D:D77E | $15:A49B | unique |
| Nappa | 28 | 05 | $1D:D77E | $15:A8AB | tiles missing for layout |
| Vegeta | 22 | 05 | $1E:CE6E | $15:A9E8 | tiles missing for layout |
| Vegeta | 35 | 05 | $1E:CE6E | $15:A9E8 | tiles missing for layout |
| Appule | 02 | 01 | $1B:BB99 | $15:B09B | unique |
| Appule | 19 | 00 | $1B:BB93 | $15:B2A4 | unique |
| Appule | 20 | 00 | $1B:BB93 | $15:B2A4 | duplicate |
| Appule | 21 | 00 | $1B:BB93 | $15:B2A4 | duplicate |
| Appule | 22 | 00 | $1B:BB93 | $15:AFFD | unique |
| Banan | 02 | 01 | $1B:8B76 | $15:B3E0 | unique |
| Banan | 19 | 05 | $1B:88DC | $15:B61E | unique |
| Banan | 20 | 05 | $1B:88DC | $15:B61E | duplicate |
| Banan | 21 | 05 | $1B:88DC | $15:B61E | duplicate |
| Banan | 22 | 05 | $1B:88DC | $15:B32C | unique |
| Kui | 02 | 01 | $1B:A558 | $15:B77F | unique |
| Kui | 19 | 00 | $1B:A552 | $15:B967 | unique |
| Kui | 20 | 00 | $1B:A552 | $15:B9B1 | tiles missing for layout |
| Kui | 21 | 00 | $1B:A552 | $15:B967 | duplicate |
| Kui | 22 | 00 | $1B:A552 | $15:B6E5 | unique |
| Kui | 27 | 00 | $1B:A552 | $15:B9B1 | tiles missing for layout |
| Dodoria | 19 | 05 | $14:B743 | $15:BDBB | unique |
| Dodoria | 20 | 05 | $14:B743 | $15:BE21 | tiles missing for layout |
| Dodoria | 21 | 05 | $14:B743 | $15:BDBB | duplicate |
| Dodoria | 22 | 05 | $14:B743 | $15:BA43 | unique |
| Dodoria | 28 | 05 | $14:B743 | $15:BE21 | tiles missing for layout |
| Zarbon | 19 | 05 | $15:D494 | $15:C2A8 | unique |
| Zarbon | 20 | 05 | $15:D494 | $15:C306 | tiles missing for layout |
| Zarbon | 21 | 05 | $15:D494 | $15:C2A8 | duplicate |
| Zarbon | 22 | 05 | $15:D494 | $15:BF64 | unique |
| Zarbon (Transformed) | 19 | 05 | $17:C179 | $15:C7A3 | unique |
| Zarbon (Transformed) | 20 | 05 | $17:C179 | $15:C80F | tiles missing for layout |
| Zarbon (Transformed) | 21 | 05 | $17:C179 | $15:C7A3 | duplicate |
| Zarbon (Transformed) | 22 | 05 | $17:C179 | $15:C423 | unique |
| Zarbon (Transformed) | 28 | 05 | $17:C179 | $15:C80F | tiles missing for layout |
| Nail | 02 | 01 | $1C:F62F | $15:89DA | unique |
| Nail | 19 | 00 | $1C:F629 | $15:8CDB | tiles missing for layout |
| Nail | 20 | 00 | $1C:F629 | $15:8CAE | tiles missing for layout |
| Nail | 21 | 00 | $1C:F629 | $15:8C7F | tiles missing for layout |
| Nail | 27 | 00 | $1C:F629 | $15:8EA9 | tiles missing for layout |
| Guldo | 19 | 05 | $1B:E691 | $15:CBAF | tiles missing for layout |
| Guldo | 20 | 05 | $1B:E691 | $15:CBAF | tiles missing for layout |
| Guldo | 21 | 05 | $1B:E691 | $15:CBAF | tiles missing for layout |
| Guldo | 27 | 05 | $1B:E691 | $15:CC2A | tiles missing for layout |
| Recoome | 19 | 06 | $10:9CF7 | $15:D1AC | tiles missing for layout |
| Recoome | 20 | 06 | $10:9CF7 | $15:D1AC | tiles missing for layout |
| Recoome | 21 | 06 | $10:9CF7 | $15:D1AC | tiles missing for layout |
| Recoome | 28 | 06 | $10:9CF7 | $15:D336 | tiles missing for layout |
| Jeice | 28 | 05 | $1B:C52B | $1F:8AA4 | tiles missing for layout |
| Ginyu | 19 | 05 | $10:CCA6 | $1F:8E8B | tiles missing for layout |
| Ginyu | 20 | 05 | $10:CCA6 | $1F:8E8B | tiles missing for layout |
| Ginyu | 21 | 05 | $10:CCA6 | $1F:8E8B | tiles missing for layout |
| King Kai | 19 | 05 | $17:ED69 | $14:8415 | tiles missing for layout |
| King Kai | 20 | 05 | $17:ED69 | $14:8415 | tiles missing for layout |
| King Kai | 21 | 05 | $17:ED69 | $14:8415 | tiles missing for layout |
| Frieza (Form 1) | 19 | 05 | $1F:B666 | $14:8AC3 | unique |
| Frieza (Form 1) | 20 | 05 | $1F:B666 | $14:8AC3 | duplicate |
| Frieza (Form 1) | 21 | 05 | $1F:B666 | $14:8AC3 | duplicate |
| Frieza (Form 1) | 22 | 05 | $1F:B666 | $14:880C | unique |
| Frieza (Form 1) | 30 | 29 | $1F:C686 | $14:8810 | unique |
| Frieza (Form 1) | 31 | 29 | $1F:C686 | $14:8814 | unique |
| Frieza (Form 1) | 32 | 29 | $1F:C686 | $14:8818 | unique |
| Frieza (Form 1) | 33 | 29 | $1F:C686 | $14:881C | unique |
| Frieza (Form 1) | 34 | 29 | $1F:C686 | $14:8820 | unique |
| Frieza (Form 1) | 35 | 29 | $1F:C686 | $14:8824 | unique |
| Frieza (Form 2) | 27 | 05 | $1F:D951 | $14:9278 | tiles missing for layout |
| Bubbles | 02 | 00 | $1F:90C2 | $15:D38A | unique |
| Bubbles | 03 | 01 | $1F:91C3 | $15:D3BA | unique |

## Evidence and limits

All ordinary contact sheets were rendered and visually inspected. Native sprites were additionally checked for Recoome 02/05, Dende 00, and the Frieza I single-tile examples. Pointer equality, selected placement addresses, tile coverage and rendered-image signatures were examined per slot. The last two menu entries were reviewed against the existing composite implementation and the supplied screenshots; they do not enumerate complete game animations.

No emulator was launched or controlled. No fixes were applied during this audit. The findings show why the earlier “all 33 render” check was insufficient: it only established that each character produced some output.
