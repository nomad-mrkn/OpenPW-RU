# OpenPW-RU

A community, open-source RTS built on the [OpenRA](https://www.openra.net) engine and the OpenRA Mod SDK,
forked from [iakraptis/OpenPW](https://github.com/iakraptis/OpenPW) and extended with a Russian localization.
Its gameplay design follows the classic 2001 RTS **Primitive Wars** (Arxel Tribe, Wizard Soft). The engine is
downloaded automatically by the first build, from the fork
[iakraptis/OpenRA](https://github.com/iakraptis/OpenRA) (branch `headless-rl`: upstream OpenRA `bleed` plus engine
fixes, pinned by commit in `mod.config`).

This repository contains only the project authors' own code, rules and documentation. No third-party game
files are included or distributed. As with OpenRA and the classic C&C titles, players point the bundled asset
installer at their own legally purchased copy of the original game, and the art, sounds, terrain and maps are
converted locally on the player's machine. All development, testing and behavior comparisons in this project
are performed by the owner against that same lawfully installed local copy.

## Original Game Description

Primitive Wars (also known as Jurassic War II) is a 2001 real-time strategy (RTS). Set on the fictional Primitive Island, it blends prehistoric dinosaur combat with high-fantasy elements. Playable Factions: Players choose from four distinct races. Primitives (Humans), Elves, Tyranos (mutant dinosaurs), and Demons.

## Status

Skirmish is playable with all four races, against other players or the AI:

- **Primitive**, **Tyrano**, **Demon** and **Elf**, each with its units, buildings, research and the race's own
  mechanics: the Primitive Blacksmith's items and the Chief, Tyrano merging and disguise, Demon kill points, and
  the Elves' and Demons' spells;
- the 17 original multiplayer maps, with their terrain, berry bushes and wild dinosaurs, plus (6) Dino Hunting
  Fixed, a copy of Dino Hunting without the original's walkable cliffs and stray water;
- levels, invisibility and detection as in the original, plus meat and hunting with a smarter algorithm;
- each race's original interface bar, with a lettered Menu button in the race's style, and the original main menu;
- the original music, by race;
- Modern AI with no resource cheating.

Each of the four campaigns has 12 missions with dialogue, triggers and computer players following the original
AI scripts. Winning a mission opens the next one. Campaign balance still needs playtesting.

OpenPW saves victories in `pw-campaign.yaml` in the OpenRA support folder. If another instance holds the profile
lock for two seconds, OpenPW writes the new victory to a separate `pw-campaign.yaml.*.pending` file. Reopen
the campaign list after the other instance closes to merge those victories. Before moving your progress,
close all instances and copy the profile and any pending files together. Portable installations use `game/Support`.

The decoded file formats are documented in [docs/formats/](docs/formats/), the game rules recovered from the
original in [docs/game/](docs/game/).

## Installing

Download the `.exe` installer or portable `.zip` from the [latest OpenPW-RU release](https://github.com/nomad-mrkn/OpenPW-RU/releases/latest).
Extract the portable build to its own folder. It keeps settings and converted files in `game/Support`.
On first launch OpenPW asks for your copy of Primitive Wars and converts its art, sounds, music and maps,
which takes a minute or two. Give it the folder the game is installed in, or a folder you copied the files of the CD
into (the one holding the `Jw2_*.trc` files); it looks in the usual places first. The original game files are not
included.

## Releasing

Push a tag such as `v0.1` (`git tag v0.1 && git push origin v0.1`): the `Windows release` workflow
(`.github/workflows/release-windows.yml`) builds the installer and the portable zip with
`packaging/windows/package-windows.ps1` and publishes them as a GitHub Release. Run the workflow by hand (Actions >
Windows release > Run workflow) to only build them as a downloadable artifact. Locally:
`powershell -ExecutionPolicy Bypass -File packaging\windows\package-windows.ps1 -Tag v0.1 -OutputDir dist` (NSIS
needed for the installer; `-NoInstaller` for the zip alone).

## Building and running

Requires the .NET 10 SDK and Git. Before the first build, place
`MP3Sharp.1.0.5-opw7.1.nupkg` from the OpenPW dependency distribution in
`.runtime/nuget/feed/`. NuGet uses that feed for the downstream engine's
exact MP3Sharp reference. See the [MP3Sharp distribution notes](packaging/mp3sharp/README.md).

```
make.cmd all          # fetch the engine into ./engine and build (Linux/macOS: make)
install-assets.cmd [PATH TO PRIMITIVE WARS]
                      # convert your copy of the game into the mod's content folder (./install-assets.sh)
launch-game.cmd       # start the mod (Linux/macOS: ./launch-game.sh)
make.cmd test         # YAML and lint checks
make.cmd check        # C# style checks
python run_tests.py   # the test suite: Lua test maps run headless (--only map1,map2 for some)
```


Set `OPENPW_UI_LOCALE=ru` before launching OpenPW to use Russian main-menu labels
and selected in-game translations. For example, run
`$env:OPENPW_UI_LOCALE = 'ru'` in PowerShell before `./launch-game.cmd`, or run
`OPENPW_UI_LOCALE=ru ./launch-game.sh` on Linux or macOS. English is the default
and supplies any messages missing from the Russian catalog.

Russian campaign conversion imports the briefing bitmap font and its palette
from the player's installation into local OpenPW content. For existing
content, rerun `install-assets.cmd [PATH TO PRIMITIVE WARS]` to enable the
bitmap face. Briefings use the bundled FreeSans faces when the local bitmap
font or palette is unavailable.

## License

GPLv3, see [COPYING](COPYING). Primitive Wars and its assets belong to their respective owners.

The fonts in `OpenRA.Mods.Pw/AssetInstaller/Fonts/` (Caesar Dressing, Metal Mania, Uncial Antiqua, Pirata One) are
under the SIL Open Font License, whose text is beside each font.
