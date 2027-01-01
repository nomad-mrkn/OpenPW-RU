# OPW-67t: fallout from the ScanRadius parity (67q)

Lane `opw67t-scanfix`, branch `opw67t-scanfix` off `491d0d5`. Fixes two deterministic EN
seed-45 failures introduced by `d20d68f` (67q), which raised `AutoTarget.ScanRadius` in
`mods/pw/rules/defaults.yaml` from 6 to 8 cells and added faction overrides from the CHR
records (in particular `elf-blueelf: 9`, `mods/pw/rules/elf/units.yaml:361`).

## Failures

1. `bot-modules-test` — "BotSpell: the BlueElf casts Drop stone on the Powermen" (W3575).
2. `elf-test` — "Resurrect raises the fallen RedElf" (W1496/938446761).

## Root causes

### bot-modules-test: missing Drop stone in the spell bot's attack dispatch

With ScanRadius 9 the BlueElf now auto-targets the Powermen 7 cells away on its own, walks up
and kills all four by ~tick 250 — before the bot's EngageDelay expires. DIAG logging (since
removed) showed its mana never dropped, so the test's `Mana < MaxMana` wait timed out.

The original AI does not leave this to the encounter timer. In `Pw.exe` the attack dispatcher
at `0x479a2a..0x479ecc` runs a readiness chain (`call 0x46c3a5`) for spell IDs 1, 2, 6, 9,
0xa, 0xb, 0xf and 0, and for **ID 6 (Drop stone) branches at `0x479c2a`: it casts spell 6 on
the coordinates of the unit's current opponent `[esi+0x7fef70]` unconditionally after
readiness** — the same shape as ID 1. Stone curse (0xb → `0x479d0f`) and Rise death (0xf →
`0x479e9b`) are likewise cast on/by the current opponent outside the encounter/recast timers.
OpenPW's `PwSpellBotModule` implemented the Stone curse / Rise death branches (67r) but not
Drop stone, so with the BlueElf now actually reaching melee the test exposed the gap.

Fix (code): `OpenRA.Mods.Pw/Traits/BotModules/PwSpellBotModule.cs`
- `AttackSpell` now also matches `drop-stone`, exempting it from EngageDelay/CastDelay, like
  the original dispatcher.
- `Choose` gains the branch: `drop-stone` targets `Target.FromPos(enemy.CenterPosition)` of
  the caster's current melee opponent (`IMeleeEngagement.Engaged`), per `0x479c2a`.
- Descriptions of `CastDelay`/`EngageDelay` mention Drop stone.

The early "don't cast the moment they meet the enemy" check at tick 120 now covers only the
RedElf: its aimed Thunder bolt is a normal aimed spell under EngageDelay, while the BlueElf's
Drop stone is an attack-dispatcher spell and falls on its opponent without the delay — that is
the original behaviour, asserted by the VA evidence below. The check text in
`mods/pw/maps/bot-modules-test/test.lua` was narrowed accordingly (test-side adjustment, not
an assertion loosened to hide a regression: the Drop stone cast is still required by the next
wait).

### elf-test: the fallen RedElf walks off its grave before dying

`Resurrect` creates the fallen RedElf at (20,27), kills it two ticks later and expects the
risen unit exactly at (20,27). With ScanRadius 8 the fallen (default radius, no override)
auto-targets within its first two ticks and shifts to (19,28) before `Kill`, so the risen unit
appears at (19,28) and the location wait fails. DIAG logging showed `fallen before kill
@19,28`, and with risen `hp=65 = MaxHealth/2` the resurrect mechanics itself was correct.

Control experiment: temporarily reverting the default ScanRadius to 6 (and the BlueElf
override to 6) in the worktree puts the fallen back at `20,27` before the kill — the movement
is caused by the 67q radius change, i.e. by the original CHR-parity scanning, not by a
Resurrect/PwGraveyard bug (grave keeps the body's cell; `RaiseDead` raises at `grave.Cell`).

Fix (test): `fallen.Stance = "HoldFire"` right after creation in
`mods/pw/maps/elf-test/test.lua`, as every other unit in this scenario already does. The
section tests Resurrect, not auto-target acquisition; fixing the stance keeps the body on its
cell so the location assertion still checks that the risen unit comes back where it fell.

## VA evidence (EN == RU byte equality)

EN `D:/PW/game-src/Pw.exe` (sha256 `11d67294…`, 8183846 bytes) vs RU
`D:/PW/primitive-wars-goal/.runtime/audit4-full-20261226/runtime/RU/Pw.exe`
(sha256 `15c94cd5…`, 8183846 bytes), image base 0x400000, ranges compared byte-for-byte:

| VA range | Size | Content | Result |
|---|---|---|---|
| `0x479a2a..0x479ecc` | 1186 B | attack dispatcher (incl. Drop stone branch `0x479c2a`) | EQUAL |
| `0x46c3a5..0x46c450` | 171 B | spell readiness chain | EQUAL |
| `0x459510..0x4595a5` | 149 B | victim search helper | EQUAL |
| `0x6773e4..0x677484` | 160 B | CHR per-slot scan table (slot 20 = BlueElf = 9 cells) | EQUAL |

The BlueElf's ScanRadius 9 override is therefore correct parity, and its auto-targeting of the
Powermen is original behaviour — the bot must cast Drop stone in that fight, which is what the
code fix restores.

## Checks (seed 45, `bash .runtime/OPW-67t-run-map.sh <en|ru> <map>`)

| Map | Locale | Result | World tick | Sync hash |
|---|---|---|---|---|
| bot-modules-test | EN | PASS | 3575 | −1859637758 |
| bot-modules-test | RU | PASS | 3575 | −1859637758 |
| elf-test | EN | PASS | 1496 | 1120665850 |
| elf-test | RU | PASS | 1496 | 1120665850 |
| combat-test (collateral) | EN | PASS | 2335 | 650101007 |
| combat-test (collateral) | RU | PASS | 2335 | 650101007 |
| unit-ai-test (collateral) | EN | PASS | 4375 | −793006164 |
| unit-ai-test (collateral) | RU | PASS | 4375 | −793006164 |

EN and RU are tick- and hash-identical on all four maps; the two collateral suites keep their
pre-67t baselines exactly (combat 2335/650101007, unit-ai 4375/−793006164).

## Rollback

Single commit on `opw67t-scanfix`; revert it or drop the branch. The YAML ScanRadius values
from 67q are untouched (they are the CHR-parity values). All temporary DIAG logging in the two
test scripts was removed before committing; `git diff` contains only the fixes above.
