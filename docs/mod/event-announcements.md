# Event announcements

OpenPW plays short, head-relative cues for the local player's completed research, finished construction,
trained units and units or buildings under attack. The cues use the player's locally converted English audio.

| Event | Primitive Wars evidence | OpenPW binding |
| --- | --- | --- |
| Research completed | D: the local-owner branch calls the race-indexed player at `Pw.exe` `0x462849`. Primitive I played `JW2_05.TRC` entry 29 as the Sanctuary committed its upgrade. | A newly researched queue item plays `ui-29.wav` through `ui-32.wav` for Primitive, Elf, Tyrano and Demon, respectively. Applying an upgrade directly is silent. |
| Construction completed | D: the local builder's completion path calls `0x462680`. The Primitive I BuildMan's House completion queued its group 8 sample with zero pan and distance. | The released builder uses its `Built` voice pool independently of its ongoing work and order acknowledgements. |
| Unit trained | D: after successful allocation, the local-owner branch calls `0x4625cf`. Primitive I queued the BuildMan's group 7 sample 43 at original tick 271. | The `Trained` pool plays when the queue's unit enters the world. The order can start while the exit is blocked. Scripted production and units without a `Trained` clip are silent. |
| Under attack | C: `JW2_05.TRC` entries 9 through 16 hold two warning samples per faction. The original warning follows minimap marker admission and shares one ten-second wall-clock delay across units and buildings. | **Mod change**. Positive damage to an in-map actor owned by the local player can trigger `Speech/BaseAttack` when the attacker has a different owner. The audio gate is shared across units and buildings and runs independently of marker admission. |

The training sample could have been an order acknowledgement or a completion cue. The successful-allocation
branch and observed sample timing support completion. OpenRA queues the actor creation and production notification
in one frame-end task. OpenPW brackets that task so a scripted spawn or a spawn from another queue on the same actor
can occur in the same frame without playing the training cue.

The `audio` install stage converts the research clips and attack pairs from `JW2_05.TRC`. The `units` stage converts
the builder and training clips from `JW2_09.TRC`. With previously converted assets, rerun the `units` stage to add
the group 7 WAVs to the local content directory.

The `event-announcements-test` map checks what reaches the sound backend alongside the world state. It covers order
start, a blocked exit and same-tick spawns, research applied through and outside a queue, local and remote construction,
damage filters, and cooldown expiry. The test compares played PCM to the locally converted WAVs and checks that
the cues are head-relative.
