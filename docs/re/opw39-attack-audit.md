# OPW-39 original attack audit reference setup

The inventory covers 54 four-race unit definitions and 21 neutral mobile candidates. A fresh Primitive Stage I run provides Jarrmyn's first outgoing ordinary hit against a RiseZombie1. Every row still needs a comparison against the synchronized OpenPW polish revision selected by the coordinator. The actor mapping below uses OpenPW `c2dd5d33f07277decfb08d78d06b9bbf8de18729` with effective OpenRA `a539bcd57def6eab4319c2a34c46635d46a57fd3-opw7.1-opw6.697`. The original-game measurements use the installed source and are independent of those revisions.

## Inventory evidence and scope

- The installed `Jw2_09.trc` member index is the CHR ID in each row. Its 170 slots split into 75 complete definitions below ID 96, 44 complete footprint-bearing definitions at or above 96, and 51 one-byte placeholders. All 44 footprint-bearing records have class 1 at `+0x17c` and positive dimensions at `+0x330/+0x334`. The mobile audit excludes these structures and the empty slots. This includes the rooted campaign plants at CHR 160-163. Their spore attacks belong to their rooted structure rules. No linked placement uses a one-byte slot.
- `Jw2_06.trc` supplies 48 campaign stages, P/E/T/D01-12. The check walks the linked `JW2/OBC` actor records and resolves all 10,720 placements to complete CHR entries. It also checks the enabled `P_SCRIP` type and ownership changes, and retains the local `P_UB` data. All 17 installed skirmish maps, including the seven under `Maps/Rank`, were checked against the same CHR table. Trainer IDs come from the production lists at `+0x284/+0x288`. Equipment results come from ITM in `Jw2_10.trc`.
- A placement in the stage's `P_PLAYE` slot is evidence of a candidate local actor. A later script, a scripted actor state, or an ownership restriction can still affect control. "Local" in the table identifies the matching slot. Enabled action 19 supplies separate ownership or identity routes for four rows. Slot-only evidence leaves Kalma and Imp's original player routes open. The 21 neutral definitions all appear under owner 8. Their conditional Resurrect route keeps them in the inventory until eligibility can be checked by type.
- "Armed" is the static ordinary-attack classification using the CHR attack component at `+0x158` and flag `0x20` at `+0x1ec`. The component alone describes a damage operand. The additional flag is evidence for attack capability in the retained AI dispatch scan. Either can mark a candidate for behavioral verification. `+0x1f0` is recorded separately as a spell mask, so a caster can be unarmed. These labels describe the base CHR and leave ability damage, transformed states and target eligibility open. The machine inventory retains raw flags, range and delay operands, weapon indices, and per-metric coverage. [Original table and AI notes](D:/PW/primitive-wars-goal/docs/re/ai_script.md)
- Actor names resolve against the four faction `units.yaml` files and `wild.yaml` at the pinned OpenPW revision. All 75 base IDs have actor names. This is a rule identity match. For example, Jarrmyn maps to `primitive-chief`, but P01 OBC offset 59392 has 300 starting HP, attack component 40 and armour 10. The shared CHR 9 definition has attack component 80. The serialized campaign instance and the shared actor definition therefore need separate expectations.

The table gives source control routes. `TRT` lists the trainer's CHR ID. `Local` lists campaign stages where the serialized owner matches `P_PLAYE`. A script entry gives the stage, zero-based trigger index and incoming CHR. Spell masks are shown in hex. The machine inventory records every campaign appearance with its owner and the placements in each installed skirmish map.

### Primitive

