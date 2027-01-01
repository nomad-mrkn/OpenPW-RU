# OPW-59 items 8–11. Campaign ground items and hotkeys

The item review uses the existing campaign survey. For input we compared
the original data tables and exercised the OpenPW HUD on OpenRA Null.
We did not trace input in the original executable.

## 8. Static campaign items

The [item survey](opw47u-items.md) counts 27 ground records across six
physical mission records. The [act selector](../formats/campaign.md) chooses
the loaded section after the briefing. For example, E09 loads E12. An
importer must read the same section as the map and script.

| Physical record | Item.itm row | Count | Conversion gap |
| --- | --- | ---: | --- |
| P03 | 1 and 3, Food | 22 combined | meat-small and meat-large exist |
| D05 | 1, Food | 1 | meat-small exists |
| P07 | 14, The Time of the oblivion | 1 | missing actor |
| T12 | 14, The Time of the oblivion | 1 | missing actor |
| D02 | 16, The Platinum Casket | 1 | missing actor |
| E05 | 19, The Netuuka's Sword | 1 | missing actor |

`OpenRA.Mods.Pw/AssetInstaller/Campaign.cs` reads OBC and calls
`Maps.AppendObjects` without importing OBI. The [map format](../formats/map.md)
describes a pool of 512 slots of 0x3c bytes with links at +0x34 and +0x38.
The [campaign pool checks](OPW-59-obi.md) identify live slots, cell positions
and one unit per Food record. Ownership, pickup rules and startup decay
still need confirmation before conversion.

The script creates different objects. E05 trigger 8 creates row 22,
P11 trigger 13 and D12 trigger 2 create row 18. The action 2 path in
`mods/pw/scripts/campaign.lua` uses a trigger centre and a 768-unit radius.
`campaign-items-test` covers this path. It gives no evidence for static
pickup distance, eligibility or quest effects. A conversion test should
check all six sections against decoded positions and amounts and keep
E05's static row 19 separate from its triggered row 22.

## 9–11. Command buttons

| Context | Original evidence | Current PW implementation |
| --- | --- | --- |
| Spells | [Active-slot scan at 0x47112e](OPW-48d-targeting.md), ASCII field +0x158, Rise death R | ShowSpell reads PwSpellInfo.Hotkey. Chief Fall out uses ShowAbility with F. Passive auto-heal has no grid slot. |
| Blacksmith | [Item.itm +0xf4](opw47u-items.md), Shield of Peace S, Fire Arrow F, Venom Arrow V, Spear of Justice K | All four recipes declare PwProductionHotkey. Revolver uses O and BowMachine uses B. |
| Research | [Upgrade.upi +0x1e4](../game/rules.md), Gathering G, Weapon W, Armour A | 97 level recipes across 45 research lines. Each level keeps the same key while prerequisites control visibility. |
| Training | [Unit record +0x30c](../formats/chr.md), BuildMan B, Soldier S, Knight K | 43 unit recipes across all four factions. |

The local EN and RU copies of `Jw2_10/Upgrade.upi` each contain 58,628 bytes.
All 64 values at `4 + 0x394 * index + 0x1e4` match between editions.
Rows 3/4 use W/A for ground, 5/6 use B/R for BowMachine and 9/10 use
W/A for air. Demon rows 33–36 share one producer and use W/A/E/R.
The following REA file identities anchor this static comparison.

| Edition | SHA-256 | REA evidence |
| --- | --- | --- |
| EN | `f01fc7cc92bbd2d5efcba5e50dd03f72435482bdc2d7ee3c429afe8bda015394` | `ev_f0955830b62cf6953f0a86610cb5e213ee9919a79a1d3a80b0e965d7863ff901` |
| RU | `3dd1cae89de19963d6bb21808f9ebbb094415bdfb5dc9d29902c0abfb0a00447` | `ev_dac5de783c636b82d6ea12304cba4abb3eeaae77f5f7615f817e504188d72b8a` |

`OpenRA.Mods.Pw/Widgets/Logic/CommandPanelLogic.cs` clears both keys on
refresh. The healer shows unlocked non-passive spells beside its orders.
Builders, queues and other casters take separate branches. B/W/T open
builder categories. Exit producers can show Rally R when space permits.
Escape cancels the current action. The existing Opw40Hud checks cover
Rise death and Sanctuary B/G/R.

### Conflicts and checks

Rally and Rise death use R on different selections. The same distinction
applies to B for building categories and training, G for Guard and Gathering,
and the S/K pairs for training and equipment. The 144 recipes have 92
distinct producer/key pairs. Only levels of the same research line
reuse a pair.

The common hotkey file declares S for Stop, F for Deploy, W for
SelectUnitsByType, B for PlaceBeacon, A for AttackMove, Z for Sell and
Home for ToSelection. PW uses Z for Hunt and Home for CycleBase. These
are candidate collisions. Declarations alone cannot prove which handler
receives an event in the PW layout. Guard G/D uses named references,
while Sanctuary B/G/R uses literal keys.

The panel gives existing orders and alternate keys priority. On a Blue
Elf, Guard keeps D. Drop stone remains on the grid and gains D when the
player moves Guard's alternate key elsewhere. The same rule protects
rebound keys. A selection change invalidates the previous caster before
the next UI tick. Recipes reuse the queue's click and cancellation paths.

The initial Opw40Hud run failed when S issued no Shield order. A second
test reproduced stale Rise death targeting after a selection change.
The updated probe checks local StartProduction orders, hidden and
disabled recipes, all four factions, changing selection and rebinding
Guard. It exposes Soldier and Knight through the probe's prerequisite
callbacks after checking P01's normal restrictions. No map edits.
Both EN and RU passed at 800×600 on the private build. Logs are under
`.runtime/OPW-59/skirmish/allen/out.log` and `allru/out.log`.
The four equipped Primitive variants remove both Buildable and
PwProductionHotkey. The private `--check-yaml` run covered 109 maps
with zero warnings or errors after that inheritance fix.

The [UnitPositionCommands probe](../../tools/tests/UnitPositionCommands/Program.cs)
with `--spell-hotkeys` sent key-down and key-up through `Ui.HandleKeyPress`.
The nine cases cover D for Guard, S for Shield, B for Thunder bolt,
T for Teleport, C for Cure, Q for Quake, X for Noxious gas, U for Suicide
and R for Rise death. The probe checks the order or targeting mode and
caster, then repeats the key after deselection. It does not measure spell
damage. A separate check reproduced a stale Cure hotkey and right click
before the next UI tick. The fix retains Patrol targeting, rejects the
previous healer and allows a current healer to toggle automatic Cure.
