# Text (`JW2_14.TRC`, `JW2_16.TRC`, `JW2_17.TRC`)

Plain text, CRLF line endings, Korean in CP949.

## Strings: `JW2_17`

`Mm_eng.txt`, `Mm_kor.txt`, `Mm_frc.txt`, `Mm_ger.txt`, `Mm_ity.txt` and `Mm_spn.txt` hold one message per line:
the network, lobby, patcher and serial-number messages, with `printf` placeholders (`Connecting to %s`). The six
masked entries are copies of these files plus a Korean-commented master ("다국어 번역 데이터", multilingual
translation data); they hide nothing else. Unit, building and spell names come from the `.chr`, `.wpn` and
`.maz` records instead.

## AI scripts: `JW2_14` and `JW2_16`

`Ai_00.txt` is the skirmish AI. `JW2_16` holds 384 campaign scripts named `<race><scenario>_<player>.txt` (48
scenarios × 8 players; `UNUSED_SCRIPT` for empty slots). Script language:

- `;` starts a comment; `:LABEL` marks a block; `END` ends it.
- `GO_IF_UNDER_RELCNT <label> <n>` and `GO_IF_OVER_ATTCNT <label> <n>` jump on counters.
- Settings, each with numeric arguments (percentages, counts, intervals; what each does is in the table below):
  - economy: `SET_NO_BUILDER_BERY`, `SET_NEW_BASE_BERY`, `SET_NO_SUPPLY_BY_UNIT`;
  - production: `SET_UNIT_MAKE`, `PRIORITY_UNITMAKE`, `SET_NO_BASE_UNIT`, `SET_NO_MIDDLE_UNIT`,
    `SET_NO_HIGH_UNIT`, `ADD_UNIT_BY_ENEMY`, `SET_UNIT_BY_ENEMY`;
  - attacks: `SET_ATTACK_COUNTER`, `SET_ATTACK_INTERVAL`, `SET_ATTACK_MOVE`, `SET_ATTACK_UNIT`,
    `SET_ATTACK_UNIT_PS`, `SET_ATTACK_WINABLE`, `ADD_ATTACK_WINABLE`, `SET_ATTACK_BY_ENEMY`,
    `ADD_ATTACK_BY_ENEMY`, `SET_ATTACK_BACK`;
  - defence and other: `SET_DEFENSE_TOWER`, `SET_DEFENSE_POS`, `SET_UPGRADE`, `SET_UPGRADE_BERY`,
    `SET_UPGRADE_EXP`, `SET_HUNT`, `ON_EXCEPT_TRIGGER_TEAM`.

### How `Pw.exe` runs them (D)

`FUN_0041bac0` parses a script line against the command table at `0x5477f8` (102 entries of name and argument
kind; `SET_x`, `ADD_x <n> <max>` and `SUB_x <n> <min>` for most settings) into commands that `FUN_00419840` runs,
one `case` per command number. Each setting is a per-player variable; `FUN_00419410` gives the defaults.
`ADD_`/`SUB_` change a setting once per attack launched (they check the attack count changed since).