| CHR | Original name | Pinned OpenPW actor | Ordinary attack | Spell mask | Original control evidence |
| ---: | --- | --- | --- | --- | --- |
| 0 | BuildMan | `primitive-buildman` | Armed | 0 | TRT 96. Local P01, P02, P03, P05, P06, P08, P10, P11, P12 |
| 1 | PowerMan | `primitive-powerman` | Armed | 0 | TRT 100. Local P01, P02, P03, P04, P05, P06, P07, P08, P09, P10, P11, P12. P09 trigger 11 from CHR 1. P09 trigger 12 from CHR 1 |
| 2 | Giant | `primitive-giant` | Armed | 0 | TRT 100. Local P03, P04, P05, P06, P07, P08, P09, P10, P11, P12 |
| 3 | Soldier | `primitive-soldier` | Armed | 0 | TRT 101. Local P02, P03, P04, P05, P06, P07, P08, P10, P11, P12 |
| 4 | Knight | `primitive-knight` | Armed | 0 | TRT 101. Local P04, E04, P12 |
| 5 | Revolver | `primitive-revolver` | Unarmed | 0 | TRT 103. Local P05, P12 |
| 6 | BowMachine | `primitive-bowmachine` | Armed | 0 | TRT 103 |
| 7 | Squadron | `primitive-squadron` | Armed | 0 | TRT 102 |
| 8 | Flattop | `primitive-flattop` | Armed | 0 | TRT 102 |
| 9 | Chief | `primitive-chief` | Armed | `0x0001` | TRT 96. Local P01, P02, P03, P08, P09, P10, P11, P12 |
| 10 | PowerMan (Shield of Peace) | `primitive-powerman-shield-of-peace` | Armed | 0 | ITM 9 equipment |
| 11 | Soldier (Fire Arrow) | `primitive-soldier-fire-arrow` | Armed | 0 | Local P09. ITM 5 equipment |
| 12 | Soldier (Venom Arrow) | `primitive-soldier-venom-arrow` | Armed | 0 | Local P09. ITM 6 equipment |
| 13 | Knight (Spear of Justice) | `primitive-knight-spear-of-justice` | Armed | 0 | Local P09. ITM 7 equipment |
| 14 | Kalma | `primitive-kalma` | Unarmed | 0 | P10 owner 2 and P11 owner 7. Possible summon. Original player route unresolved |

### Elf

| CHR | Original name | Pinned OpenPW actor | Ordinary attack | Spell mask | Original control evidence |
| ---: | --- | --- | --- | --- | --- |
| 16 | Wizard | `elf-wizard` | Armed | 0 | TRT 112. Local E02, E05, E06, E07, E08, E10, E11, E12 |
| 17 | RedElf | `elf-redelf` | Armed | `0x0002` | TRT 116. Local E01, E02, E03, E04, E06, E07, E09, E12 |
| 18 | WhiteElf | `elf-whiteelf` | Armed | `0x000c` | TRT 116. Local E01, E02, E03, E04, E06, E07, E09, E12 |
| 19 | Ranger | `elf-ranger` | Armed | `0x0030` | TRT 117 |
| 20 | BlueElf | `elf-blueelf` | Armed | `0x0040` | TRT 117. Local E02, E03, E04, E06, E07, E09, E12 |
| 21 | Unicorn | `elf-unicorn` | Unarmed | `0x0100` | TRT 118. Local E03, E04, E07, E09, E12. P04 trigger 6 from CHR 21 |
| 22 | Pixie | `elf-pixie` | Unarmed | 0 | TRT 118 |
| 23 | ManaSpread | `elf-manaspread` | Unarmed | `0x0200` | TRT 118 |
| 24 | ElfRing | `elf-elfring` | Unarmed | 0 | TRT 119 |
| 25 | Dragon | `elf-dragon` | Armed | 0 | TRT 119 |
| 26 | phoenix | `elf-phoenix` | Armed | 0 | TRT 119 |
| 27 | AngelElf | `elf-angelelf` | Armed | `0x0400` | TRT 112. Local E04, P06, E06, E11, E12 |

### Tyrano

