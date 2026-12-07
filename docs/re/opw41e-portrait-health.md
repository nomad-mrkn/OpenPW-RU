# Selection portrait health tint

The English stock build changes the red channel of the visible WhiteElf portrait when the unit loses HP. The face, armour and background inside the art follow the same palette rule. Both portrait sizes use the rule. Panel placement and the stock full-health Chief capture are authenticated in tick 1499.

## Stock measurements

Tick 1533 pairs each screenshot with actor HP sampled immediately before and after capture. The samples agree on HP, maximum HP and selection in each frame below. The private reference copy was driven through the ordinary selection and combat controls.

| Actor | Selection | Capture | HP | Palette step |
| --- | --- | --- | ---: | ---: |
| WhiteElf | Single | `stock-a/white-full` | 200/200 | 0 |
| WhiteElf | Single | `stock-a/white-fight-09` | 176/200 | 4 |
| WhiteElf | Single | `stock-a/white-fight-13` | 152/200 | 8 |
| WhiteElf | Single | `stock-a/white-post` | 104/200 | 15 |
| WhiteElf | Single | `stock-b/critical-15` | 32/200 | 27 |
| WhiteElf | Group | `stock-a/group-full` | 200/200 | 0 |
| WhiteElf | Group | `stock-a/group-hurt` | 104/200 | 15 |
| Deca | Single | `stock-heal/deca-full` | 1,000/1,000 | 0 |
| Deca | Single | `stock-heal/deca-cast-08` | 900/1,000 | 4 |
| Deca | Single | `stock-heal/deca-heal-end-13` | 730/1,000 | 9 |
| Deca | Single | `stock-heal/deca-heal-end-14` | 955/1,000 | 2 |

The large portrait call site at `0x46f897` and the group call site at `0x4701f9` both compute `31 - floor(31 * HP / MaxHP)` from the actor's live HP. The shared indexed portrait renderer selects the palette at `0x4726af`. The palette builder at `0x486760` adds one 5-bit red level per step and saturates at 31. Green and blue stay fixed. A single red overlay or a few health bands could explain a pair of screenshots. The two call sites and the four distinct measured damage steps support the 32-step additive palette. Reading current HP at both draw sites also predicts the tint will recede when HP rises.

For the large WhiteElf art, all 880 sampled pixels in the same interior crop match that red calculation at each of the four damage levels. For the group art, all 380 sampled pixels match after aligning the WhiteElf's changed grid slot by 41 pixels vertically. These crops exclude level and frame overlays. In the Demon campaign, Deca's spell and subsequent fight reduced his HP, and killing a wild creature restored it from 730 to 955. All 880 sampled pixels in his portrait follow the same red rule as HP rises. Stock group frames at critical and recovering HP and a stock return to full HP remain unobserved. The lane receipt includes crop coordinates, SHA-256 values, and paired actor samples.

## OpenPW behavior and focused check

The selection card and group icons tint the existing portrait sprites at draw time using the actor's current `IHealth`. The implementation uses the stock step calculation and scales the increment to the existing 8-bit premultiplied colors, clamping red to alpha. At full HP the original sprite is returned. The same widget sizing and positioning, layout values, and health and mana bar logic apply.

Run the SelectionPanel probe against the staged mod and engine with its four usual arguments (engine, mod search paths, support, and logs), followed by `--portrait-health`. The probe checks the real widget sprite delegate on both selection modes before the next UI tick. It checks full HP, 52%, 16%, recovery to 52%, and full recovery, with a healthy teammate as a control. The Null platform regression seeds a CPU atlas pixel so its color assertions exercise actual red changes. Add `--capture-portraits` for the windowed renderer, which checks pixels from the real assets and saves ten screenshots while the probe applies damage and healing through `IHealth`. The full commands and hashes are in the lane receipt. The windowed check uses controlled health changes within a campaign world.

The windowed probe matched the expected tint for every sampled source sprite pixel. The large screenshot crop also matched exactly at each state. The group screenshot crop had a one-column sampling difference at damaged HP in 17 pixels out of 1,054. Every other sampled group pixel matched the red increment with fixed green and blue. Both healed crops matched their full-health images exactly, and the healthy teammate's crop was identical when the WhiteElf reached critical HP.