| Command | Variable | Default | What reads it |
|---|---|---|---|
| `SET_UNIT_MAKE <type> <n>` | wanted count of a type (`0xeb9970`) | 0 | the production manager (`FUN_0041e670`) trains up to it |
| `SET_NO_BASE_UNIT`, `_MIDDLE_`, `_HIGH_ <n>` | the wanted count of every unit of that tier of its race (tables `0x5476f4`, `0x547734`, `0x547794`) | 0 | the same |
| `SET_NO_BUILDER_BERY <p>` | workers wanted: p % of a figure from its bushes, at most 15 | 0 | the same |
| `SET_NO_SUPPLY_BY_UNIT <p>` | houses: p % of the population used, capped at 160 | 125 | the same |
| `SET_NEW_BASE_BERY <n>` | when to build a new main building | 10 | |
| `SET_ATTACK_COUNTER <n>` | attack once n army units are home (`0xebc510`) | 0 = off | `FUN_0041c470` |
| `SET_ATTACK_INTERVAL <n>` | also attack every n × 22 ticks (`0xebc4f0`) | 0 = off | `FUN_0041c470` |
| `SET_ATTACK_WINABLE <p>` | also attack when its army's strength is p % of the enemy's whole army (`0xebc530`) | 120 | `FUN_0041c470` |
| `SET_ATTACK_BACK <p>` | also attack when its army is p % of the enemy units near the enemy's base (`0xebc570`) | 120 | `FUN_0041c470` |
| `SET_UNIT_BY_ENEMY <p>`, `ADD_UNIT_BY_ENEMY <n> <max>` | train counters of the enemy's units, and attack once it has them (`0xeb9870`; below) | 0 | `FUN_0041e670`, `FUN_0041c470` |
| `SET_ATTACK_BY_ENEMY <p>`, `ADD_ATTACK_BY_ENEMY` | nothing: they set `0xebc550`, which no code reads (only the script runner and the defaults touch it) | 0 | |
| `SET_ATTACK_UNIT <n>`, `SET_ATTACK_UNIT_PS <p>` | an attack takes the larger of n units and p % of the army home (`0xebc590`, `0xebc5b0`) | all, 100 % | `FUN_00421b00` |
| `SET_ATTACK_MOVE <p>` | the attack first gathers p % of the way along the path to its target (`0xec2a10`) | 70 | `FUN_0041cde0` |
| `SET_DEFENSE_POS <p>` | where defenders stand: p % of the way towards the enemy (`0xec2bb0`) | 20 | `FUN_0041df80` |
| `SET_DEFENSE_TOWER <n>` | towers it builds (`0xec2e50`) | 20 | |
| `SET_UPGRADE <p>`, `_BERY`, `_EXP` | research (`0xec2eb0`, …) | 20 | |
| `SET_HUNT <p>` | new units go hunting while the hunters are below p % of the army (`0xec2a70`) | 20 | `FUN_00421f30` |
| `ON_EXCEPT_TRIGGER_TEAM` | the units in the mission script's teams stay out of its squads and attacks (`0xebc5d0`) | off | `FUN_0041c7e0`, `FUN_00421f30` |
| `GO_IF_OVER_ATTCNT <label> <n>` | jump once n attacks have been launched (`0xebc470`) | | |
| `GO_IF_UNDER_RELCNT <label> <n>` | jump while the game tick is below n | | |

An attack (`FUN_0041c470`, then `FUN_00421b00`): when the interval has passed, or the army home reaches the counter
(or the population is above 144), or its strength (HP + attack + armour of each unit, `FUN_0041c7e0`) beats the
enemy's by the winable or attack-back share, the AI forms a squad of the units waiting home and picks a target: an
enemy building, else a unit (`FUN_0041cde0`). The squad walks to the gathering point (`SET_ATTACK_MOVE`), waits
there for its members (at most 8 AI turns), then goes for the target and picks the next when it falls
(`FUN_00420b10`, squad states 10-14). Only one attack gathers at a time.

The AI turn (`FUN_004192a0`): every player flagged as a computer (`P_PLAYE` 0xf4 + 4 × player) runs once every
128 original ticks, in turn (all of them on the first tick): the script again from the top (`FUN_004197a0`, so the
settings are set again every turn and the branches are re-tested), its bases (main buildings, `FUN_0041e230`), idle
workers to the berries (`FUN_0041e0b0`), research (`FUN_00422540`; while a research is due, nothing is trained that
turn), training and building (`FUN_0041e670`), the attack decision (`FUN_0041c470`), defence of the alarm points
(`FUN_0041d490`: units at home go to an enemy near one, twice its strength, allies' too; an alarm point is where
one of its units was hit, up to 4, one within 8 cells of another taking its place: `FUN_0041dde0`,
`FUN_0041de40`) and the squads
(`FUN_00420b10`). A unit with no squad gets one (`FUN_00421f30`): the script's teams (with `ON_EXCEPT_TRIGGER_TEAM`)
1, workers (type flag 0x40) 2, home 3 or 4, hunters 5, detectors (`.chr` 0x1f8 bit 0x1) 6, the healer (bit 0x10,
only the Unicorn) 8; defence squads are 0x12. Detectors and healers follow an attack squad (`FUN_004211e0`). An
attack takes units of squads 3-5. Squads give orders only to idle units: a gathering squad goes on when its idle members are within (members / 2 + 8) cells of the point; an attacking one
sends the idle ones further than that from the target there (`FUN_004211e0`). `UNUSE_SCRIPT` stops the player's
AI altogether.