| CHR | Original name | Pinned OpenPW actor | Ordinary attack | Spell mask | Original control evidence |
| ---: | --- | --- | --- | --- | --- |
| 32 | Dinos | `tyrano-dinos` | Armed | 0 | TRT 128. Local T02, T03, T04, T05, T06, T07, T08, T09, T10, T11 |
| 33 | Masos | `tyrano-masos` | Armed | 0 | TRT 132. Local T01, T02, T03, T05, T06, T08 |
| 34 | Velocis | `tyrano-velocis` | Armed | 0 | TRT 132. Local T01, T02, T04, D04, T07, T09, T10. D04 trigger 0 from CHR 69 |
| 35 | TwinVelocis | `tyrano-twinvelocis` | Armed | 0 | Local T02, T04, T05, T06, T08, T09, T11, T12. Merge 34+34 |
| 36 | Dilophos | `tyrano-dilophos` | Armed | 0 | TRT 132. Local T01, T02, T04, D04, T06, T07, T08, T09, T10, T11, T12 |
| 37 | Rhamphos | `tyrano-rhamphos` | Armed | 0 | TRT 132. Local T05, T07, T10 |
| 38 | TwinRhamphos | `tyrano-twinrhamphos` | Unarmed | 0 | Local T10, T11, T12. Merge 37+37 |
| 39 | Pteras | `tyrano-pteras` | Armed | 0 | TRT 132. Local T05, T07, T08, T10, T12 |
| 40 | Trices | `tyrano-trices` | Armed | 0 | TRT 132. Local T04, T05, T06, T07, T08, T10, T11, T12 |
| 41 | Dsunguri | `tyrano-dsunguri` | Unarmed | 0 | TRT 135. Local T09, T11 |
| 42 | EggThrower | `tyrano-eggthrower` | Armed | 0 | TRT 135. Local T07, T08 |
| 43 | Mutant | `tyrano-mutant` | Armed | 0 | Local T07. Merge 36+39+40 |
| 44 | Tyranos | `tyrano-tyranos` | Armed | 0 | TRT 128. Local T11, T12 |

### Demon

| CHR | Original name | Pinned OpenPW actor | Ordinary attack | Spell mask | Original control evidence |
| ---: | --- | --- | --- | --- | --- |
| 48 | Insect | `demon-insect` | Armed | 0 | TRT 144. Local D03, D04, D05, D06, D07, D08, D09, D10, D11 |
| 49 | Skeleton | `demon-skeleton` | Armed | 0 | TRT 148. Local D01, D03, D04, D05, D06, D08, D10, D12 |
| 50 | MudMan | `demon-mudman` | Armed | 0 | TRT 148 |
| 51 | DeathEye | `demon-deatheye` | Unarmed | 0 | TRT 149. Local D07, D12 |
| 52 | Phantom | `demon-phantom` | Unarmed | 0 | TRT 149. Local D01, D07, D08 |
| 53 | Gargoyle | `demon-gargoyle` | Armed | 0 | TRT 151. Local D08, D09, D10 |
| 54 | Kelpa | `demon-kelpa` | Armed | `0x0800` | TRT 150. Local D03, D04, D05, D06, D07, D08, D09, D10, D12 |
| 55 | Warlock | `demon-warlock` | Unarmed | `0x7000` | TRT 150. Local D02, D03, D06, D07, D10, D11, D12 |
| 56 | KingDemon | `demon-kingdemon` | Armed | 0 | TRT 151. Local D06, D09, D10, D12. D06 trigger 12 from CHR 56 |
| 57 | Darkbat | `demon-darkbat` | Armed | 0 | TRT 149. Local D08, D09, D10 |
| 58 | Devil | `demon-devil` | Armed | `0x8000` | TRT 144. Local D01, D02, D03, D06, D07, D08, D09, D10, D11, D12 |
| 59 | RiseZombie1 | `demon-risezombie1` | Armed | 0 | Local D01, D10. Rise death and campaign placement |
| 60 | RiseZombie2 | `demon-risezombie2` | Armed | 0 | Local D03, D10. Rise death and campaign placement |
| 61 | Imp | `demon-imp` | Armed | 0 | E01 owner 2. Original player route unresolved |

### Neutral mobile candidates

