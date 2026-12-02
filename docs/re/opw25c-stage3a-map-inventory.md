# OPW-25c Stage 3A converted map inventory

`OPW25C_STAGE3A_MAP_INVENTORY PASS` is the tick 844 worker result.
The conversion used Stage 3A `0374281e6aad688da4c9f09b46a2fffdbbd1e0f6`
(tree `8fbe10791657b1abb45cf7f23e8f02d99095c070`) and effective OpenRA
`a539bcd57def6eab4319c2a34c46635d46a57fd3-opw7.1-opw6.697`. It used
.NET SDK `10.0.100`, the tick 823 offline feed, and all six authenticated
patches from tick 834. Each patch applied and passed its reverse check.
The Release build used `-m:4 -p:UseSharedCompilation=false`.

The integrated `OpenRA.Mods.Pw/AssetInstaller/Maps.cs` hashes to
`228c6b66092463c1705fd6305722ccf300d5342a2ada94aeb065a51bc6ba7e60`.
It includes the prior Stage 3A sprite lookup change alongside the OPW-26
per-bush initializer from `1a87cfe31664d483ae7b649aef3d41aec2a2c1c7`.
The upstream file matches the tick 836 delivery SHA-256
`1b274fdce2dd115326ec5489597440e5c9bac1472a37206ba09484b071f14d8a`.
The built `OpenRA.Mods.Pw.dll` hashes to
`19ae2dc6dff0ce0a160a5a3fdf292d261356e42bb1652486367f0c99a2f9f963`.

## Provenance and correspondence

The worker reused the OPW-25a recipe. The CLI invoked `OpenRA.Utility.exe pw
--install-assets` with an explicit output directory. The headless player-path
fixture called `PwContent.Run` with all stages, `writeYaml: false`,
`mergeManifest: false` and `testMaps: false`, as in the player installer.
The fixture exercises the conversion entry point directly. Both runs used
fresh outputs and the installed inputs pinned by tick 834.

The worker sandbox denied read access to tick 834's `run-uxdmogqu`. The
comparison used the retained OPW-25a worker run `run-nzc15htn`. Its replacement
pins, both install manifests and both full inventory documents match the
coordinator's tick 834 authenticated hashes. Every compared baseline map
and mission roster file was hashed directly and matched its authenticated
inventory record. A coordinator with access to `run-uxdmogqu` reads that run
first and performs the same byte checks.

The source decoder used the existing TRC reader. It anchored campaign maps
to scenario IDs and skirmish maps to the normalized `P_MAP` title of each
pinned container. Both output modes matched the `MAP3` lead cell at `(x,y)`
to OpenRA `(x+1,y+1)`, accounting for the one-tile border. For each lead
word it checked location, actor artwork variant and unsigned stock. It also
checked initializer count and rejected stock on other actors. The fixed
Dino Hunting copy uses the same source cells as Dino Hunting. Nine CLI-only
test and battle maps inherit bush positions and stocks from One vs One,
The X Cross or Four Ways, as specified by `TestMaps.cs`.

The campaign container in the conversion input has SHA-256
`8c102e86e6c8611b4600207ee78b9a686f8302433546e9063799cd73f52d733b`.
The OPW-26 reference campaign container has SHA-256
`57697f389d99953c30e3f431b72d94cc0f4e7fae0921f5d1e2c62218127e06b3`.
The check compared both the container-level identities and the member-level
identities. The 48 campaign `MAP3` ordinals, member bytes and stock histograms
match tick 836. Each of the 17 skirmish containers and its `MAP3` member also
match. Tick 836 supplies the source receipt and P01 fixture receipt. The
worker independently decoded the installed map cells for the new coverage
check. `source-map3.json` records both identities, ordinal, raw word and cell
for audit.

## Map inventory and stock coverage

Inventories include all files under `maps/` and `missions/` declared by the
install manifest. These conversions wrote loose map directories. The checker
also records archive package bytes and per-member hashes when an `.oramap`
or ZIP package appears, with an authored archive regression covering this.

