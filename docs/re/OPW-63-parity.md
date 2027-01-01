# OPW-63. Hunter saves, Hold targeting and Medium expansion

This follows [OPW-62](OPW-62-parity.md) on revision `36a2049`.

## Changes and limits

- [Campaign hunting](OPW-63-route.md). The bot queues one party order.
  During execution the handler checks recruits and assigns both route legs.
  In the two W99 scenarios the activity starts three ticks earlier than
  before. The handler chooses prey at execution time. In a local PW mission
  with a pending party and save, the engine keeps the immediate queue until
  the next network frame. Other immediate requests in that batch can wait
  too. The W129 pause stayed on the same frame as the no-save control.
- [Hold targeting](OPW-63-melee.md). Equal-priority mobile targets of the
  same type and owner without a cloak trait use the measured distance score
  on explicit Hold. Actor ID approximates creation order. Mixed types still
  use the engine ranking. In the mixed control Tyranos chose a nearer
  Tyranos over an older Giant despite equal scores of 96. Confirm the
  original mixed-type choice before extending this rule.
- [Medium expansion](OPW-63-expansion.md). Standard Medium no longer
  requests a second base on a timer. A map can opt in. The original 10%
  setting remains unresolved.

## Combined verification

I built the private Release engine with both new patches. The build had
one existing CS9107 warning in `PwDevilArmament.cs`. YAML validation covered
109 maps. All 30 English test maps passed with seed 45. Seven additional
English runs and eight Russian runs passed. Each Russian run matched the
English tick and sync hash on seed 45. After the comment edits I reran
both locales of bot-medium-test and got 11 checks at W2950, hash −1064677397.

I compared eight pairs with [BotSaveCadence](../../tools/tests/BotSaveCadence/README.md).
The 7,246 matching observations include paused frames.

| Scenario | Pairs | Samples per pair |
| --- | ---: | ---: |
| Campaign | 1 | 347 |
| Training across both fixtures, including seed 17 | 3 | 1,307 |
| Assault | 1 | 1,607 |
| Hunt at W128, W132 and W135 | 3 | 457 |

These are offline Null checks. They do not establish desktop or multiplayer
behavior. I applied and reversed the seven related patches and compared all
ten affected engine files byte for byte. To roll back, revert the corresponding
source and setup changes and rebuild from the pinned engine. To restore only
the previous Medium timer, set `ExpansionDelay: 13500` on its base builder.