| CHR | Original name | Pinned OpenPW actor | Ordinary attack | Spell mask | Original control evidence |
| ---: | --- | --- | --- | --- | --- |
| 64 | Tyranosaurus | `wild-tyranosaurus` | Armed | 0 | Owner 8 in T07, D07, T09, T10, D10, T11, D11, T12, D12 and 1 skirmish maps. Conditional Resurrect |
| 65 | Triceratops | `wild-triceratops` | Armed | 0 | Owner 8 in T01, D01, T02, D02, D04, P05, E05, T05, D05, E06, T06, D06, P07, T07, P08, E08, P09, E09, E10, T10, D10, P11, E11, T11, D11, E12, T12, D12 and 2 skirmish maps. Conditional Resurrect |
| 66 | Ceratosaurus | `wild-ceratosaurus` | Armed | 0 | Owner 8 in T01, D01, D02, T04, D04, P05, E05, T05, T06, D06, P07, T07, P08, P09, D09, E10, T10, D10, P11, E11, D11, E12, T12, D12 and 3 skirmish maps. Conditional Resurrect |
| 67 | Pachycephalosaurus | `wild-pachycephalosaurus` | Armed | 0 | Owner 8 in T01, D01, D02, T04, D04, P05, E05, T05, T06, T07, P08, E08, P09, E09, T09, E10, T10, P11, E12, D12 and 1 skirmish maps. Conditional Resurrect |
| 68 | Dilophosaurus | `wild-dilophosaurus` | Armed | 0 | Owner 8 in T01, D01, D02, E03, P04, E04, T04, D04, P05, E05, T05, T06, D06, P07, T07, P08, E08, P09, T09, D09, E10, T10, D10, P11, E11, T11, D11, E12, T12, D12 and 4 skirmish maps. Conditional Resurrect |
| 69 | Velociraptor | `wild-velociraptor` | Armed | 0 | Owner 8 in P01, T01, D01, E02, D02, E03, D03, P04, E04, D04, P05, E05, T05, E06, T06, D06, P07, E07, T07, P08, E08, D08, P09, D09, P10, E10, T10, D10, P11, E11, T11, D11, E12, D12 and 10 skirmish maps. Conditional Resurrect |
| 70 | Brachiosaurus | `wild-brachiosaurus` | Unarmed | 0 | Owner 8 in E01, E02, T03, D03, E04, T04, P05, E05, E06, E07, T07, P08, E08, T08, P09, T09, D09, P10, E10, T10, D10, P11, E11, T11, D11, E12, D12 and 10 skirmish maps. Conditional Resurrect |
| 71 | Stegosaurus | `wild-stegosaurus` | Unarmed | 0 | Owner 8 in D01, P02, T02, E03, T03, D03, P04, E04, T04, D04, P05, E05, T05, E06, T06, D06, P07, E07, T07, P08, E08, T08, D08, P09, E09, T09, D09, E10, T10, D10, P11, E11, T11, D11, P12, E12, D12 and 15 skirmish maps. Conditional Resurrect |
| 72 | Parasaurolophus | `wild-parasaurolophus` | Unarmed | 0 | Owner 8 in P01, T01, P02, E02, T02, P03, E03, T03, D03, P04, E04, T04, P05, E05, D05, E06, T06, P07, E07, T07, P08, E08, T08, D08, P09, E09, T09, D09, P10, E10, T10, P11, E11, T11, D11, P12, E12 and 16 skirmish maps. Conditional Resurrect |
| 73 | Saltasaurus | `wild-saltasaurus` | Unarmed | 0 | Owner 8 in D01, P02, T02, P03, E03, T03, D03, P04, T04, P05, E05, T05, D05, E06, T06, P07, E07, T07, E08, T08, D08, P09, E09, T09, D09, P10, E10, D10, P11, D11, P12, E12 and 10 skirmish maps. Conditional Resurrect |
| 74 | Protoceratops | `wild-protoceratops` | Unarmed | 0 | Owner 8 in P01, E01, T01, D01, P02, E02, T02, E03, T03, D03, P04, E04, T04, P05, E05, T05, E06, T06, P07, E07, T07, P08, E08, T08, D08, P09, E09, D09, P10, E10, T10, P11, E11, T11, D11, E12, D12 and 16 skirmish maps. Conditional Resurrect |
| 75 | Galimimus | `wild-galimimus` | Unarmed | 0 | Owner 8 in P01, E01, T01, D01, P02, E02, T02, P03, E03, T03, D03, P04, E04, T04, D04, P05, E05, T05, D05, E06, T06, P07, E07, T07, P08, E08, T08, D08, P09, T09, D09, P10, E10, T10, D10, P11, E11, T11, D11, P12, E12, D12 and 17 skirmish maps. Conditional Resurrect |
| 76 | Psittacosaurus | `wild-psittacosaurus` | Unarmed | 0 | Owner 8 in P01, E01, T01, D01, P02, E02, T02, P03, E03, T03, P04, E04, T04, D04, P05, E05, T05, D05, E06, T06, D06, P07, E07, T07, P08, E08, T08, P09, E09, T09, D09, P10, E10, T10, P11, E11, T11, D11, E12, D12 and 15 skirmish maps. Conditional Resurrect |
| 77 | Pteranodon | `wild-pteranodon` | Unarmed | 0 | Owner 8 in P01, E01, D01, P02, E02, T02, E03, D03, P04, E04, P05, E05, T05, D05, P06, E06, T06, P07, T07, D07, P08, E08, P09, D09, P10, E10, T10, D10, P11, T11, D11, E12 and 14 skirmish maps. Conditional Resurrect |
| 78 | Rhamphorhynchus | `wild-rhamphorhynchus` | Unarmed | 0 | Owner 8 in P01, E01, D01, P02, E02, T02, E03, D03, P04, E04, D04, E05, T05, D05, P06, E06, P07, T07, D07, P08, E08, D08, P09, D09, E10, T10, D10, P11, T11, D11, E12 and 10 skirmish maps. Conditional Resurrect |
| 79 | Plesiosaurs | `wild-plesiosaurs` | Unarmed | 0 | Owner 8 in T01, P02, E02, P04, E04, T04, P05, P06, E06, E07, T07, P08, E08, D08, P09, D09, P10, E10, T10, D10, P11, E12 and 5 skirmish maps. Conditional Resurrect |
| 80 | Peleneustes | `wild-peleneustes` | Unarmed | 0 | Owner 8 in P02, P05, P06, E06, E07, T07, P08, E08, P09, D09, P10, E10, P11, D11, E12 and 3 skirmish maps. Conditional Resurrect |
| 81 | PicaTyrano | `wild-picatyrano` | Armed | 0 | Owner 8 in E06. Conditional Resurrect |
| 83 | Alien1 | `wild-alien1` | Armed | 0 | Owner 8 in P08. Conditional Resurrect |
| 84 | Alien2 | `wild-alien2` | Armed | 0 | Owner 8 in P08. Conditional Resurrect |
| 85 | Alien3 | `wild-alien3` | Armed | 0 | Owner 8 in P08. Conditional Resurrect |


