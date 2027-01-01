# OPW-67q. Automatic Cure, Kelpa and idle acquisition

## Inputs and evidence

REA identified the English x86 Pw.exe. SHA-256 for the two images:

- EN `11d6729432c10e7b3b9a286de383023c8796a3ef64902bf0b0464ca47f6639f5`
- RU `15c94cd5d377117983c564b0d1767a29528cd15a75731ee7abcb42b74c52f1d8`

I compared pefile mapped images at base 0x400000. These half-open VA
intervals matched byte for byte. The instruction references use EN.

| Start | End | Subject |
| --- | --- | --- |
| 0x457730 | 0x4578a9 | Passive Cure |
| 0x457920 | 0x457995 | Attack result |
| 0x457ac3 | 0x457cc4 | Contact and target validity |
| 0x458c53 | 0x458ddf | Acquisition |
| 0x459510 | 0x4595a5 | Distance and range helpers |
| 0x45d7c8 | 0x45d94e | Approach and attack dispatch |

## 5. Automatic Cure

Spells.cs already checks wounded living allies, orders by ascending
CurePriority, then ActorID, and retains a valid manual preference.
At 0x45778a unsigned JBE skips an equal or worse candidate. The new
unit-ai-test puts an earlier RedElf (priority 50) at 96 px, a more
injured RedElf closer, a nearby wounded Wizard (75), and
another RedElf outside range. The first eligible fighter heals first.

Two discrepancies limit the static claim in OPW-66n. At 0x4577fc the
scan reads 0x6773e4. Unicorn slot 21 has **160** there in both archives.
Its +0x1b0 and +0x1b4 values are 96. The existing 96 px spell boundary
and [fractional checks](OPW-61-combat.md) stay in place pending a live
check of scan versus cast range. Also 0x45777d indexes with EDX scaled
by four, unlike the plain offset at 0x458d90. The raw +0x1c0 values alone
do not establish every passive runtime lookup. No change to slot reuse,
simultaneous Unicorn order or selection-to-heal timing. ActorID preserves
initial placement order but later list insertion remains unverified.

## 6. Kelpa

CHR 54 uses weapon 31. In both Jw2_12 copies its file +0x14c is zero
and +0x154 is 23. At 0x457b43 only a nonzero reach selector jumps to
0x457bf7. Movement class 1 (House) passes the mask and does not force
that jump. The zero path doubles Kelpa's rectangle, adds one victim
rectangle and rejects only strict gaps at 0x457bcf..0x457bf3.
PwRectangleArmament.Origins and InBounds implement those inclusive edges.

The [House interval](OPW-64c-melee-contact.md) for Kelpa is
[−63, 113] × [−51, 73] px relative to the corner. Both tests now reject
(−80, 16) despite lying inside a 160 px circle. Unit AI also confirms
(112, 16) hits without movement. Existing direct building orders still
route to the footprint. Only House has building bounds for Hold.

0x459527 selects the **attacker's** +0x1b4 for target movement class 3
and +0x1b0 otherwise, plus the attacker type/player adjustment at
0xe5e0e0. These are not per-building victim radii. Using Kelpa's 160
against House would bypass the verified zero branch.

## 7. Acquisition and pursuit

0x458c71 calls 0x459591 for CHR +0x19c. At 0x458ce5 equality passes.
0x459510 returns max axis plus q, where q is floor(min axis / 4).
ECX now holds q. The addition at 0x458ceb therefore scores max + 2q,
not candidate X plus distance. The best value starts at UINT_MAX.
0x458d96 compares best against candidate and JB skips the candidate
when best is smaller. **Lower numeric priority wins.** Equal priority
uses the smaller score and exact equality permits replacement. See
[the existing Hold implementation](OPW-64c-melee-contact.md).
General AutoTarget relationship ranking and its circular geometry remain
approximations. This change ports the axial limits only.

Faction attackers now use the CHR cell counts already used by PwHunter
(default 8, overrides 5–12). Soldier acquires at 8 and ignores 9.
Powerman keeps 6 for AutoTarget and 8 for Hunt. Applying 8 to both broke
the six-attacker 135-tick group check because AutoTarget also serves
attack-move. Separate idle and moving policy needs evidence. Wild,
plant and campaign-specific policies remain outside this faction scan.

State 4 at 0x45d89d calls 0x457920. Target bit 0x4 at 0x457cb4 sets
carry and leads to a rescan at 0x45d8b1. Other contact errors can also
set carry at 0x457948. A valid gap can return to approach at 0x45d901.
No distance leash follows from this path. No pursuit cutoff added.

## Decoded fields in pixels

The PE supplies field addresses. Values come from [Jw2_09](../formats/chr.md).
For each nonempty manifest slot, read signed little-endian 32-bit values
at +0x19c, +0x1b0, +0x1b4, +0x1c0 and +0x1a0 and compare by slot.
All 119 records agree across EN and RU. Grouped by the first three fields:

