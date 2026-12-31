# OPW-47u: Items, Blacksmith equipment, equipped forms and story items

Offline audit of the 32 `Item.itm` records, the Blacksmith's four sold items, the four equipped Primitive forms, and
campaign action 2 story items. Ground truth: OPW-47i `db/items.json`, `db/types.json`, `db/campaign.json`,
`db/diff.json`, `db/sources.json`, `db/editions.json`, `db/upgrades.json` and raw `Jw2_10/Item.itm`/`Upgrade.upi`/
`Level.lvt`, `Jw2_09` type records under the OPW-47k extraction; plus OPW-47j `chr-format.md`, `stats.json`,
`report.md`. No original game launch or desktop input was used.

## 32 Item.itm rows

`Item.itm` is 32 records of 372 bytes (`0x174`): name at `0x00`, cost `0x40`, ticks `0x48`, equip count `0x4c`,
first equip type `0x50`, becomes `0x90`, attack `0xd4`, armor `0xd8`, hotkey `0xf4`. The RU and EN files differ only
inside the 64-byte name field (383 bytes across 26 named rows), as OPW-47i records. `db/items.json` matches the raw
RU/EN parse for every field and row.

| Row | English / Russian name | Cost | Ticks | Equip | Count | Equips → Becomes | Attack | Armor | Hotkey | Classification and candidate mapping |
|---:|---|---:|---:|---:|---:|---|---:|---:|---|---|
| 0 | (empty) | 0 | 0 | 0 | 0 | 0 → 0 | 0 | 0 | 0 | Empty slot; unmapped (no actor). |
| 1 | Food / Пища | 0 | 0 | -1 | 0 | 0 → -1 | 0 | 0 | 0 | Food row 1; mapped to `meat-small` (`item-01`) in `meat.yaml`; OBI placement in P03 not converted (47z). |
| 2 | Food / Пища | 0 | 0 | -1 | 0 | 0 → -1 | 0 | 0 | 0 | Food row 2; mapped to `meat-middle` (`item-02`). |
| 3 | Food / Пища | 0 | 0 | -1 | 0 | 0 → -1 | 0 | 0 | 0 | Food row 3; mapped to `meat-large` (`item-03`); OBI placement in P03 not converted (47z). |
| 4 | Food / Пища | 0 | 0 | -1 | 0 | 0 → -1 | 0 | 0 | 0 | Food row 4; mapped to `meat-big` (`item-04`). |
| 5 | Soldier's Fire Arrow / Огненная Стрела Воина | 150 | 160 | 3 | 1 | Soldier(3) → 11 | 15 | 0 | 70 (`F`) | Blacksmith item; `primitive-item-fire-arrow` → `primitive-soldier-fire-arrow`. |
| 6 | Soldier's Venom Arrow / Отравленная Стрела Воина | 150 | 160 | 3 | 1 | Soldier(3) → 12 | 15 | 0 | 86 (`V`) | Blacksmith item; `primitive-item-venom-arrow` → `primitive-soldier-venom-arrow`. |
| 7 | Knight'spear of Justice / Рыцарское копье правосудия | 300 | 240 | 4 | 1 | Knight(4) → 13 | 15 | 0 | 75 (`K`) | Blacksmith item; `primitive-item-spear-of-justice` → `primitive-knight-spear-of-justice`. |
| 8 | Dino's Fang / Коготь Ящера | 0 | 0 | 0 | 0 | 0 → -1 | 0 | 0 | 0 | Unused data (no equip, no campaign placement). |
| 9 | Powerman's Shield of Peace / Щит Мира Силачей | 100 | 160 | 1 | 1 | PowerMan(1) → 10 | 0 | 7 | 83 (`S`) | Blacksmith item; `primitive-item-shield-of-peace` → `primitive-powerman-shield-of-peace`. |
| 10 | Medical Plant / Лечебная трава | 0 | 0 | 0 | 0 | 0 → -1 | 0 | 0 | 0 | Unused data. |
| 11 | Medical Herb / Лечебный лист | 0 | 0 | 0 | 0 | 0 → -1 | 0 | 0 | 0 | Unused data. |
| 12 | Potion of Camouflage / Напиток камуфляжа | 0 | 0 | 0 | 0 | 0 → -1 | 0 | 0 | 0 | Unused data. |
| 13 | The Dragon's Pearl / Драконий жемчуг | 0 | 0 | 0 | 0 | 0 → -1 | 0 | 0 | 0 | Unused data. |
| 14 | The Time of the oblivion / Время Забвения | 0 | 0 | 0 | 0 | 0 → -1 | 0 | 0 | 0 | Campaign OBI ground item (P07, T12); unmapped: no `story-item-14`, Campaign.cs does not read OBI (47z). |
| 15 | The Sword of Heaven / Меч Небес | 0 | 0 | 0 | 0 | 0 → -1 | 0 | 0 | 0 | Unused data. |
| 16 | The Platinum Casket / Платиновый сосуд | 0 | 0 | 0 | 0 | 0 → -1 | 0 | 0 | 0 | Campaign OBI ground item (D02); unmapped (47z). |
| 17 | The Spear of Volcano / Копье Вулкана | 0 | 0 | 0 | 0 | 0 → -1 | 0 | 0 | 0 | Unused data. |
| 18 | The Sword of Jurrasic / Юрский Меч | 0 | 0 | 0 | 0 | 0 → -1 | 0 | 0 | 0 | Story item action 2 (P11, D12); `story-item-18` in `rules/campaign.yaml`. |
| 19 | The Netuuka's Sword / Меч Нетууки | 0 | 0 | 0 | 0 | 0 → -1 | 0 | 0 | 0 | Campaign OBI ground item (E05); unmapped (47z). |
| 20 | The Eye of the Tyrano / Глаз Тирана | 0 | 0 | 0 | 0 | 0 → -1 | 0 | 0 | 0 | Unused data. |
| 21 | The Shield of the Crescent / Лунный Щит | 0 | 0 | 0 | 0 | 0 → -1 | 0 | 0 | 0 | Unused data. |
| 22 | The Sorcerous of the Neuully / Волшебный жезл Неулли | 0 | 0 | 0 | 0 | 0 → -1 | 0 | 0 | 0 | Story item action 2 (E05); `story-item-22`. |
| 23–31 | (empty) | 0 | 0 | 0 | 0 | 0 → 0 | 0 | 0 | 0 | Empty slots; unmapped. |