### Changed forms and ownership

The four ITM equipment results, three Tyrano merges and two Rise death types already have CHR rows. Rise death is Jw2_11 member 15. The corresponding campaign placements independently supply local-slot evidence for the two zombie types. The original effect's player-control conditions remain open. The disguise IDs below are the wild identities named by the pinned Tyrano rules. D04 trigger 0 converts CHR 69 at owner 8 into local CHR 34. This is a campaign placement route and the ordinary disguise command still needs its own live trace.

| Form | Wild CHR | Pinned OpenPW identity | Open original behavior |
| --- | ---: | --- | --- |
| D34 | 69 | `tyrano-velocis` | Attack availability and resume behavior in disguise |
| D36 | 68 | `tyrano-dilophos` | Attack availability and resume behavior in disguise |
| D37 | 78 | `tyrano-rhamphos` | Attack availability and resume behavior in disguise |
| D38 | 77 | `tyrano-twinrhamphos` | Detector and command behavior in disguise |
| D39 | 77 | `tyrano-pteras` | Attack availability and resume behavior in disguise |
| D40 | 65 | `tyrano-trices` | Attack availability and resume behavior in disguise |

| Effect | Original identity evidence | Pinned OpenPW mapping and gap |
| --- | --- | --- |
| Fake | Elf Unicorn, Jw2_11 member 8. Keep copied CHR plus Fake state in scope as a candidate. | `elf-unicorn` spell rule describes a harmless copy. Original selection, ownership, commandability and lack of ordinary attack still need a live check. |
| Resurrect | AngelElf, Jw2_11 member 10. The retained static trace finds an owner write at `004793c5`, preserves CHR, and relinks the same record from the dead list. | `elf-angelelf` has the resurrect effect. Use revived CHR plus owner for the actor identity. Confirm corpse eligibility and controllability for each candidate. |

