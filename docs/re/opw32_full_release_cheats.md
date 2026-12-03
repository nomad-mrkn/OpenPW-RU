# OPW-32 original message commands

The candidate notes below describe the original OPW-32 delivery. Wave 1
adopts upstream PR #78 and its follow-up at `fd6c6c4`. The upstream
`cheat-test` and `cheat-campaign-*` maps cover the public command behavior.
The pinned executable-table check below remains applicable. The private
building unlock has its own downstream acceptance fixture.

The tick 875 owner list maps to 17 distinct entries in the `Pw.exe` message-command table. The executable SHA-256 is `11d6729432c10e7b3b9a286de383023c8796a3ef64902bf0b0464ca47f6639f5`. OPW-27 traced the original Enter/message-box path and observed the berry grant live. This lane reused that trace and inspected the executable and archive data locally. The retained Ghidra project at `codex-units-table/.runtime/t2.1/project` was unavailable. The static evidence came from PE section reads, Capstone disassembly, absolute-address cross-references, and `Jw2_06.trc` record names.

## Input and dispatch

Press Enter to open the message box, enter the phrase exactly as shown, and press Enter again. `0x473877` takes a NUL-terminated buffer at `0x669285`. It computes the byte length and the sum of each byte XOR the remaining length, including that byte. It scans 34 pairs at `0x6690d8` and jumps through the corresponding slot at `0x6691e8`.

| Input | Length | Sum | Slot | Branch |
|---|---:|---:|---:|---:|
| `eat berry berry.` | 16 | 1606 | 32 | `0x473afb` |
| `i got a power.` | 14 | 1266 | 33 | `0x473b0d` |
| `where am i ?` | 12 | 1049 | 18 | `0x4738cb` |
| `skip the scenario.` | 18 | 1797 | 17 | `0x4738b8` |
| `show ending story.` | 18 | 1796 | 31 | `0x473ad1` |
| `go stage #1` | 11 | 902 | 19 | `0x4738d9` |
| `go stage #2` | 11 | 905 | 20 | `0x473903` |
| `go stage #3` | 11 | 904 | 21 | `0x47392d` |
| `go stage #4` | 11 | 907 | 22 | `0x473957` |
| `go stage #5` | 11 | 906 | 23 | `0x473981` |
| `go stage #6` | 11 | 909 | 24 | `0x4739ab` |
| `go stage #7` | 11 | 908 | 25 | `0x4739d5` |
| `go stage #8` | 11 | 911 | 26 | `0x4739ff` |
| `go stage #9` | 11 | 910 | 27 | `0x473a29` |
| `go stage #10` | 12 | 958 | 28 | `0x473a53` |
| `go stage #11` | 12 | 957 | 29 | `0x473a7d` |
| `go stage #12` | 12 | 960 | 30 | `0x473aa7` |

All 17 owner spellings match their branch uniquely within the table. Uppercasing or changing punctuation changes these keys. The executable stores signatures, so different strings can collide. OpenPW accepts only the confirmed literal inputs, including the space before `?` and the unpadded stage numbers. On success the dispatcher returns with carry set and the caller closes the box at `0x4737fe` without sending the text or displaying a cheat confirmation. When the dispatcher returns clear carry, the caller can continue through `0x4737a6`, the ordinary message path. The power branch can reject a missing or foreign selection. Jump and ending branches can reject when `0x5607f0 == 1`.

## Effects and interpretation

- **Berries.** Index 32 adds `0x2710` to `0x563340 + 4 * currentPlayer`, using `0x5631fc` for the index. The resource display reflects the balance. OPW-27 established the live result.
- **Power.** The handler checks that the current selection record at `0x54abd4` is non-null and its owner at `+0x7fef0c` matches `0x5631fc`. It writes 9 at `+0x7fef5c` and adds 100 to maximum/current HP (`+0x7fef18/+0x7fef20`), attack (`+0x7fef24`), and armor (`+0x7fef28`). It adds the same amount to maximum/current mana (`+0x7fef1c/+0x7fef2c`) if maximum mana is nonzero. Damage and HUD reads independently identify those fields. `0x470090` reads the level and increments before formatting, so the displayed level is 10. Normal level gain starts at `0x458adc` and follows a different path with an effect. The cheat acts on one record even when multiple units are highlighted.
- **Reveal.** `0x4738cb` toggles `0x5676a0` and calls the 65,536-cell loop `0x467d14`. At zero the loop sets both `0x10000000` and `0x08000000` in both terrain layers for every cell and sets `0x01ff01ff` in the sight buffer. At one the loop applies those updates only to cells already marked `0x10000000`. The minimap/unit visibility paths at `0x474fef` and `0x475223` consult both flags when fog is enabled and only `0x10000000` when disabled. This supports a persistent exploration reveal followed by restored fog on the second command. The alternative interpretation, a temporary reveal that restores unexplored terrain, would require clearing the exploration bit and the command loop contains no such clear. OpenPW adds and removes a world-wide visibility source for the private player, so fog rendering and actor visibility use the normal shroud cache.
- **Skip and jump.** The winning transition sets `0x563c17 = 1` and `0x58cbb8 = 0`. The tick loop at `0x456ace` dispatches `0x456b6c`. For a normal campaign `0x466680` runs result presentation, plays the `+1` audio record indexed by race and the pre-increment stage at `0x46707e`, and increments `0x560964` at `0x4666b0`. Skip keeps the current index before that increment. Jump writes `N - 2` before the common path. For stage 1 that means an outgoing index of −1, then advancing to zero. The candidate starts stage 1 directly because there is no preceding mission asset. The game also calls `0x412230` after the transition. That routine serializes result/player data. A persistent unlock across campaign runs and campaign carryover for cheat-induced transitions need separate evidence.
- **Ending.** Index 31 sets `0x560964 = 11` before the common path. The race's stage-12 ending audio records appear as `P12_E.MP3`, `E12_E.MP3`, `T12_E.MP3`, and `D12_E.MP3` in `Jw2_06.trc`. `0x456b94` calls an image-story routine at `0x467441` indexed by the **post-increment** index and race, then `0x456b99` exits the campaign loop at index 12. OpenPW uses the converted stage-12 ending text and narration in its briefing widget, followed by the shellmap. Original result screens, post-transition image stories, timing and persistent result data need live comparison.

