# OPW-39 Devil ordered ground-attack range

The tick 1065 comparison on OpenPW `fe3e771f` recorded the Devil starting to move at a
`(160, 160)` reference-pixel offset. Its Euclidean distance exceeds 224. The original
ordered comparator at `0x459510` uses the longer axis plus the integer quarter of the
shorter, which gives 200. The unsigned branch at `0x457C2B` admits equality. The
tick 1039 receipt verifies the cutoff of 224 with the observed zero modifier, and tick
1040 integrates that evidence at `a01f6d5d`. [Tick 1065 comparison](../../../../primitive-wars-goal/.runtime/coordinator/tick1065-20261204/opw39-devil-openpw-comparison-replay.json) · [Tick 1039 reference replay](../../../../primitive-wars-goal/.runtime/coordinator/tick1039-20261204/opw39-devil-range-replay.json) · [Tick 1040 matrix integration](../../../../primitive-wars-goal/.runtime/coordinator/tick1040-20261204/opw39-matrix-integration.json)

The comparison equates the candidate combat center with the original CHR rectangle
center for mobile ground targets. One original pixel is 32 WDist units. OpenPW
keeps subpixel precision on the longer axis to preserve its axial cutoff. It rounds
the shorter axis's contribution down to whole original pixels, as the integer
comparator does. Quantizing both axes first would also match the integer-pixel
fixture and would shift the OpenPW axial boundary by up to 31 WDist. The retained
evidence covers integer offsets and the observed base range modifier.

`PwMeleeAttack.GetAttackActivity` passes an ordinary actor-target order to
`MeleeAttack`. Its range check controls whether it queues the existing move-to-target
activity. The child OpenRA `Attack.TickAttack` and `Armament.CanFire` each check
Euclidean range independently. The Devil's armament adapts those checks within the
ordered attack tick when the two metrics disagree. It supplies the nearest
Euclidean cutoff with the same result for that tick's target, while the engine
handles facing, weapon validity, and firing against the actual target. The
configured Apocalypse range and modifiers supply the cutoff. The local rule
selects ordinary direct orders on mobile ground actors. [OpenPW activity](../../OpenRA.Mods.Pw/Activities/MeleeAttack.cs) · [Devil armament](../../OpenRA.Mods.Pw/Traits/Attack/PwDevilArmament.cs)

The focused headless Lua test reuses the authenticated map and stationary
Velociraptor setup. Its outside control is `(224, 32)`, which has the same
Euclidean distance as `(160, 160)` and an original comparator value of 232.
Both admitted cases fired three times from their start position, dealing 150
damage each time with 82 OpenRA ticks between hits. The outside control moved
before its first hit. The result covers the ordered range gate in this fixture.
Matched pursuit, initial impact timing, and original live equality remain open.
[Lua regression](../../tools/opw39-devil-diagonal-fix-1069/test.lua) · [Focused receipt](../../.runtime/opw39-devil-diagonal-fix-1069/trial-3/focused.json)

Run the retained local harness with a fresh trial name. It authenticates the
tick 1065 files, stages the new Lua test, rebuilds OpenPW against the pinned
portable's OpenRA assemblies, and launches the changed build headlessly.

```powershell
& D:/PW/primitive-wars-goal/.venv/Scripts/python.exe -B .runtime/opw39-devil-diagonal-fix-1069/run_focused.py trial-new
```