Campaign `OBI` placements (`campaign.json.groundItems`) total 27 records: D02 item 16; P03 22 Food records
(types 1/3); E05 item 19; D05 item 1; P07 item 14; T12 item 14. Action 2 triggers are E05 trigger 8
(`{Type=2, 1, 1022, 2, 0, 0}` → item 22 at location 2), P11 trigger 13 (`{Type=2, 1, 1018, 4, 0, 0}` → item 18 at
location 4) and D12 trigger 2 (`{Type=2, 1, 1018, 0, 0, 0}` → item 18 at location 0). All three target
`story-item-18`/`story-item-22`, whose tooltips match Item.itm rows 18/22.

## Blacksmith sale list and item fields

Raw Blacksmith type slot 103 (`+0x30f` count 4, `+0x310` list) sells items `[9, 5, 6, 7]` and trains units
`[5, 6]` (Revolver, BowMachine). `items.yaml` queues all four on `primitive-blacksmith`; `BuildPaletteOrder`
`200, 210, 220, 230` puts them after Revolver 50 and BowMachine 60, matching the source list order. Each item's
`Buildable.BuildDuration` is twice the Item.itm tick count (PwTime runs two world ticks per original tick):
320, 320, 320, 480. Costs 100, 150, 150, 300 match `+0x40`; `Equips`/`Becomes` map type slots 1/3/4 to 10/11/12/13;
`RenderSprites.Image` maps `item-09/05/06/07` and `Objects.cs` exports all 32 item sprites `I00..I31` (checked
against `sequences/objects.yaml`, 32 `item-XX` idle/icon sequences). Item hotkeys (`0xf4`: 70, 86, 75, 83) have no
candidate field or per-buildable production hotkey mechanism; recorded as an explicit cross-lane gap rather than
invented.

## Equipped forms and fixes

Each equipped form was checked against raw `.chr` slots 10–13 and item bonuses (`d4`/`d8`):

