# OPW-55 campaign endings and statistics

On 2026-12-31 we tested the changes after [OPW-54](OPW-54-campaign-results.md)
on `candidate-075`. This report separates the behavior of the two local editions
from the results of test hooks in OpenPW. For installation and rollback, see
[Local import](skirmish-and-intro.md#local-import).

## What a player sees

A victory shows a battlefield plaque, a scrolling recap when the mission has
one, then a table. Elf II omits the recap in both editions. A defeat goes from
the plaque to the table. On the table, Continue follows the campaign route.
Escape opens the in-game menu. The port also keeps Space as a shortcut.

| Request and outcome | Clip on the 16-entry disc | Destination |
| --- | --- | --- |
| Win VI | VI | VII |
| Lose VII | VI | Retry VII |
| Win Elf IX | Elf XII | Single Player |
| Lose Elf IX | None | Elf XII briefing |
| Win XII | XII | Single Player |
| Lose XII | None | Retry XII |

At `0x46668e` and `0x4666b0` the original increments the active selector only
on victory. Both outcomes reach the lookup at `0x456b94`. This explains the
VI clip on a VII loss. Missing media does not change the destination. See
[the disc layout](../formats/trc.md#campaign-result-lookup).

We checked all 48 request records in each edition. Elf IX alone selects
another stage. Its opening text comes from member 1060. The illustrations,
voice, map, players, AI, script, objective, initial scores and recap follow
XII. The converter writes `ActiveStage: 12` only for that redirect. With older
maps the port uses the folder number. Only the Elf IX mission UID changed in
each edition. Keep a copy of the old profile and build for earlier recordings.

The Russian menu catalog recognizes the new English UID. The menu verifies the
opening and the active objective separately. It checks the exact English
objective against the digest in the mod catalog before using the approved XII
translation. An edited map cannot supply that approval.

OpenPW credits the mission folder that the player wins. Winning IX opens X.
In a separate Russian test we started with VIII won, forced a loss in IX
and forced a win in the XII retry. The test hook recorded the XII win.
We verified that the profile listed VIII and XII and that X stayed locked.
The unlock rule still permits IX after VIII. We did not check the IX button
in that test or capture a playthrough of the original Elf IX ending.

## Input, timing and rendering

The old widget could accept Continue during the objective delay, before
`World.IsGameOver`. The transition then failed. The game now waits for the
finished world before showing the pages. A fresh press can advance the plaque
or table at once. The recap accepts input after 80 ms. Enter and C show the
pressed image on the first two pages until more than 200 ms have elapsed.
Held keys cannot skip a new briefing. Private skirmishes keep their 800 ms
delay. The original input queue before the first recap poll remains unverified.

At 800 × 600 the original starts the first row at y = 481, advances one pixel
per 80 ms and spaces rows 23 pixels apart. The bottom of the clip is y = 465.
The code at `0x466ca4` checks for the terminator before the lower-bound test
at `0x466cf7`. The final text row stops at y = 465 minus 23 times the number
of blank rows before `@`. The converter stores that count separately because
Fluent strips trailing blank lines. A story without a terminator, an old
import and an opening briefing keep the earlier clock. OpenPW computes travel
from elapsed time. The original can skip steps under load, so these checks
do not establish frame-by-frame synchronization.

* We verified 47 nonempty recaps per edition against the active scenario,
  including the alternate language from `--recap-source`. All 875 body lines
  fit within 600 pixels. With no second installation the primary text remains
  available. The supplemental import does not replace voice tracks. The
  converter records the source language even if the primary font or palette
  is missing. This lets the player use the other edition's complete recap.
* In Demon I the English recap ends after seven blank lines. Its last glyph
  reaches y = 320. Sixteen blank lines move the Russian story out of view.
  We checked 28 samples across four hidden SDL sessions with unedited imports.
  We set the page clock before drawing. The first row matched the original
  at 1.6, 2 and 12 seconds. At 7 seconds OpenPW drew it at y = 394 and the
  original capture showed y = 393. The original timestamps start at Escape,
  so the recordings cannot isolate input latency. At the final stop the text
  masks matched outside the cursor for both native and paired imports.
* The score screen uses `Continue.mnt` and half-intensity shadows.
  On Demon I we supplied identical numbers and
  maxima for an image comparison. At 800 × 600 the native and paired images
  matched in RGB. Against the original we saw zero RGB565 differences outside
  the cursor rectangle (x 399–429, y 299–329). We also compared opaque plaque,
  title and button pixels on Demon I victory and Primitive I defeat. These
  comparisons test drawing. They do not validate independently earned totals.

## Score rules and regression cases

The original leaves the simulation at `0x456ace`. OpenRA can still process
deliveries during the victory cue and the delay before GameOver. The port
captures the rows at the accepted cue for the last required objective, or
at the outcome notification if no such cue occurred. The snapshot covers
all players and their rank. Live play, optional cues and replay handling
retain their own state.

In Primitive X we forced the outcome at tick 275 and let the economy run.
An AI delivery raised its live total from 130,412 to 130,436. The previous
table included the extra 24 berries. Both corrected outcomes retained 130,412.
Separate checks covered a 37-berry delivery, reopening the widget, an optional
cue, invalid indices and save restoration. A Tyrano I menu regression caught
the late delivery on both outcomes in both locales before the fix.

[Campaign result order](../formats/campaign.md#campaign-result-order) specifies
the two ledgers. The reader validates all eight slots and uses the scenario's
limit before sorting. Empty slots can affect ties. A row with zero production
can contribute to the bar maxima before the widget hides it.

| Request | Slot limit | Visible rows at the start |
| --- | ---: | ---: |
| Demon I | 4 | 2 |
| Demon II | 4 | 3 |
| Demon XII | 2 | 2 |
| Primitive IV | 3 | 3 |

The other 44 requests use eight slots. In Demon VII, slots 3 and 4 have 700
points each. The visible order is 7, 2, 1, 3, 4 on victory and 2, 1, 4, 3, 7 on
defeat. The original compares all index pairs and swaps whole records at
`0x4127ef–0x412b34`. A stable sort gives a different answer. Original Demon I
screens confirm two rows. We inferred the limits for Demon XII and Primitive IV
from their data and the code, without original screenshots.

| Event | Evidence and expected change |
| --- | --- |
| Rise Death and Fake | Creation at `0x478fe8` and `0x4792b2` credits the caster's owner. Three zombies and a copy moved production from 8 to 12 and total from 9,200 to 9,700 in a Demon I probe. |
| Fake expiry | On Primitive IV, a copy raised Elf production from 13 to 14 and total from 15,350 to 15,550. The normal timer expired at the end of tick 1,920. Lost rose by one. No extra points or kill followed. |
| Resurrection | The original restores a record at `0x4793c5`. The probe confirmed no extra production credit. |
| Script action 19 | The handler at `0x405e2b–0x406024` edits existing records. In private Elf II and Primitive IV scripts we advanced the transfer trigger. Changing type and owner for 30 units or transferring five unicorns left all eight fields unchanged at that instant. |
| Rooted plant | A forced kill of the same Demon Flower in Elf VII gave the attacker's owner one razing. Elf gained 200 with a Red Elf. Demon5 gained 350 with a Dark Bat. No other row changed. |

The spell probes called the creation methods directly. The timer check used
the ordinary lifetime. The plant test supplied an attacker directly. These
checks do not exercise targeting, mana, all item transformations or merges.

## Verification and reproduction

Use private support directories, a matching patched engine and .NET 10. The
source checks used the local English executable with SHA-256
`11d6729432c10e7b3b9a286de383023c8796a3ef64902bf0b0464ca47f6639f5`
and the Russian executable with SHA-256
`15c94cd5d377117983c564b0d1767a29528cd15a75731ee7abcb42b74c52f1d8`.
The addresses above refer to the English executable.

1. Build the mod, utility and Null platform. From the built repository root
   run the synthetic converter and crawl tests below. Set `DOTNET_ROOT` to
   your SDK directory. The converter suite skips without its root variable.
2. Follow [BriefingLocale](../../tools/tests/BriefingLocale/README.md) with
   English maps from single and paired imports. Expect 623 checks without
   maps, 1,103 with one set and 1,583 with two.
3. Run [CampaignResults](../../tools/tests/CampaignResults/README.md) for
   both outcomes and [CampaignRoutes](../../tools/tests/CampaignRoutes/README.md)
   for the next world. Use a new profile for each route. The route hook writes
   progress on a forced win.
4. For a natural check, launch Tyrano I with seed 45 and finish the mission
   by moving the party. For a loss, let Primitive IX run without orders.
   Check both Continue and Escape on the table.

```powershell
$env:OPENPW_CAMPAIGN_CONVERTER_ROOT = (Get-Location).Path
rtk python -B -m pytest -q tools/test_campaign_text.py
rtk dotnet run --project tools/tests/BriefingReveal -c Release
```

We ran all 35 synthetic conversion cases. The missing-font case failed with
English source material before the fix. We compared the single and paired
imports in both languages before and after that change. All 2,730 content
files matched byte for byte, including 48 `map.yaml` and 48 `map.ftl` files
in each import. We excluded the install manifests and audio decode receipts.
The Russian import still warns about the existing `campaign-select.yaml`
difference. We did not regenerate that file.

The Release run before the final importer-only fix passed all 30 Null test
maps at seed 45. Against OPW-54, 29 produced the same final tick and sync
hash. The wall-clock test `event-announcements-test` ended at a different
tick with a different hash. Its 38 successful Lua checks matched in order.
The results hook covered 96 distinct mission and language pairs. We forced
both outcomes in each process and checked 192 tables with 856 visible rows,
94 recaps, four score snapshot checks and 208 input checks. Four separate
Tyrano I processes covered the options menu on both outcomes and languages.
These tests do not represent 192 campaign playthroughs.

We exercised 192 combinations of edition, request and outcome against the
route function. Twenty-six selected a clip. After the font fix we rebuilt
Release and verified six transitions in separate Null processes. We tested
Elf IX victory, Elf IX defeat and Primitive VII defeat in each language.
The hook supplied the outcome and wrote progress on victory. Null skipped
video playback.

Separate hidden playback checks
on earlier builds covered the eight clips and the Elf IX redirect in each
language using the local 16-entry disc. We sampled five points per channel.
A separate OpenAL warning (`0xa003`) occurred with a short silent buffer.
The samples passed, but they cannot rule out a glitch between samples.
We did not test playback from another disc layout.

In hidden Russian SDL sessions before the last crawl adjustment, Tyrano I
won with 16 movement orders. The profile recorded only Tyrano I and Continue
opened II. Primitive IX lost without orders and retried IX without a new win.
A forced English Primitive VII loss retried VII. Each route showed a single
next briefing. A direct launch with outstanding first-run prompts can still
end at Main after the prompts. The normal campaign selector path completes
those prompts first.