| Mode | Map packages | Files | Baseline map inventory SHA-256 | New map inventory SHA-256 |
| --- | ---: | ---: | --- | --- |
| CLI | 75 | 559 | `7c0962ed7dd0c80c87eeb98ee7eaefc4e643cd9ddcf25e3da822145e4e367549` | `1c8f99cdc6f350e0e6f14ea3671512404cbc3e65d5f751834f4c21545ba7ef58` |
| Player | 66 | 505 | `2c97d5c570dd7c7cd42a7274961dee4fac94e705df9b51772848ef1412e0adbe` | `9f758c9f7122ca2f6c4a562714d15abe7a839847705bf8c08826a045f5d2b6c2` |

- Both modes matched all 3,261 lead bushes across 48 campaign and 17
  skirmish sources. The fixed Dino Hunting map adds 106 validated bushes
  per mode. The nine CLI-only developer maps add 370, for 3,737 checked
  initializers in CLI and 3,367 in player.
- Both modes retained their complete baseline path sets and install
  manifest hashes. CLI changed 66 `map.yaml` files and player changed 57.
  Removing exactly the `PwBerryAmount` lines recovers the tick 834 bytes
  for every changed file. The nine campaign maps without lead bushes
  retained identical definitions.
- The 66 shared maps and the campaign roster are byte-identical across
  modes. The CLI adds 54 files across its nine developer maps. The
  mode delta SHA-256 is
  `1534a301f11aab83077a1183a2e72cfe396ed144b4dc6df961129444c694836d`.
- P01 `maps/primitive-01/map.yaml` gained 16 initializers. Its SHA-256
  moved from `619c0a051f17af545073f3fed25c0465db3529d21dc040c8cce99e26602048b7`
  to `8d5a379dbb684b9d6f2d3267d12371210986df5758320498c6434d073a0c83a6`.
  The package and cell reports list all identities and deltas.

## Worker commands and coordinator replay

All paths below are relative to the tick 844 worktree. The worker's fresh
conversion, validation and evidence are in
`.runtime/opw25c-stage3a-map-inventory-844/run-h84eterd/`. The
`worker-result.json` receipt records the exact executable paths, arguments,
working directories, timeouts, build identities and logs for all 23 subprocesses.
All 23 exited `0`, including both conversions. The validation command below
also exited `0`.

```powershell
& 'D:/PW/primitive-wars-goal/.venv/Scripts/python.exe' -B .runtime/opw25c-stage3a-map-inventory-844/replay.py --converted .runtime/opw25c-stage3a-map-inventory-844/run-h84eterd --expect .runtime/opw25c-stage3a-map-inventory-844/worker-map-pins.json
```

The focused `pytest` command exited `0` with five tests. Ruff exited `0`.

```powershell
& 'D:/PW/primitive-wars-goal/.venv/Scripts/python.exe' -B -m pytest -q -p no:cacheprovider --basetemp .runtime/opw25c-stage3a-map-inventory-844/pytest tools/test_opw25c_map_inventory.py
& 'D:/PW/primitive-wars-goal/.venv/Scripts/python.exe' -B -m ruff check --no-cache tools/opw25c_map_inventory.py tools/test_opw25c_map_inventory.py
```

From the tick 844 worktree, the coordinator can replay the build, both
conversions and the complete comparison in a fresh lane-local run with one
command. It compares all map results to the worker pins, whose SHA-256 is
`3b607237e724b5e986ea9df53c4ffc865cdbb2e732be49c13730398bc6a7d96b`.
OPW-25b interactive smoke remains an independent coordinator and operator item.

```powershell
& 'D:/PW/primitive-wars-goal/.venv/Scripts/python.exe' -B .runtime/opw25c-stage3a-map-inventory-844/replay.py --expect .runtime/opw25c-stage3a-map-inventory-844/worker-map-pins.json
```