The selection writes distinguish four ways to choose the power target. A normal click stores the clicked actor at `0x475ca1`, and the same-type selection path at `0x475cd7` retains that actor. Control-group recall enters at `0x473228` and updates the pointer at `0x4732f3` when a selected actor has the greatest sum of fields at `+0x7fef18/+1c/+24/+28/+2c/+30`. Rectangle selection writes the pointer per accepted actor at `0x475fe6`, leaving the last accepted record primary within the 14-unit cap. Removing the primary actor from the selection can fall back to the first still-marked record at `0x476959`. The candidate takes the first actor in `world.Selection.Actors` when submitting the order and checks ownership again when resolving it. Live group-selection checks should exercise each path separately.

The pinned engine exposes selected actors as an unordered collection and passes both control-group recall and drag selection through `Selection.Combine` with `isClick` false. Matching the original primary-selection rules requires tracking how each selection was made.

## Release scope and remaining differences

The candidate uses OPW-27's private-session cutoff for synchronized orders. Recorded eligible cash, power and reveal orders reconstruct the simulation during playback or load. Starting new chats in playback and switching campaigns during playback or load are disabled. Once a private save finishes loading, new eligible commands follow the OPW-27 cutoff. A hosted game, including a one-human lobby, rejects the effects. Accepted input goes through the existing clear-before-submit message dismissal. The original handler has no cheat-specific confirmation string, so the candidate reuses the converted locale assets for the campaign story and adds no Russian catalog entries.

The pinned engine exposes a read-only `Health.MaxHP`. The candidate updates its instance backing field through reflection, following the existing `PwTransportCapacity` pattern, then uses the normal healing path. This adds exactly 100 to maximum and current HP on healthy and wounded units in the focused fixture and avoids replacing the concrete health trait used by repair. The adapter depends on the pinned engine's field layout.

The powered display and stat bonuses on OpenPW actor replacements have not been verified. Jump and skip select the next map in the current tribe using installed previews. They leave ordinary campaign win tracking untouched. The presentation uses the existing briefing frame and converted text and narration. Its visual layout, narration playback and dismissal are coordinator live checks.

The lane runtime contains the opt-in `opw32-health-api.engine-proposal.diff` and its `opw32-health-api.mod-proposal.diff` call site. The drafts show how the engine could expose a supported HP API in a future integration. Both passed `git apply --check` against their respective sources. They need a build and health fixture before any engine pin change.

## Reproduce the static check

Set `GAME_SRC_DIR` to the installed original and run `python -B -m pytest -q -p no:cacheprovider tools/tests/ReleaseCheats/test_original_dispatch.py`. The check pins the executable, reads its PE section table, maps the two virtual addresses to file offsets, and checks all 17 signatures, slot numbers, branch targets and case/punctuation controls. The lane runtime has the Capstone and cross-reference scripts and textual output. No original executable or archive is included.

## Coordinator oracle request

- Hook `0x473877`, `0x4737a6` and `0x4737fe` (preferred image base `0x400000`). Record submitted bytes, carry on dispatcher return, message close and all visible or audible feedback. Include a plain chat control and one case or punctuation control per command shape.
- At `0x473b0d` and return `0x473b67`, record the selection pointer, owner, level, HP, attack, armor and mana offsets listed above. Enter the phrase twice with a wounded mana unit, then test single-click, same-type, control-group and drag-box selections, a foreign selection and no selection. Capture the portrait and any visual/sound effect.
- At `0x4738cb` and `0x467d14` return, record `0x5676a0`, both flags and the sight buffer at a distant cell. Capture terrain, visible enemies and minimap before entry and after each of two entries.
- At `0x456b6c`, `0x46707e`, `0x467441` and `0x456b99`, record `0x563c10`, `0x560964`, `0x58cbb8` and the resolved image/audio record. Compare stage 1 restart, a forward jump, a skip, stage 12 skip and `show ending story.` from an earlier mission. Record any result-screen choice, carryover units, campaign-menu unlock changes and ending dismissal. Compare the candidate in a real mission and check for exception logs after the session.
