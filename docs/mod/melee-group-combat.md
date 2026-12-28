# Melee group combat and attack orders

How OpenPW makes groups of melee units fight well in OpenRA: what goes wrong with the engine's stock attack, the
rules we settled on, the code that does it, and the tests that hold it in place. Written so another OpenRA mod
(OpenSYW first) can take it over. Engine: OpenRA bleed (our fork, `c544bb8`); the APIs used also exist in release-20250330,
but check the signatures named below against your engine.

## The problems

With the engine's `AttackFrontal` and its `Attack` activity, a group of melee units ordered at an enemy group fights
badly:

1. **Surrounded targets.** A melee weapon reaches only the cells around its target. When others hold every one of
   them, the engine's `Attack` gives up and the unit stands, then picks the same target again.
2. **Single file.** A group ordered at one enemy all go for the same few cells: they walk in a line and wait behind
   each other. In our test six units on one of six enemies 12 cells away took 459 ticks until the last one hit.
3. **Stopping after the first kill.** When the ordered target dies the order is over for every unit, including
   those still walking. Units beyond automatic targeting's reach stand idle while the rest fight.
4. **The Attack command stalls.** The command panel's Attack (attack-move) walks to a cell. The engine's walk ends
   when friendly units block the unit within 8 cells of that cell (`MoveTo(cell, 8)` in `AttackMove`), so a unit
   at the back can end its order 9 cells from the fight, beyond automatic targeting, and stand.
5. **Large buildings.** The engine's `Attack` walks into range with `MoveWithinRange`, which looks for cells only
   in a ring around the target's centre cell. For a 6x4 main building those are five cells along one side: the
   attackers that found them taken stood behind each other, though most of the 24 cells around it were free. In our
   test, 20 units ordered at a Demon Den never all reached it in 3000 ticks.
6. **Long blocked waits.** A locomotor waits `WaitAverage` ticks behind a blocking unit before it looks for another
   way. Our tick-rate change had doubled it to 80 (about 3 s), which left units standing behind each other.

## The rules

| Order | Spread over the enemy group | Go on to the group after a kill |
|---|---|---|
| Right click on an enemy (`AttackSource.Default`) | no: every unit goes for that enemy | no: the attack ends, automatic targeting takes over |
| The Attack command, attack-move (`AttackSource.AttackMove`) | yes | yes |
| Units' own targeting (`AttackSource.AutoTarget`) | yes | yes |
| Force attack (Ctrl) | no | no |

- **Spreading:** at most three units of a side go for one enemy (`MaxAttackersPerTarget = 3`). The next units take
  the nearest enemy of the target's group (within `SearchRadius`, 6 cells, of the target) that has fewer.
- **Going on:** when the target dies, the unit goes for the nearest enemy combatant within `SearchRadius` of where
  the target was.
- **Blocked:** a unit whose target has no free cell in reach fights the nearest enemy it can reach, or waits and
  checks again every `CheckInterval` (15 original ticks). Once a cell is free it returns to its target. This
  applies to every order, right clicks included.
- **After a right click:** when the target dies, the unit's automatic targeting picks the next enemy within its scan
  (6 cells) on its first idle tick. It needs no help: the scan interval only counts between scans, and a unit
  that was busy fighting scans at once. We measured a forced immediate scan against it and gained 1 tick.
- **Finishing the Attack command:** a unit whose attack-move ended while enemies are still within 8 cells of the
  place it was sent to attacks the nearest of them, as the Attack command does. It tries again every 15 ticks while
  idle, until no enemy is left there or it is given another order. It doesn't do this while holding its ground or
  its fire.

Why a right click doesn't spread: a player who right-clicks one enemy means that enemy, and spreading made the
group visibly ignore the order. The Attack command is the "deal with that group" order, and the AIs use it too, so
their attacks keep the group behaviour.

## The code

All of it is in `OpenRA.Mods.Pw`. Three pieces:

### 1. `PwMeleeAttack`: the attack trait (`Traits/Attack/PwMeleeAttack.cs`)

`AttackFrontal`, except that `GetAttackActivity` returns the mod's `MeleeAttack` activity for a unit that can move.
The attack source decides whether the group behaviour applies:

```csharp
public override Activity GetAttackActivity(
	Actor self, AttackSource source, in Target newTarget, bool allowMove, bool forceAttack, Color? targetLineColor = null)
{
	if (!allowMove || !self.Info.HasTraitInfo<MobileInfo>())
		return base.GetAttackActivity(self, source, newTarget, allowMove, forceAttack, targetLineColor);

	var groupWise = source != AttackSource.Default;
	return new MeleeAttack(self, this, newTarget, forceAttack, targetLineColor, info.SearchRadius, info.CheckInterval, groupWise);
}
```

