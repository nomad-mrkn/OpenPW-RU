# OPW-32 power recipient in OpenPW

This records the pre-rebase candidate and its reference evidence. Wave 1 now
uses upstream's strongest-eligible-actor rule for the power command. The
downstream input fixture checks the clicked, dragged or recalled primary
directly and uses one-actor selections for score changes.

Tick 997 is based on OpenPW `c2dd5d33f07277decfb08d78d06b9bbf8de18729`
and effective OpenRA `a539bcd57def6eab4319c2a34c46635d46a57fd3-opw7.1-opw6.697`.
It uses the tick 922 and 934 authenticated reference observations. The
coordinator's `docs/re/opw32-primary-selection-reference.md` and
`docs/re/opw32-equal-score-recall.md` describe the original input and runtime
evidence.

The OpenRA interaction controller handles point and box selection on left
release. Its same-type branch retains the clicked actor locally and passes only
membership to `Selection.Combine`. The player layout now installs an OpenPW
controller in that same input slot. It carries the click through the existing
controller and supplies the same-type membership on Ctrl-click. Shift-click
keeps the previous primary during the observed group assembly. The layout also
installs the engine's control-group hotkeys, which were defined in the mod's
hotkey manifest. The OpenPW control-group trait uses the base recall before
ranking the recalled membership. It inherits the existing save payload.

The original could have used the first actor in current selection order, the
saved primary, or the largest stat sum. The two opposite Ctrl-click targets
have identical membership. The changed-score drag and recall and the reversed
equal-score saves support choosing the largest current sum on box selection
and recall, then keeping the first actor in chain order on ties. Power submits
the chosen actor ID in the existing order and the order still validates that
actor at resolution.

The OpenPW score uses maximum health, maximum mana, attack, armor,
and current mana from the current actor traits. The sixth original term at
actor `+0x7fef30` was zero for the observed actors. Its meaning and nonzero
behavior are unknown. The converted map encodes some placed maximum HP as a
rounded damage ratio, so the exact original placed stat is unavailable from the
live engine health trait. The fixture checks the original recipient and the
`+100` current and maximum HP delta on the pinned OpenPW units. The starting
chief has 700 HP in the fixture versus 300 in the reference. The east and west
fighters each start at 160 HP and score 195 in OpenPW versus 150 HP and 185 in
the reference. Two worker power commands preserve the observed recall reversal
with OpenPW scores 710 and 495 instead of 710 and 485.

The fixture binds slots `16240`, `59392`, `25984`, and `17168` to converted
`Unit35`, `Unit128`, `Unit56`, and `Unit37` by type and initial map cell. Their
OpenPW actor IDs are `332`, `334`, `398`, and `399`, which preserve their
relative order in the reference actor chain. The tie break uses ascending
OpenPW actor ID. The reference chain order for dynamically created actors and
other placements remains unverified. Modifier-assisted boxes, off-screen
same-type membership, and selection capacity also remain outside the checked
reference sample.
