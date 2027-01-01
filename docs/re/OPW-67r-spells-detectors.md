# OPW-67r. Spell keys, detector demand and Demon spell orders

The Devil can order Rise death while wounded. This corrects the reversed
comparison in [OPW-64b](OPW-64b-demonspells.md). No hotkey, detector,
spell cost, cooldown or player order changed.

## Evidence

Inputs were OPW-66 analysis-66p-spells-detectors.md, the EN x86 Pw.exe
(REA SHA-256 11d6729432c10e7b3b9a286de383023c8796a3ef64902bf0b0464ca47f6639f5)
and both extracted Jw2_11 archives. VAs below use image base 0x400000.
OPW-66 reports EN/RU byte equality for the cited dispatch, producer,
type flags, detector code and tables. I independently checked the EN
instructions with Capstone and the hotkey bytes in both archives.

### Row 10. Closed for the 16 implemented keyed spells

Jw2_11 +0x158 has 17 nonzero bytes in each edition. In slot order
0–15 these are F B S E T J D V F O R S U X Q R. Slot 18 is C.
The 15 PwSpell declarations checked by spells-test and the Chief's
ContextKey("F") match. Slot 7 Vanishing has art only. Leave V unbound
until the spell exists.

CommandPanelLogic.ShowSpell clears Guard's default alternate D when
Drop stone unlocks, including when mana runs out. It preserves an
explicit alternate rebind. Trace the original with a Blue Elf before
and after unlocking, then with insufficient mana and a rebound Guard.
The record bytes alone cannot settle contextual precedence.

### Row 25. Positive counts only

At 0x41e927 in 0x41e670..0x41f5a6 the selected opponent's live count
at 0x54aee4 (entry 50, stride 0x2a8) must be positive. Add
`(count >> 2) + 1` to wanted counts at 0xebaeb0. Table 0x5477e4 selects
Revolver 5, Pixie 22, TwinRhamphos 38 or DeathEye 51. Both bot levels
configure demon-mudman. PwDetectorBotModule.Wanted returns zero without
an opponent or MudMen and otherwise uses equivalent integer division.
bot-medium-test exercises four and ten MudMen.

0x418f40 picks the nearest enemy base into 0xebc3f0, skipping state
0x14 at 0xec5b50. OpenPW delegates to PwAssaultBotModule.Opponent.
Whether that state means defeat, multiplayer distance ties and the
cadence of the alternate writer at 0x41cbf1 require traces.

### Row 26. Demon attack dispatch

0x45796d calls 0x479a2a..0x479ecc. All ten calls to 0x418720 are
inside this dispatch. The first ready branch wins. Kelpa (mask 0x0800)
already targets its current opponent at 0x479d0f. Devil (0x8000)
loads max HP at 0x479e9b, compares current HP against it at 0x479ea1
and skips on unsigned above at 0x479ea7. Equality and wounds both
reach the order for 15 at 0x479ebe. OpenPW retains its attack and
IsReady checks, including HP strictly above cost, and its self-centered
summon. The passed coordinates do not prove the original summon center.

Warlock (0x7000) has no live producer here. Neither 12 nor 13 occurs,
and both tails pushing Quake 14 (0x479d4a and 0x479df4) are unreachable.
Both AI spell lists already exclude all three. Trace type 55 at +0x84
for other producers. Only the shared +0xf4 decrement is known. Effective
cooldown, exact 0x46c3a5 readiness gates and range/status flags need
runtime evidence.

The note's non-Demon names conflict with the actual Jw2_11 slots.
These are the numeric branches and the independently read archive names.

| ID | Dispatch observation from OPW-66 | Archive slot |
| --- | --- | --- |
| 1 | Engagement target | Thunder bolt |
| 2 | Wounded enemy scan in range | Shield |
| 6 | Self | Drop stone |
| 9 | Returns without casting | Meteo |
| 10 | Building scan | Resurrect |
| 0 | Target with type flag 0x10 | Fall out |

Teleport, Vanishing and Fake occupy 4, 7 and 8. The labels in the
note cannot justify redirecting those spells or changing Elf heuristics
and the separate Chief ability module. Trace order IDs and executed
effects before assigning those branches to named abilities.

## Verification

Private engine copy, release Standard content mounted at engine/Support/Content,
Null platform, UI locales en and ru. From the repository root with the
SDK and Python on PATH, run the following in Git Bash.

```bash
set -euo pipefail
rtk dotnet build -c Debug --nologo -p:TargetPlatform=win-x64
ENGINE_DIR=.. MOD_SEARCH_PATHS=./mods,./engine/mods rtk engine/bin/OpenRA.Utility.exe pw --check-yaml
for lang in en ru; do
    OPENPW_UI_LOCALE=$lang rtk python engine/tools/run_tests.py --mod-dir . --only spells-test,demon-test,bot-medium-test,bot-modules-test --seed 45 --jobs 2 --results .runtime/67r/$lang
done
```

Build output was `ok dotnet build: 4 projects, 0 errors, 291 warnings (00:00:43.60)`.
YAML exited 0 with 109 map entries. Both locales passed 4/4 with identical results.

| Map | Final tick | Sync hash |
| --- | ---: | ---: |
| spells-test | 1937 | -307580369 |
| demon-test | 920 | 1606535189 |
| bot-medium-test | 2957 | 1782948913 |
| bot-modules-test | 3575 | 1067535182 |

The tests cover cost equality, a wounded manual cast, full and wounded
bot casts and detector production. To roll back, revert this lane's
commit and rebuild.