YAML, on the melee template, replacing `AttackFrontal`:

```yaml
^Melee:
	PwMeleeAttack:
		FacingTolerance: 128
	AutoTarget:
		ScanRadius: 6
		InitialStance: AttackAnything
```

### 2. `MeleeAttack`: the activity (`Activities/MeleeAttack.cs`)

It doesn't attack itself: it runs the engine's `Attack` as a child, and decides what that child goes for.

- **Who is attacking whom.** The activity implements `IMeleeEngagement : IActivityInterface` with an `Engaged`
  actor, set while its child `Attack` runs. Counting the attackers of an enemy is a scan of the side's melee units:
  `other.CurrentActivity?.ActivitiesImplementing<IMeleeEngagement>().Any(m => m.Engaged == enemy)`.
  `ActivitiesImplementing<T>` needs `T : IActivityInterface`. `OnLastRun` clears `Engaged`.
- **Each check** (`Tick`), in order:
  1. The target is gone: if `groupWise` (and not a force attack), take `NextOfGroup` (nearest enemy within
     `SearchRadius` of the target's last position), else end.
  2. `CanFight(target)`: in range already, or some cell in reach of it is one the unit can stay in and enter
     (`Mobile.CanStayInCell`, `CanEnterCell`). It searches around each of the target's targetable positions
     (`Target.Positions`), not only its centre: a building is targetable at every cell it covers.
     - If so, and `groupWise`, and the target already has `MaxAttackersPerTarget` attackers: switch to
       `LeastTakenOfGroup` (nearest enemy near the target with fewer). Then, if the unit has melee reach (under 3
       cells) and isn't in reach yet, queue `mobile.MoveToTarget(self, target)` (the engine's `MoveAdjacentTo`, which
       aims for `Util.AdjacentCells`: next to any cell the target covers, a melee unit's reach on every side), and
       after it the engine's `Attack(self, target, allowMovement: true, forceAttack, color)`; set `Engaged`. Ranged
       units in the same activity skip the walk: the engine's `Attack` stops them as soon as they are in range.
     - If the child `Attack` ended while the target is still there and could be fought (no way there, say), the
       order is over, as in the engine.
  3. Otherwise (blocked): attack `NearestReachableEnemy` (within `SearchRadius` of the unit, not the target, one it
     can fight), or wait `CheckInterval` ticks.
- **Target lines and `GetTargets`** come from the child, so the player sees what each unit really goes for.

`SearchRadius` (6 cells) and `CheckInterval` (15 original ticks) are `PwMeleeAttackInfo` fields.

### 3. `PwAttackMoveFinish`: finishing the Attack command (`Traits/PwAttackMoveFinish.cs`)

The engine's `AttackMove` trait is sealed and its `AttackMoveActivity` reads it by type, so we don't replace it. A
small trait beside it watches the orders instead:

- `IResolveOrder`: an `AttackMove` or `AssaultMove` order stores the place (`order.Target.CenterPosition`). Any
  other order that isn't queued clears it.
- `INotifyIdle.TickIdle`: while a place is stored, every `RetryInterval` ticks (15 original ticks), it finds the
  nearest enemy combatant within `Radius` (8 cells) of the place that the unit's attacks can target, and queues
  `ab.GetAttackActivity(self, AttackSource.AttackMove, target, true, false)` for each active attack base. With no
  enemy left there, it clears the place. It does nothing while the stance doesn't allow moving (`AutoTarget.AllowMove`)
  or is below `AttackAnything`.
- It finds `AutoTarget` in `INotifyCreated.Created`, **not in the constructor**: when the constructor runs, the
  actor's later traits don't exist yet, `TraitOrDefault` returns null, and the trait silently does nothing. (This
  cost us a debugging round.)

YAML, wherever `AttackMove` is, and removed where it is removed:

```yaml
^Unit:
	AttackMove:
	PwAttackMoveFinish:

^Wild:
	-AttackMove:
	-PwAttackMoveFinish:
```

### 4. `PwStandToStrike`: the blow (`Traits/Attack/PwStandToStrike.cs`)

An `ISpeedModifier` of 0 from `INotifyAttack.PreparingAttack` until the armament's `FireDelay` has passed, while the unit
is still in the same activity. Without it, a unit after a target on the run walks through its blow, and
`WithInfantryBody` goes back to the walk animation at the first step: the unit glides along beside its target, which
takes damage from nothing. The longer the `FireDelay`, the plainer it shows (Twin Velocis, 20 ticks).

It costs hits on targets on the run, measured with two hunters in 340 original ticks: Powermen after a Buildman 16 as
before, Twin Velocis after a Soldier 8 of 13, Velocis after a Buildman 2 of 4. Standing for the whole attack animation
took the Powermen down to 9. Not on `^Ranged`: Soldiers would land 7 shots of 20.

### Settings outside the code

- Melee weapon range `1c512`: the 8 cells around a one-cell target, diagonals included.
- `Locomotor` `WaitAverage: 40`, `WaitSpread: 10` (the engine's defaults; about 1.4 s at our speed). Lower waits make
  head-on traffic worse: in the jam test below, 57-70 of 80 units got through with 40, 51-56 with 24 or 16, 35-38
  with 8. We kept 40.

OpenPW runs two world ticks per original tick (`PwTime.TicksPerOriginal = 2`), and `PwTime.Ticks(n)` converts. In a
mod without that, halve the tick numbers here, or keep them and expect slower checks.

## How the engine's sources reach the trait

| Source | Comes from |
|---|---|
| `AttackSource.Default` | the "Attack" order: a right click on an enemy, Lua's `actor.Attack(target)` |
| `AttackSource.AttackMove` | `AttackMoveActivity`, when its scan finds an enemy on the way |
| `AttackSource.AutoTarget` | `AutoTarget`'s idle scan and its response to being attacked |

The command panel's Attack button always gives an `AttackMove` order to a cell, even when the click is on a unit.
Our campaign and skirmish AIs order their attacks with `AttackMove` too.

## Tests

Lua test maps, run headless (`python run_tests.py --only combat-test,crowd-test`). Limits come from repeated runs,
with a margin over the current rules' worst run.

| Check | Setup | Limit (measured) |
|---|---|---|
| GroupAttack (combat-test) | 18 units sent with Attack at the middle one of 9 enemies that fight back | they kill all 9 within 900 ticks; none stands idle for more than 30 ticks meanwhile |
| GroupEngage (combat-test) | 6 units sent with Attack at one of 6 enemies 12 cells away, holding fire | all 6 hit within 135 ticks (113 every run; 153 with the old wait of 80; 459 before any of this) |
| GroupFocus (combat-test) | 6 units right-clicked onto the middle one of 5 enemies spaced 2 cells apart | none of the 4 others is hit before it dies; then each hits one of them within 50 ticks (33) |
| MeleeBlocked (combat-test) | every cell around the target held by friendly workers | the unit fights another enemy, leaves the target alone, and returns once a cell is free |
| Siege (crowd-test) | 20 units right-clicked onto an enemy Demon Den (6x4) 15 cells away | all hit it by tick 450 (340-364; never all by 3000 before the fix) |
| Brawl (crowd-test) | 30 against 30, sent with Attack | at least 760 damage by tick 150 (842-1256); by tick 1000 no unit idle within 6 cells of an enemy |
| Chase (crowd-test) | 2 Twin Velocis right-clicked onto a Buildman on the run | they stand still for every bite, its animation shows, and they land at least 6 in 340 ticks (14) |
| Jam (crowd-test) | 40 units each way through a 2-cell gap | at least 50 of 80 through by tick 3000 (57-70 with a wait of 40, 35-38 with 8) |

Pitfalls we hit writing them:

- **Lua's `AttackMove` is not the player's order.** `actor.AttackMove(cell)` queues `AttackMoveActivity` directly,
  with no order and a reach of 0 instead of 8. Traits that watch orders (like `PwAttackMoveFinish`) never see it.
  The tests give the real order through a test helper that resolves it on the actor's traits:
  `new Order("AttackMove", unit, Target.FromCell(world, cell), false)` passed to each `IResolveOrder`.
- **Neighbouring test sections.** A longer scan radius let a unit pick an enemy of another section of the test map
  and made a check take twice as long. Keep sections more than the scan radius plus a margin apart.
- **With the Attack command, automatic targeting already spreads a group.** The brawl and GroupEngage no longer tell
  apart a missing attacker cap. The cap matters for direct attacks on a group (AIs, scripts) and keeps the group
  tidy; the checks above catch larger regressions.

## Porting checklist

1. Copy `MeleeAttack.cs`, `PwMeleeAttack.cs`, `PwAttackMoveFinish.cs` and `PwStandToStrike.cs`; rename the namespace and the `Pw` prefix.
2. Replace `PwTime.Ticks(15)` with your tick count for about half a second.
3. In YAML: `PwMeleeAttack` instead of `AttackFrontal` on melee units; `PwAttackMoveFinish` next to `AttackMove`;
   `PwStandToStrike` on melee units, removed on ranged ones; melee range `1c512`; `AutoTarget` `ScanRadius` 5-6; locomotor `WaitAverage` 40.
4. If ranged units should also finish the Attack command, `PwAttackMoveFinish` works for them unchanged (it uses
   whatever attack bases the unit has).
5. Port the tests with a helper that gives the real `AttackMove` order, then measure your own limits.
