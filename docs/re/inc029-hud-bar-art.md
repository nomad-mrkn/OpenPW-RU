# INC-029 race HUD art

The focused check requires each campaign to render its own installed bar, including the shelf, selection and command backgrounds, radar frame, and idle and pressed utility buttons. The same samples must fail against the flat-fill baseline at `fb2ebf281874ec2bfd0aa69c663451e117ebd1b9`, with identical layout bounds. A separate two-client multiplayer lobby checks that the Demon host shows Demon art when the Elf guest joins and both mark themselves ready.

## Source and placement

`Chrome.ExportInterfaceBars` reads `Jw2_02.trc` in eight-entry blocks starting at 306, 314, 322 and 330 for Primitive, Elf, Tyrano and Demon. Each block contains a palette, `Intfbg.spr`, then released and pressed frames for Menu, Allies and Messages. The installer decodes each bar into the upper-left corner of a padded PNG, with the green surround transparent. `chrome/bar-<race>-buttons.png` holds the six original button frames. The RU archive SHA-256 is `fccbee9b7ce12f4970c592974dcc3d0ba54a9fd7fdae457e156d510196cf2224`. The lane receipt records all installed sheet hashes against the retained conversion pins.

One placement would anchor the whole 800-pixel strip at its original size. The release decision requires fitting three source crops into the accepted full-width shelf and raised radar. The source split at x=310 and x=462 encloses the radar artwork and separates it from the two lower wings. The source coordinates below are half-open and exclude the PNG padding.

| Race | Left shelf | Raised radar | Right shelf |
| --- | --- | --- | --- |
| Primitive | x 0–310, y 56–161 | x 310–462, y 0–161 | x 462–800, y 56–161 |
| Elf | x 0–310, y 56–164 | x 310–462, y 0–164 | x 462–800, y 56–164 |
| Tyrano | x 0–310, y 68–179 | x 310–462, y 0–179 | x 462–800, y 68–179 |
| Demon | x 0–310, y 30–148 | x 310–462, y 0–148 | x 462–800, y 30–148 |

The radar crop fills `RaisedBounds`. The side crops fill the two remaining spans of `ShelfBounds`, each with its own x and y scale. The live minimap draws in `RadarArea`. The existing button regions in `chrome.yaml` stretch into their current hit rectangles. The campaign objective can blink Menu using its pressed frame. The HUD uses the local player's `Faction.InternalName` in both campaign and multiplayer. Primitive is the fallback when the HUD has no registered local faction.

## Capture and compare

Use the dispatch's authenticated lane-local inputs and private copies of the pinned tick 1638 baseline and fixed portable. The receipt gives the exact mod and startup-hook build commands and records each binary used by the captures. The fixed portable overlays the compiled mod DLL, `chrome.yaml`, and `ingame-player.yaml` on the baseline. Each OpenPW process gets its own support, profile, log and temporary paths. Use a new capture directory for every run.

```powershell
$lane = (Get-Item .runtime).Target[0] + '/inc029-hud-bar-art-1640'
$py = 'D:/PW/primitive-wars-goal/.venv/Scripts/python.exe'
$hook = "$lane/build/hook/Inc029HudArt.dll"
$out = "$lane/paired-candidate"
foreach ($kind in @('baseline', 'fixed')) {
    foreach ($race in @('primitive', 'elf', 'tyrano', 'demon')) {
        & $py -B "$lane/run_locked.py" Desktop "paired-$kind-$race" 65 $py -B `
            tools/tests/Inc029HudArt/capture.py "$lane/$kind/OpenPW/game" $hook "$out/$kind/$race" $race
        if ($LASTEXITCODE) { throw "Capture failed for $kind $race" }
    }
}
& $py -B "$lane/run_locked.py" Desktop paired-pvp 65 $py -B `
    tools/tests/Inc029HudArt/capture.py "$lane/fixed/OpenPW/game" $hook "$out/fixed/pvp" pvp
if ($LASTEXITCODE) { throw 'PvP capture failed' }
& $py -B tools/tests/Inc029HudArt/check_frames.py $out "$lane/fixed/OpenPW/game/Support/Content/pw/chrome"
```

The stock lane uses the existing `launch_windowed.py --parallel` and stock operator recipe copied into ignored runtime. Its 41-file stock inventory is from `D:/PW/game-src`. The stock reference is English, and the candidate uses the pinned RU conversion. The retained tick 1499 P01 selected frame is pinned by SHA-256 `321dd27bede3f6a0e994f7183a7015aa9c571d552a4ba4f1a38ff73c5fc3acdb`. `stock-oracle` holds fresh 800×600 stock frames and `launch.json` for each run. The stock launcher authenticates the source inventory and DirectDraw wrapper and writes only a disposable copy. The stock operator targets the owned window using `PostMessageW` under `Local\PWDesktop1446`.

```powershell
$env:GAME_SRC_DIR = 'D:/PW/game-src'
foreach ($name in @('APPDATA', 'LOCALAPPDATA', 'USERPROFILE', 'TEMP', 'TMP')) {
    $dir = "$lane/stock-profile/$name"
    New-Item -ItemType Directory -Path $dir -Force | Out-Null
    [Environment]::SetEnvironmentVariable($name, $dir)
}
foreach ($race in @('primitive', 'elf', 'tyrano', 'demon')) {
    $select = if ($race -eq 'primitive') { @('674', '370') } else { @() }
    & $py -B "$lane/run_locked.py" Desktop "paired-stock-$race" 65 $py -B `
        "$lane/capture_stock.py" "paired-stock-$race" $race @select
    if ($LASTEXITCODE) { throw "Stock capture failed for $race" }
}
```

The stock input sequence enters Single Player, Campaign, and then the tribe at x=642 and y=180/270/350/435 for P01/E01/T01/D01. Start is at (402, 568). For P01 HP and mana, the stock operator selects the chief at (674, 370). Use `stock-idle.png` as the stock pre-selection frame for each named run. Compare the stock HUD at its own bottom-aligned 800-pixel frame and the candidate at the rectangles in `bounds.json`. The focused byte check fits the original pixels to each destination with bilinear point sampling and compares opaque interior pixels, away from the live minimap and button overlays. Keep whole-frame PNGs and SHA-256s to bind the pixel comparison to each capture.

The `Opw40Hud` probe on the fixed DLL checks full, drained and partially depleted mana, HP changes, commands, left and right minimap input, and attack and training notices at 1280×720 and 1920×1080. The Primitive and Elf campaign captures also include a selected caster with visible HP, mana and commands. The candidate campaign captures use an injected transient attack notice for a stable screenshot. The PvP guest runs with the pinned Null renderer and verifies both lobby selections and its own faction in the live world. The host supplies the PvP framebuffer.
