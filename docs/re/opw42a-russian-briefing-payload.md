# OPW-42a Russian briefing payload check

The stock observations bind the opener in each campaign to its complete
archive member span. The candidate observations bind the played track to
the compressed file. The owner-approved comparison treats a 417-byte
all-zero archive prefix as padding and requires byte-for-byte equality
of the complete remaining MP3 payload. An exact raw-span match also
qualifies when the payload matches. The verifier reads both files and
checks their identities against the paired observations.

The check uses the original audit's Russian archive pins, mission
selector, track mapping and playback validation. It requires a mapping
and an observed candidate playback for each of the 48 missions, plus the
four stock opener observations. The original raw-span verdict remains
available through `tools.tests.BriefingAudio.audit`.

From the combined-build checkout, set `$game` to its portable game
directory and `$content` to the converted Russian content mounted by the
playback runs. Set `$playbackRoots` to the fresh Russian playback roots
and `$stock` to the directory of authenticated Russian opener
observations. Use the configured Python interpreter and an output path
under the replay runtime directory.

```powershell
$playbackArgs = foreach ($root in $playbackRoots) { '--playback'; $root }
& $python -B -m tools.tests.BriefingAudio.audit_ru_payload --source $ruSource --content $content --game $game --stock $stock @playbackArgs --output $payloadAudit
```

Require exit 0 and `OPW42_BRIEFING_AUDIO_RU_PAYLOAD_PAIRED PASS`.
The JSON records source archive identities, mapped and observed missions,
and the four paired observations with the verified padding size.