| Slot | Candidate actor | HP | Armour (raw + item) | Attack/Armour gain | Delay (world) | Weapon damage / reload | Diagonal speed |
|---:|---|---:|---|---|---|---|---|
| 10 | `primitive-powerman-shield-of-peace` | 150 | 3 + 7 = 10 | 36 / 18 | 40 | `PowerManShieldHit` 25 / 56 | 9032 inherited from base PowerMan (raw mean 9051; shared 47x DIFFERENT) |
| 11 | `primitive-soldier-fire-arrow` | 150 | 2 + 0 = 2 | 36 / 27 | 44 | `FireArrow` 35 / 80 | 8297 (fixed from 8266; raw walk mean) |
| 12 | `primitive-soldier-venom-arrow` | 150 | 2 + 0 = 2 | 36 / 27 | 44 | `VenomArrow` 35 / 80 | 8297 (fixed from 8266) |
| 13 | `primitive-knight-spear-of-justice` | 300 | 5 + 0 = 5 | 41 / 18 | 72 | `SpearOfJustice` 60 / 96 | 9240 (fixed from 9277) |

`Weapon` damage is the base type attack (25/20/20/45 from slots 1/3/4) plus the item's `attack` bonus (0/15/15/15);
`ReloadDelay` is the attack sequence length plus raw `delay × 2` (56/80/80/96). The FireArrow/VenomArrow cardinal
target `9320` vs raw mean `9333` is the existing base Soldier projection row under OPW-47x and was not changed in
the item lane; the Shield diagonal inherits the same base PowerMan discrepancy.

Fixed in this lane:

- `mods/pw/fluent/items.ftl`: row 7 tooltip is now the raw `Knight'spear of Justice` spelling.
- `mods/pw/fluent/ru/polish.ftl`: added the four RU Blacksmith item names from trc-ru `Item.itm`; aligned RU
  tooltips for equipped slots 10–13 and story items 18/22 with raw trc-ru names.
- `mods/pw/rules/primitive/units.yaml`: aligned the three unique equipped-form diagonal speeds with raw walk means
  (`8266 → 8297` on slots 11/12, `9277 → 9240` on slot 13).

## Behavior audit and headless tests

`Population.cs BuildUnit` lays a completed item on `PwItemPlacement.Cell` (free exit cell, first exit when all are
occupied), and the production queue debits the cost. `PwItemUser.CanPickUp` requires the same owner, an alive
untaken item, and `Equips == self.Info.Name`; `PickUpItem` walks into reach, marks the item taken, disposes it at
frame end and applies `Transform(becomes)` with `SkipMakeAnims`. Transform carries facing, health share, selection
and control groups; `PwLevels` carries level/experience and `PwHunter` carries armed Hunt. `Objects.cs` exports 32
item frames and icon sequences. `scripts/campaign.lua` action 2 creates `story-item-%02d` (`a[2] - 1000`) at
`Centre(a[3])` and registers a walk-over proximity trigger (`WDist.New(768)`); only human/allied units with `Move`
destroy the item. Enemy walk-over leaves it intact.

Headless checks added to `mods/pw/maps/primitive-test/test.lua` cover every item's Blacksmith cost/build
duration/sale order/placement/tooltip, wrong-type and wrong-owner rejection, purchase/pickup/transform, level/
experience/health share/selection persistence, equipped stats/tooltip/weapon fields, and the Hunt auto-pickup plus
Move/Attack-Move interaction. `mods/pw/maps/campaign-items-test/` runs the real `scripts/campaign.lua` with a
`mission.lua` fixture for E05 item 22 and P11 item 18; it checks placement at the location centre, original
tooltips, enemy pass-through, human pickup of item 22 and allied pickup of item 18. Existing `wildlife-test`
covers the Food/meat path (`meat-small..big`).

Remaining unknowns/open items:

- Per-actor build hotkeys (Item.itm `0xf4`) are absent for items and not modelled globally for units/upgrades.
- Static campaign `OBI` items (rows 14/16/19 plus Food rows in P03/D05) are not placed by `Campaign.cs`; rows
  14/16/19 have no story actor. Cross-lane with the triggers/campaign conversion lane (`OPW-47z`).
- Story-item removal distance (`WDist.New(768)` = 24 px) has no static source or paired stock measurement; exact
  original radius and pickup ordering remain unknown.
- All checks are candidate-only headless measurements. No paired stock/candidate purchase, pickup, equip or
  story-item trace exists yet (needs desktop lease). No policy refusal applied; no original assets were committed
  or modified.
