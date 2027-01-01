# OPW-61 campaign story checks

I compared the English and Russian conversions against the handlers in
`mods/pw/scripts/campaign.lua`. Both use the same zero-based trigger
indices and arguments below. Dialogue durations vary by edition.

## Item 4

The human plays Primitive in P10 and P11. Each map places Kalma under
an allied campaign bot. P10 assigns Unit291 at (68,142) to Demon2 and
team 0. Triggers 5 and 6 move that team through locations 1 and 0.
Trigger 7 checks its arrival and cuts the camera to location 3.
P11 assigns Unit591 at (163,102) to Demon7 and team 4. Trigger 15 uses
action 20 to reveal sight around that team's first actor. Trigger 16
checks team **0** entering location **4**, independently of team 4.
These scenes give no evidence for adding a human summon order.

## Item 9

Condition 14 checks whether a team member enters a rectangle. It does
not consult the neutral object in that rectangle. In three maps, the
centre of the object's cell lies inside a team destination.

| Mission | Static item | Trigger | Handler |
| --- | --- | --- | --- |
| D02 | 16 | 1 | Team 0 enters location 0 and starts dialogue. |
| P07 | 14 | 19 | Team 0 enters location 0 and starts dialogue. |
| T12 | 14 | 4 | Team 0 enters location 2 and requests victory. Trigger 12 waits for pending victory. |
| E05 | 19 | 8 | When team 1 has no living members, action 2 creates item **22** at location 2. |

In P11 trigger 13, action 2 creates item 18 at location 4 when the
counter equals 3. Only those two action-2 spawns register the proximity
callback in these six scripts. None references a named Ground actor.
I found no reason to change [static item handling](OPW-60-obi.md).
These data checks do not prove original movement timing, visibility,
collection effects or outcomes during live play.

## Reproduction

Run against fresh conversions using the same archive edition.

```powershell
rtk python -B tools/tests/check_campaign_obi.py D:/PW/game-src/Jw2_06.trc --maps .runtime/OPW-60/game-src/maps
rtk python -B tools/tests/check_campaign_obi.py D:/PW/ru-game/Jw2_06.trc --maps .runtime/OPW-60/ru-game/maps
```

Both runs passed 48 maps, 27 linked items and the six story checks.
In memory, I changed the P10 team member, P11 sight team, E05 item ID
and T12 destination in separate trials. The checker rejected all four.
