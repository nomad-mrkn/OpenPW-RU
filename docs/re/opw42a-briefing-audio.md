# OPW-42a campaign narration selection

The published v0.6-RU baseline is commit `30e8a8a773247a17054ae8db1b7584d89f951cfa`, tree `223bb0d94d1415b0552e5e2407a38740b9a84576`, with OpenRA `c544bb8307000ad8d9c5e4ae5647cba2297ab933` and engine version suffix `-opw7.1-opw6.697`. The local receipt binds both source editions, the published portable archive, the SDK, the engine archive, the build and the playback traces by SHA-256.

## Original selection

The hypothesis was that the narration belonged to the requested act because the archive group begins with a filename for that act. The other interpretation was that the game loads the scenario first and uses its active act for both tracks. In the authenticated executables, the scenario reader at `0x466fd1` requests member `4 + 128 * requestedAct + 32 * group` from `JW2_06.TRC`. It stores the first little-endian dword of that member as the active zero-based act. The briefing call at `0x467026` reads member `128 * activeAct + 32 * group`. The ending call at `0x46707e` reads the next member. The group order is Primitive, Elf, Tyrano, Demon. The pinned RU and EN executables agree in the relevant code ranges.

For Elf IX, the request uses act 8 and scenario member 1060. Both editions store act 11 there, so the briefing uses member 1440 (`E12_S.MP3`) and the ending uses 1441 (`E12_E.MP3`). The published converter chose 1056 and 1057. The converter now chooses the narration names only after reading the active act. All 48 independent ordinal lookups per edition checked the names and their uniqueness. The change affects the intro and outro assets of Elf IX. Map geometry, scenario text and race-music configuration use the existing export path.

The pinned task snapshot records earlier coordinator replays of the New menu bindings and save reachability. The Elf IX intervention observed the active act change from 8 to 11. The observed win sequence then reached the index-12 exit. The Elf X and XI audit rows describe source selection if those entries are requested. The candidate uses `Launch.Map` to exercise each mission through the normal asset and playback paths.

## Playback and byte boundaries

Stock first-mission samples in both editions used ordinary menu input on authenticated, disposable copies. The observer linked the archive and ordinal at `0x4871a0` to Miles stream open, start and close. Each start occurred before briefing display and the same stream closed on Continue. The race start tune opened separately from `JW2_15.TRC`, at `13 + group`, and stayed open across Continue. The candidate starts the race tune after briefing dismissal. The probe records positive playback position, the actual selected music key, and a digest of the compressed bytes opened through the mounted sound file system.

The stock stream length matches the uncompressed TRC member span for each pair. All four English first-mission spans match the candidate byte for byte. In Russian, Primitive I matches the whole span. Every other Russian intro in the audit begins with a 417-byte zero slot. The four paired Russian MP3 payloads match byte for byte after applying the established decoder compatibility rule. The audit records both digests and reports the Russian raw-span check as blocked. [OPW-12a decoder evidence](opw12-campaign-mp3.md)

## Coordinator replay

Use the combined build's private portable `game` directory and a disposable support profile. Mount the full converted content at `$support/Content/pw` and set `$content` to that path. The candidate probe takes the desktop mutex and sends Escape and Close to its own window. Run the following from the repository root. The audit can take multiple `--playback` roots for playback in batches.

```powershell
& $python -B tools/tests/BriefingAudio/run_candidate.py --dotnet $dotnet --game $game --support $support --output $playback primitive-01 elf-01 tyrano-01 demon-01 elf-09
& $python -B -m tools.tests.BriefingAudio.audit --edition ru --source $ruSource --content $content --game $game --playback $playback --output $audit
```

For an ending regression, copy the converted content to a separate support profile and append this trigger to its `Content/pw/maps/elf-09/mission.lua`. It schedules a quick victory after briefing dismissal. The production campaign script then plays its own map-defined ending track. Keep the original conversion and fixture hashes in the replay receipt.

```lua
Mission.Triggers = {
	[0] = {
		Name = "Audio fixture",
		Condition = { Type = 1, 120, 0, 0, 0 },
		Action = { Type = 3, 0, 0, 0, 0, 0 },
	},
}
```

Run `run_candidate.py` against the fixture profile with `--expect-ending elf-09`, and pass that playback root to the audit with `--ending-playback`. The audit checks the ending selection against the original outro digest after the same intro and race-music checks.

To replay against the retained stock observations, pass their directory with `--stock` and use the matching source edition. The audit requires all 48 mission rows, candidate briefing playback for every row, and a raw-byte pairing in each race for `OPW42_BRIEFING_AUDIO_PAIRED PASS`. The Russian command exits with a blocked raw-span result after saving the complete comparison. The audit records source, conversion and playback coverage per mission. Original intro playback covers the four stock samples in each edition. The remaining original intros and all original outros are resolved by the executable selector and archive directory.
