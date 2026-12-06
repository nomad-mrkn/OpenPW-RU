# OPW-40e building unlock baseline

Published v0.5-RU already has the private cheat path. Item 9 calls for the exact
input `unlock buildings.` with its final period. The direct implementation can
use this pin after coordinating the build-palette change with OPW-40b. The two
lanes share `CommandPanelLogic.cs`. PR #78 is optional for item 9.

## Session and order

- `ingame-player.yaml` loads `LoadIngameChatLogic` before
  `PwReleaseCheatChatLogic`. The latter wraps `CHAT_TEXTFIELD.OnEnterKey` and
  passes the raw input to `PwReleaseCheats.TrySubmit`. An accepted literal
  clears the field before the original handler runs, so the box closes through
  ordinary handling and sends no chat message. A rejected input continues to
  normal chat. The pause-menu Messages history is a separate surface.
- `TrySubmit` requires `world.LocalPlayer` to be a human combatant with an
  undefined win state in a game that is still running. It rejects replay and
  save reconstruction. It issues a regular synchronized `Order` on that
  player's `PlayerActor`. The `PwReleaseCheats` resolver uses `self.Owner`, checks
  its order-ID allowlist, the `changingStage` flag and the living-game/player
  predicates, and requires the local owner outside replay. Both entry points
  call `PwPrivateCheatSession.AllowsCheats`.
- The server trait registers this process's endpoint for local campaign and
  skirmish servers and removes it on shutdown. Hosted and dedicated servers are
  multiplayer even with one human. Eligibility requires a regular world,
  exactly one non-bot client and a valid integer in the locked
  `pw-private-cheat-session` option, with the current net frame strictly past
  that value. Live play also requires the current world and a registered current
  endpoint. Replay uses the recorded option and frame. Lobby sync preserves an
  existing cutoff and otherwise uses the save's last recorded order frame or
  zero for a fresh session. A private save can reconstruct eligible orders.
  A hosted or older save opened privately gains eligibility after its recorded
  orders. Only stage changes have the extra resolver ban on replay and loading.

## Construction and progression

`Builder.Info.Types` is the worker's roster. `CommandPanelLogic.ShowBuildList`
checks the owner player's `TechTree` and affordability on that list.
`BuildAtCellOrderGenerator` issues `PwBuildAt` on the worker. Its `Builder`
resolver checks the roster, map actor definition and placement, then checks the
same owner's prerequisites before charging cash and creating the site. The
shared building template supplies a building's prerequisite only after
construction. The four worker rosters contain 39 buildings, 30 with ordinary
prerequisites. Examples are Primitive Sky House → Blacksmith, Elf Mana Hall →
Red Hall and Blue Hall, Tyrano Land Nis Dos → Land Nest and Upgrade Nest, and
Demon High Portal → Magic Den.

The campaign exporter also reads `P_UB` at `owner * 170 + type`. For a known
non-wild type with a represented race, if every owner of that race has zero,
the generated map replaces that actor's `Buildable.Prerequisites` with
`~disabled`. The exporter derives this map-wide type restriction from all
same-race owners. The
engine strips `~` for `TechTree.HasPrerequisites`; the worker palette still
checks that requirement. The campaign bot explicitly filters `~disabled`.
Campaign mission access separately follows `PwCampaignProgress.MarkWon` and
`IsOpen`.

I read “all buildings” as bypassing both building prerequisite sources for the
invoking player, including campaign entries marked `~disabled`. A narrower
reading would retain those map restrictions even with the cheat active. The
published owner wording supports the first reading because normal campaign
play keeps the existing progression in either case. The downstream override
belongs in the two worker-building checks. Keep the roster, cost, placement,
normal training and research checks, bots, mission wins and saved campaign
progression. Granting prerequisite names globally would also affect other
consumers of the player's tech tree.

The direct change needs the published `PwReleaseCheats.cs`, `Builder.cs` and
`CommandPanelLogic.cs`. Coordinate the palette call with OPW-40b before a
file-disjoint delivery can proceed. PR #78's published local head `f69f9c9a`
modifies `PwReleaseCheats.cs`, the chat wrapper and the root HUD layout. Its
private session trait and builder/palette files are outside its own delta.
The release already supports synchronized cheats and can take item 9 without
merging that PR. Plan to reconcile the resolver if integrating the PR later.
The coordinator's cheat catalog is `docs/cheats.md`. The published fork
documents its current command style in `docs/game/rules.md`.

## Reproduce

From the fork root in Bash, point the check at the retained coordinator inputs
and the read-only engine source cache used for the v0.5-RU release staging.

```bash
export OPW40_COORDINATOR_RUNTIME=D:/PW/primitive-wars-goal/.runtime/coordinator
export OPW40_ENGINE_SOURCE=D:/PW/primitive-wars-worktrees/codex-opw24-v05-hd-packaging-1352/.runtime/opw24-v05-hd-packaging-1352/src/engine
D:/PW/primitive-wars-goal/.venv/Scripts/python.exe -B -m pytest -q -p no:cacheprovider \
  tools/tests/ReleaseCheats/test_unlock_buildings_baseline.py && \
  printf '%s\n' 'OPW40_UNLOCK_BUILDINGS_BASELINE PASS'
```

The check reads Git objects, the retained input digests, and the pinned engine
source. It reuses Wave 0 for the owner requirement and the tick 840 OPW-27
receipt for historical session cases. Runtime behavior and generated mission
data are outside this source check. A downstream implementation still needs an exact
phrase and punctuation control, an owner-isolation case, save/replay cases,
and a campaign case covering normal play and an eligible player's bypass of
each prerequisite source.