The placed army joins the home squads and attacks like any unit: in the original P01 the Demons' first attack
(at 3:30) is their 3 placed Skeletons and 2 Zombies with 4 trained Skeletons, then 3 and 5 Skeletons, then
Kelpas. (Their "camps" of 50 more Skeletons are units deleted in the editor, left in `OBC`: [map.md](map.md).)

The mod's campaign AI (`PwCampaignBotModule`, settings written by `AssetInstaller/Campaign.cs`) plays the wanted
units and tiers, the building of their trainers and prerequisites, houses and workers, the four attack triggers,
the units sent, the gathering point, hunting, the teams kept back, a later phase after `GO_IF_OVER_ATTCNT` and
`UNUSE_SCRIPT`. Not yet: defence (alarm points, towers, `SET_DEFENSE_POS`), research, new bases, the by-enemy
settings, the original's 128-tick turn (it checks every 30 original ticks and trains one unit a check). It plays
`UNIT_BY_ENEMY`, the detectors and the siege units (below) since 2026-11-29.

### Training against the enemy (D, 2026-11-29)

The production manager (`FUN_0041e670`) adds to the units a computer player wants, each AI turn, on top of its
script's (`0xeb9970`), from the units of the enemy it has chosen (`0xebc3f0`):

- **Counters**, while `UNIT_BY_ENEMY` (*p*) is above 0: for each enemy unit type 0-63 (every race's units, no
  buildings) the table at `0x547b28` (by the AI's race, 0x600 bytes; 0x18 bytes a type: three counter types and
  percents, −1 for none) gives up to three of its own race's units; it wants, of each, the enemy's count ×
  (percent + *p*) / 100. An Elf AI answers Powermen with Red Elves 100 % and White Elves 50 %, Flattops with Phoenixes
  300 %. `research/tools/counter_table.py` prints the table as the mod's rules (`rules/campaign-ai.yaml`).
- **Detectors**, always: against the enemy's MudMen (type 50, the invisible unit) one of its race's detector (table
  `0x5477e4`: Revolver, Pixie, TwinRhamphos, DeathEye) for every 4, and one more.
- **Siege units**, always: against the enemy's towers (StoneTower, Bubble, Ascomoid, Volcano: types 99, 115, 131,
  147, summed) its race's siege unit (table `0x549328`: Bowmachine, Dragon, Eggthrower 35 %, Gargoyle 60 %), the
  towers × (percent + *p*) / 100.

The attack decision (`FUN_0041c470`) has a fourth trigger, between the winable share and attack back: while *p* is
above 0, it sums the counters the enemy's units call for and the AI's units of those counter types (a counter
counted again for each enemy type it answers), and attacks when it has at least that many and more than 3. Here it
takes the second counter's percent for the third (`local_40[3]`, where production reads `[5]`); the mod uses the
third's own.

The Elf scripts are the first to use it: 9 of them (E07, E08, E10, E11, E12) have `ADD_UNIT_BY_ENEMY 10 200` in
their block after 3 attacks, so *p* grows by 10 an attack up to 200. Their `SET_ATTACK_BY_ENEMY 50` and
`ADD_ATTACK_BY_ENEMY 20 200` do nothing. No campaign script sets `SET_UNIT_BY_ENEMY`.

The Primitive and Demon scripts name the player with two digits (`P01_02.txt`), the Elf and Tyrano ones with one
(`E01_2.txt`).

## Not text

`JW2_16` has no campaign dialogue; briefings are out of scope with the campaign. `Version.dat` and `Mousec.dat`
in `JW2_01` look scrambled.
