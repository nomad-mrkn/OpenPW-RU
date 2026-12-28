# Mission trigger comparisons

[44 input pairs and event streams](trigger_conditions.csv) cover missions 02–12
of all four campaigns. Each row pairs a registered external route with a direct
OpenPW launch. The external seed is unknown. The EN, seed 45, idle and W6000
fields describe the OpenPW control. They do not fill gaps on the external side.

## External evidence

43 routes lack an event trace. Tyrano 02 has an opening observation only. The
full external comparison remains **0/44**. Unknown events must not count as
zero events or as matching traces.

**EXT-TYRANO-02 · partial, prior visible discrepancy.** In the EN recording
after an ordinary victory, four transmissions precede a camera change. In the
direct OpenPW run trigger 5 completes at t1. Triggers 0–3 finish at t150,
330, 501 and 692. Trigger 4 requests a camera change at t692 after trigger 3.
Action types 1 and 0 in campaign.lua confirm the order. The recorded durations
149, 180, 171 and 191 account for the four endpoints from t1.
The old OpenPW capture lacks captions in 19 sampled frames (015–016, 037–041,
063–066, 087–094) and shows different framing. See fix4-20261226/missions/T02.md.
No external trigger IDs, matched seed or current rendered frames establish
timing or framing equivalence. Recheck visible continuity on equal entry paths
before changing the dialogue timer.

## OpenPW controls

The phase75 **idle** logs and the installed v0.7.2-RU logs agree on ordered
IDs in 44/44 missions. Of 650 declared triggers, the runs log 301 completions
on each side. 35 timestamps change in five missions. In 39 missions the event
stream including time matches, and in 37 the end tick also matches. Both sets
contain 39 time limits and five campaign losses. A time limit is an observation
boundary, not a successful mission. W denotes world ticks, t denotes campaign
ticks. The log may report the final trigger after the loss.

The 298 completions from v0.7.1 agree with the phase75 mixed-policy logs.
That run used orders on five maps. The last two columns preserve this separate
control. Do not compare those five ordered runs to idle losses.

### Internal discrepancy cards

All cards below remain open for attribution. For each changed trigger, condition
17 in mods/pw/scripts/campaign.lua tests whether a team has no living in-world
members. The team probe reports zero on the new firing tick in all five cases.
Each probe retains the direct event sequence, end tick and sync hash. This
locates the first divergence in team survival. It does not establish a faulty
trigger timer or a discrepancy against an external trace.

| Card | First difference, phase75 to v0.7.2 | Check before changing code |
|---|---|---|
| INT-PRIMITIVE-04 | Team 1 empty, trigger 10 loss t2736 to 2827 | Compare the last surviving member and attack order. Exclude the cover run. |
| INT-PRIMITIVE-07 | Team 1 empty, trigger 3 camera t535 to 572 | Trace the last death and the independent trigger 14 chain. |
| INT-PRIMITIVE-08 | Team 1 empty, trigger 1 camera t79 to 80 | Check the final hit against the two-world-tick condition poll. |
| INT-PRIMITIVE-09 | Team 0 empty, trigger 3 camera t327 to 319. Loss t2408 to 2400 | Compare the team wipe before the timer chain. Exclude the south run. |
| INT-TYRANO-12 | Team 0 empty, trigger 1 loss t2172 to 2159 | Check survival of the last member without guard orders. |
| INT-ELF-03 | Same events, loss W3606 to W4686 | Compare remaining local actors at W3606 without scatter orders. |
| INT-ELF-10 | Same events, loss W4920 to W4912 | Check the last local actor at W4912 without local orders. |

## Verification

Run `python tools/tests/RecordedAudit/triggers.py PATH_TO_RUNTIME PATH_TO_OPENPW_MAPS`
with the coordinator .runtime directory and the v0.7.2 OpenPW Support/Content/pw/maps
directory. The checker reads phase75/triggers.csv under fix4-20261226, the actual
idle logs, release-0.7.1-20261228/validation/W6000.csv and its hashed logs,
and tech-deep-072/{direct,team}/<mission>-en-45-6000/stdout.log.
Use --write only to regenerate the CSV after reviewing a baseline change.

To repeat the team checks append tools/tests/RecordedAudit/team.lua to a
private copy of the OpenPW campaign script and run the five changed missions
under the same conditions. Preserve direct controls and isolate support, log
and replay folders per run. No reference executable is needed.