[Original resurrection path](D:/PW/primitive-wars-goal/docs/re/p2_block5_elf_stage_one_actor_origin_405.md) / [Pinned Elf spell rules](../../mods/pw/rules/elf/units.yaml) / [Pinned Tyrano disguise rules](../../mods/pw/rules/tyrano/units.yaml)

## Original measurement

The Stage I sample followed the earlier authenticated health-panel input path. It sent three Escape keys, clicked `(202,500)` twice, then clicked `(255,500)`, `(642,180)` and `(402,568)`. It waited to tick 278 before selecting world `(2613,2580)`, tick 290 before the command-grid click `(404,528)`, and tick 299 before right-clicking world `(1996,1540)`. Inputs were posted to the owned HWND. The last button-up was at tick 303. The menu and campaign entry have retained frames, and the stage banner matched the prior capture byte for byte.

| Tick | Observed state |
| ---: | --- |
| 573 | Jarrmyn slot 59392, CHR 9, owner 0, sampled idle with no bound target. |
| `574` | Jarrmyn bound RiseZombie1 at slot 58000, CHR 59, owner 2, and entered state 3. |
| `586` | Jarrmyn entered attack state 4. RiseZombie1 had 80 HP. |
| 591 | Jarrmyn's incoming hit reduced HP from 300 to 285. Frame `frames/591.png` was bracketed within tick 591 on the same window. |
| `592` | RiseZombie1 fell from 80 to 40 HP, a loss of `40`, `6` ticks after state 4 and 18 ticks after binding. |

The trace has every tick from 573 through 592. Jarrmyn was the only sampled living actor targeting that RiseZombie1 on either side of the HP drop. Both actors held their positions at the hit, `(1781,1604)` and `(1783,1633)`, a separation of 29 under the original max-axis-plus-quarter-min-axis helper. The same helper gives 118 at binding. CHR 9 references WPN index 8, whose projectile selector at `+0x14c` is zero. That source operand supports the direct-attack reading. The capture measures the timing and value of this one outgoing hit. Tick sampling leaves the precise damage dispatch within tick 592 open. The distance is one engaged point. Acquisition threshold, maximum range, cadence, projectile timing for other units and the reason the zombie disappears from the active list after tick 598 remain open. Five earlier route samples are absent at 523, 531, 535, 539 and 543.

The observed actor identity is the runtime slot, CHR and owner together. The original ordinary attack can use the instance attack operand and modifiers, so the 40 HP drop does not stand for every Chief or defender. Tick 591 reproduces the incoming observation previously used for the selection panel. Tick 592 provides the fresh outgoing metric.

## Retained comparisons and remaining coverage

