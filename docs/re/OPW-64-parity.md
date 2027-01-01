# OPW-64. Campaign research producer, demon spell dispatch, House Hold contact

This follows [OPW-63](OPW-63-parity.md) on revision `35f603c`.

## Changes and limits

- [Campaign research](OPW-64a-research.md). The bot selects the newest
  eligible idle producer, matching the original's head-insertion list and
  first-match scan. Two queue checks cover a newer Sanctuary taking over
  research. Saved or reinserted actor order still needs original traces.
  No engine patch was required.
- [Demon bot spells](OPW-64b-demonspells.md). No gameplay change. Both
  editions decide attack spells on actor contact before weapon
  preparation, accept the order next update at earliest, and skip
  Warlock IDs 12-14 on this path. The port's aimed-engagement polling is
  the existing row 26 partial coverage; a faithful pre-weapon decision
  point needs an attack-core change. Warlock order production and
  pre-weapon order timing remain unresolved.
- [House Hold contact](OPW-64c-melee-contact.md). Held rectangle armaments
  (Kelpa class) now check building contact on explicit Hold, with
  mobile-only stationary tie ranking. Pursuit continuation outside the
  acquisition radius is documented static evidence; no acquisition or
  pursuit change was made. Other building anchors and the Guard order
  mapping remain open.

## Combined verification

I built the private Release engine with the repository patches. The build
had one existing CS9107 warning in `PwDevilArmament.cs` and zero errors.
YAML validation covered 109 maps with the release content mounted through
`engine/Support`. All 30 English test maps passed with seed 45. Eight
Russian runs passed, each matching the English final tick and sync hash
on seed 45: ai-parity-test 6602/1699410499, bot-medium-test
2950/−1064677397, bot-modules-test 3575/−1757511395, campaign-ai-test
11493/1388362845, combat-test 1876/1744328826, elf-test 1496/339826965,
spells-test 1937/1093181476, unit-ai-test 4360/−446195350.

In the individual lanes the private content mounted 100 maps; the nine
absent entries are the engine-stock Battle and Test maps that only the
full gate covers. These are offline Null checks. They do not establish
desktop or multiplayer behavior. To roll back, revert the three lane
merges and rebuild from the pinned engine.