| CHR slots | 0x6773e4 scan | 0x6773f8 non-air | 0x6773fc air |
| --- | ---: | ---: | ---: |
| 24, 41, 52, 132, 133, 134, 135, 136, 137, 138, 148 | 0 | 0 | 0 |
| 106 | 64 | 32 | 32 |
| 32, 50, 67, 76 | 160 | 32 | 32 |
| 21 | 160 | 96 | 96 |
| 16 | 160 | 128 | 128 |
| 0, 69, 71, 74 | 192 | 32 | 32 |
| 23 | 192 | 192 | 192 |
| 80 | 224 | 0 | 0 |
| 19, 33, 34, 48, 59 | 224 | 32 | 32 |
| 68 | 224 | 128 | 128 |
| 49, 54 | 224 | 160 | 160 |
| 36 | 224 | 192 | 192 |
| 55 | 244 | 0 | 0 |
| 79, 98, 100, 101, 102, 103, 104, 105, 114, 116, 117, 118, 119, 120, 121, 122, 130, 146, 149, 150, 151, 153 | 256 | 0 | 0 |
| 1, 10, 35, 60, 61, 65, 66, 72, 73, 75 | 256 | 32 | 32 |
| 2 | 256 | 160 | 160 |
| 17 | 256 | 192 | 192 |
| 18, 40 | 256 | 224 | 224 |
| 3, 11, 12 | 256 | 256 | 256 |
| 9, 20 | 288 | 32 | 32 |
| 4 | 288 | 192 | 0 |
| 37 | 288 | 192 | 192 |
| 13, 58 | 288 | 224 | 224 |
| 38 | 288 | 256 | 256 |
| 22, 51, 77, 78, 152, 164 | 320 | 0 | 0 |
| 26 | 320 | 0 | 224 |
| 85 | 320 | 32 | 0 |
| 14, 64, 70, 81 | 320 | 32 | 32 |
| 39, 83 | 320 | 160 | 160 |
| 7, 56 | 320 | 192 | 192 |
| 27, 84, 162 | 320 | 224 | 224 |
| 160, 161, 163 | 320 | 256 | 256 |
| 115 | 320 | 288 | 288 |
| 44 | 352 | 32 | 32 |
| 43, 57 | 352 | 192 | 192 |
| 8 | 352 | 224 | 224 |
| 99, 131, 147 | 352 | 288 | 288 |
| 25, 53 | 352 | 320 | 320 |
| 5, 96, 112, 128, 144 | 384 | 0 | 0 |
| 6 | 384 | 352 | 352 |
| 42 | 384 | 416 | 416 |

## Checks and rollback

Git Bash 5.3.20, private engine copy under .runtime/q/engine linked as
engine. DOTNET_ROOT selects the local SDK. GAME_EN points at the original
EN folder. The en support Content junction points to the new conversion
under engine/Support and ru to the converted v0.7.5-RU Standard Content.
Run from the repository root with those inputs.

```bash
set -euo pipefail
root=$(rtk cygpath -m "$PWD")
export ENGINE_DIR="$root/engine" MOD_SEARCH_PATHS="$root/mods,$root/engine/mods"
export SDL_VIDEODRIVER=dummy SDL_AUDIODRIVER=dummy
rtk "$DOTNET_ROOT/dotnet.exe" build OpenPW.sln -c Debug
rtk "$DOTNET_ROOT/dotnet.exe" engine/bin/OpenRA.Utility.dll pw --install-assets "$GAME_EN" --out "$root/engine/Support/Content/pw"
rtk "$DOTNET_ROOT/dotnet.exe" engine/bin/OpenRA.Utility.dll pw --check-yaml
for locale in en ru; do
    export OPENPW_UI_LOCALE="$locale"
    for map in combat-test unit-ai-test; do
        rtk "$DOTNET_ROOT/dotnet.exe" engine/bin/OpenRA.dll Game.Mod=pw \
            Engine.EngineDir="$root/engine" Engine.SupportDir="$root/.runtime/q/$locale" \
            Engine.ModSearchPaths="$root/mods,$root/engine/mods" Launch.Map="$map" \
            Launch.Seed=45 Game.Platform=Null Launch.Uncapped=true Game.FetchNews=false \
            Game.EnableDiscordService=false Debug.CheckVersion=false Server.AdvertiseOnline=false \
            Server.AdvertiseOnLocalNetwork=false Server.DiscoverNatDevices=false \
            Server.EnableGeoIP=false Server.QueryMapRepository=false Game.AllowDownloading=false \
            Debug.SendSystemInformation=false
    done
done
rtk git diff --check
```

Debug exited 0 with 291 warnings and 0 errors. Conversion exited 0
(`Done in 109,0 s.`). YAML exited 0 with 109 `Testing map:` lines.
The diff check produced no diagnostics. All final map runs exited 0.

| Content | Map | Checks passed | World tick | Sync hash |
| --- | --- | ---: | ---: | ---: |
| EN | combat-test | 516 | 2335 | 650101007 |
| RU | combat-test | 516 | 2335 | 650101007 |
| EN | unit-ai-test | 166 | 4375 | -793006164 |
| RU | unit-ai-test | 166 | 4375 | -793006164 |

Intermediate runs used the same commands. RU combat failed two checks
at 2110 / 883726695. Keeping Powerman at six restored group engagement.
EN combat then failed only Powerhouse damage (45 instead of 10) at
2335 / 1187576269. Isolating that pair on Melee and MeleeFoe restored
10 without moving either actor or relaxing damage or timing. Both
intermediate unit AI runs passed at 4375 / -793006164. The first YAML
run exited 1 with 136 mock update errors while files had CRLF. Restoring
repository LF fixed them.

Revert this commit to restore the previous scan policy and tests. No
engine patch, asset change or save migration is required.
