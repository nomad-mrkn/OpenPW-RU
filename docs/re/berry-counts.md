# Berry stocks and hover counts

The original English game shows `Berry 1500` when the cursor pauses over either
cell of the bush at `(60,82)` in the first Primitive campaign mission (P01). An
isolated copy of the game produced the same text over the lead cell `(60,82)`
and the continuation `(61,82)`. A separate observation in the same mission
recorded 12-berry debits from northern bushes.

The original reads the unsigned amount from bits 12–27 of the lead `MAP3` word.
Bits 8–10 identify a bush (kind 1), bit 11 identifies its continuation, and
bits 2–3 select the artwork. The 48 campaign scenarios and 17 skirmish maps in
the inspected installation contain 3,261 bush lead cells with stocks of 219
through 60,000. P01 has two bushes of the same art variant with different
stocks, which rules out a fixed stock per variant. The skirmish map
`(4) Dino Legend.jw2` has 144 bushes with 4,000 berries and two with 3,000.

| P01 lead cell | Variant | MAP3 word | Starting stock |
| --- | ---: | --- | ---: |
| (60,82) | 0 | `005dc100` | 1,500 |
| (77,95) | 0 | `00dac100` | 3,500 |
| (25,1) | 3 | `0138810c` | 5,000 |

The installer uses the same decoder for campaign and skirmish and writes
`PwBerryAmount` on each imported bush. Reconvert installed maps to pick up their
source values. Maps authored without that initializer use the rule's 4,000
default. OpenPW shows `Berries: 1500` on the existing world tooltip beneath the
bush name. The number tracks live stock while the bush is visible. The
original reads its visibility snapshot, and OpenPW hides the precise count
in explored fog. OpenPW regrowth uses each bush's starting stock as its cap.

## Reproduce the reference check

Read P01's `MAP3` member from ordinal 14 (zero-based) of `Jw2_06.trc` as a
row-major array of 256 × 256 little-endian 32-bit words. At index `256*y + x`,
retain words satisfying `(word & 0xf00) == 0x100` and decode
`(word >> 12) & 0xffff`. The table gives three cells to cross-check. Source
SHA-256 digests are recorded below.

| Reference | SHA-256 |
| --- | --- |
| `Jw2_06.trc` | `57697f389d99953c30e3f431b72d94cc0f4e7fae0921f5d1e2c62218127e06b3` |
| P01 `MAP3` | `d99c60bd082d7b366b366fe51f2f4ab09c0fad4621394e8de04fa2344ad7ab14` |
| `(4) Dino Legend.jw2` | `1228f91c171009bf64a06149febc4768ba69d7d379b9bc2cf061ad245569380c` |
| Dino Legend `MAP3` | `2cb05d21ab0b7c89e17b65b61321675405384191eedfe527c7048438269ce035` |
| `Pw.exe` | `11d6729432c10e7b3b9a286de383023c8796a3ef64902bf0b0464ca47f6639f5` |

In that executable, the tooltip path at `0x46e98d` reads player-facing
`MAP3` at `0xb96fdc`, resolves a continuation to its lead at `0x46e9bf`,
and passes the formatted text in ESI at `0x46e9ed`. The visibility update at
`0x4679de` copies live words from `0xc56fdc`. Log that live buffer around
`0x45bb14` to observe stock debits.

Run `python run_tests.py --no-check --only berry-count-test --jobs 1` with
converted assets installed. The authored test checks the three P01 stocks,
the rule fallback, the stock cap, and the tooltip text before and after a
BuildMan gathers 12 berries.