- PowerMan CHR 1 has a tick 325 ground-target trial with a 47-to-40 closing step, an engaged state and first hit five ticks later for 30 HP. Its category-3 orders at separations 68 and 33 established target binding without a positive hit. Effective thresholds, repeat cadence and air-target eligibility remain open. Tick 317 supplies four observed directional movement legs for the same campaign instance, useful for distinguishing pursuit traversal from attack delay. These receipts were reused as retained evidence. [Tick 325 at 3ab8b590](D:/PW/primitive-wars-goal/docs/re/unit_attack_range_325.md) / [Tick 317 at 8b96852a](D:/PW/primitive-wars-goal/docs/re/unit_motion_range_317.md)
- Chief CHR 9 and enemy RiseZombie1 CHR 59 have the exchange above. The incoming hit supplies partial RiseZombie1 evidence in this encounter. OPW-34 provides the route and guard behavior context, OPW-36 the incoming first hit and selection caption, and OPW-37 the paired reference recipe. The checker uses their retained receipts. [Tick 905](D:/PW/primitive-wars-goal/.runtime/coordinator/tick905-20261203/reference-authentication.json) / [Tick 935](D:/PW/primitive-wars-goal/.runtime/coordinator/tick935-20261203/authentication.json) / [Tick 946](D:/PW/primitive-wars-goal/.runtime/coordinator/tick946-20261203/paired-reference-result.json)
- All other armed types still need paired original and OpenPW measurements. The eleven unarmed four-race rows and eleven unarmed neutral rows retain their ordinary-attack classification and still need command or effect checks where relevant. Kalma, Imp, Fake and the per-type Resurrect candidates retain control gaps. The disguise states need live selection and attack-state checks. Complete coverage requires damage timing and value, range, rate of fire, projectile behavior, acquisition and pursuit where applicable, plus reviewed remedies and mission spot checks.

## Replay and provenance

The retained lane is `.runtime/opw39-attack-audit-reference-955/`. `inventory.json` records the SHA-256 of every source archive and skirmish input. The source manifest SHA-256 is `654f294a9455a2737ab2444b0930635bce3f8ed29eeb8ce80d89a12fb37a8463`. The installed CHR archive SHA-256 is `d413b301b1c842ad3c248d038a6ce740a6c12642413cb3f0a5ddd2ad4ba0ee05`.

`stage1-b/preflight.json` binds the launch to the original installation, media inventories and historical receipt hashes. `stage1-b/copy/launch.json` records the OPW-34 windowed launch variant with the disc-call and instance branch offsets `0x2979` and `0x263f`. Stock source, copied PE, local wrapper and configuration have separate digests. The process opened the copy PE SHA-256 `4c7fb83f7ca1ff7c90e8cf0b00e4034a47c59148d3d75febbf81d56e089162cc` and loaded the local ddraw DLL SHA-256 `85e0f7d530dfda134793a57cb3e76b0287dcc96892ee57162dd68f47283b03a9`. `identity.json` binds PID 52184, creation FILETIME 134407874595428358 and HWND 4589616 at 800x600. `inputs.jsonl` retains all 30 messages. `ticks.jsonl` retains read-only snapshots, with the original tick counter around each read, and the frame sidecars bind each PNG to the process and sample window.

The initial `stage1-a` launch reached the owned window but the inherited wrapper lacked a `pid` attribute. The retry supplied it from the launched process. Cleanup confirmed the owned process had exited before removing each disposable copy. The successful run's summed peak game and observer working sets were 191,647,744 bytes, about 183 MiB. The installation and media hash inventories matched before and after the run.

Run from the fork root using the existing `GAME_SRC_DIR` and `GAME_INSTALLER_DIR`. The first block checks the retained evidence without starting the game. It reconciles the rows against the source input hashes and pinned rule names, checks launch/receipt/cleanup identity, verifies the bounded consecutive hit window and frame, and writes the artifact hashes to `receipt.json`.

```powershell
$py = 'D:/PW/primitive-wars-goal/.venv/Scripts/python.exe'
$lane = '.runtime/opw39-attack-audit-reference-955'
& $py -B "$lane/inventory.py" --check-report
& $py -B "$lane/check_reference.py" stage1-b
& $py -B -m pytest -q -p no:cacheprovider --basetemp "$lane/pytest-tmp" "$lane/test_reference_setup.py"
& $py -B -m ruff check --no-cache "$lane/capture.py" "$lane/inventory.py" "$lane/check_reference.py" "$lane/test_reference_setup.py"
```

The focused tests verify that omitting any of four representative rows or dropping a sample inside the first-hit window fails reconciliation.

The successful capture used these commands. A new measurement needs an unused run name and the coordinator's game lane.

```powershell
& $py -B "$lane/capture.py" stage1-b
powershell -NoProfile -File "$lane/dispose.ps1" -Run stage1-b
```
