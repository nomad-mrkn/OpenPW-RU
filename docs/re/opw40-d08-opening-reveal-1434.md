# D08 opening reveal

The tick 1433 comparison on Wave 1 `61565bc3` shows the stock Elf hut
and terrain at the matching Gargoyle line (+4.755 s). The candidate
viewport is black at the same line (+4.675 s). Both radar viewports are
near the east side. The authenticated comparison and frames are in the
coordinator's `tick1433-20261207` directory.

## Mission trace

The converted D08 starts at cell (66, 74). At original tick 16, trigger
index 0 uses action 0 to center location 1 at cell (150, 53). Index 1
then uses action 20 on team 1. Its first member is the Elf BlueElf
`Unit237` at (150, 58). Index 2 starts `transmission-2` for 93 original
ticks. The Elf `Unit181` hall at (149, 50) matches the hut in the stock
frame. Later indices move the camera through the other cuts. Index 8
returns it to location 0 at (75, 69) before the two base lines.

The stock action 0 handler calls the viewport-origin routine at
`0x4709f3`. The action 20 handler at `0x406029` picks the first nonzero
team member, sets the mask at `0x58e048` to `0x18000000`, and calls
`0x4676bc`. That routine obtains the member's sight from `0x4595a5`,
converts pixels to cells, and runs a distance- and height-limited scan
through `0x467975`. The scan writes exploration and visibility bits.
The east-side radar frame alone allows either an incorrect nearby camera
center or missing sight. The action handlers and visible stock terrain
support a camera cut by action 0 followed by local sight from action 20.

The OpenPW correction applies to D08 trigger index 1. Its reveal uses
the scout's OpenRA sight range and height limit, grants the human local
visibility for the 93 original ticks of the line, and leaves exploration
after visibility expires. The OpenRA projection and full-line lifetime
are mappings. The stock scan's exact footprint, flag lifetime and
first-control timing remain unmeasured. A later stock oracle can log the
unit passed to the call at `0x4060a8`, its sight, and the flags in the
cell array at `0x58e270` around the Elf hall before the call, during the
line, after the next sight update, and on return. The shared Ghidra
project path was unavailable. The static replay used Capstone.

## Offline replay

Run from the tick 1434 worker worktree. Use a fresh `--attempt` name if
the original output directory already exists.

```powershell
& 'D:/PW/primitive-wars-goal/.venv/Scripts/python.exe' -B '.runtime/opw40-d08-opening-reveal-1434/replay.py' --attempt worker-9
```

The replay authenticates the assigned pins, runs the staged candidate
on Null with the converted D08, compiles the corrected mod against the
pinned engine, and runs the same regression again. The baseline exits 1
at the Gargoyle-line visibility assertion. The correction exits 0 with
`OPW40_D08_OPENING_REVEAL_OFFLINE PASS`. At world tick 34 it shows the
Elf building and terrain with the camera at (150, 53). At tick 628 the
camera is at (75, 69) and the Elf terrain is explored and back under
fog. Distant shroud and empty selection are checked at both points.
The Null run loads the mission directly and measures engine state.

## Windows acceptance

1. With the desktop lane free, stage a fresh corrected portable with
   isolated support and progression files that expose Demon Stage 8.
   Record its revision, mod and script hashes, locale, display mode,
   zoom, and mission options. Use Russian, fog enabled, and default
   speed.
2. From the campaign menu open Demon Stage 8 and use the normal
   briefing Continue button. Start continuous capture before Continue
   and mark its timestamp. Leave the pointer away from screen edges
   and use no manual camera pan or selection through the opening.
3. Save the pre-cut gameplay frame, the matching Gargoyle line, the
   scripted Demon base return, and the first controllable view.
   Compare the matching dialogue with the tick 1433 pair. Check that
   the Elf hut and adjacent terrain are visible, the radar viewport
   is east, the surrounding shroud remains, and the selection is
   empty. Check that the return settles over the Demon base.
4. Probe normal selection and an order after the untouched return,
   without panning. Record the first successful input and its time
   relative to Continue and the last opening line. Retain the
   capture, input log, and the view after the order. Issue
   `OPW40_D08_OPENING_REVEAL_FOCUSED PASS` once this route passes.
