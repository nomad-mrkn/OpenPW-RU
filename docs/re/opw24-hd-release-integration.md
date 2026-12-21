# OPW-24 local HD pack routing

## Provenance and compatibility

The release baseline is `v0.4-RU` at `cc6d72fb5a30ed19780568c121a5fe97a0da5d50`,
with OpenRA `a539bcd57def6eab4319c2a34c46635d46a57fd3-opw7.1-opw6.697`.
The released Windows portable supplied the utility for an offline conversion
of the local RU installation. The release converter still writes content `v1`.
Its CLI output matches all 369 player-mode producer PNG hashes.

The CLI install index has SHA-256
`ba7aa8085b0cf0aa883ba435cfea9450174692a06c914feef58bc044e9556fa5`.
The producer's player install index from converter `d8735328075a873ec023be93a895b8865e3b8ef1`
has SHA-256 `c3c25fd56d6fafda8c7f8dce59d5119db738c88402e3bf7fe2863d3fa43c84b4`.
An install-index requirement would reject this compatible CLI conversion.
The player and CLI modes generate different path sets, and the release
converter also adds training voices. The loader uses the standard PNG's
bytes as the compatibility boundary. The input pin still binds the original
player install index and inventory. [Converter provenance](opw25a-converter-repin.md)

The loader requires the raw SHA-256 of `hd/manifest.json`
(`f624e4a6ebc46be4dd4a8628a3a3b86399662a9d101b6dc620fc44f6171ca05c`) and of
`player-opw24-png-inputs.json`
(`5aeacb479424da81f20a1aba822e0de9a9a47fe7863026a6163f4fe3adee5937`).
The first pin binds the producer
(`190335d1ffcc6ec6c40dbe422e2f367ba174823c0a860b8dc688814bdf14ec4d`),
its model and runtime identities, and every output digest. The second
binds the input dimensions, layout, and source digests. Tick 1337 verified
the 369 output bytes and RGBA headers. Tick 806 verified the OPW-21
renderer and its default and 2× world passes. [OPW-21 rendering](opw21-world-sprite.md)

## Formats and loader paths

The standard converter mounts `Support/Content/pw` through `PwFileSystem`.
`PwPngSheet` delegates to OpenRA `PngSheet` with the standard stream.
With an HD pack selected, it can also read the matching 4× RGBA PNG through
`OpenRA.FileFormats.Png`. The standard sheet's `Frame[n]` metadata supplies
the packed crop and logical anchor. The loader keeps one producer texel
per 2×2 block, which matches the OPW-21 2× compositor and limits atlas
growth. `SpriteCache`, `SheetBuilder` and `DefaultSpriteSequence` carry the
texture scale so existing sequence scale, logical dimensions, and offsets
remain the same. The renderer setting applies at 2× zoom with a fitting
framebuffer, zero depth margin and no custom world renderers.

| Converted content | Count | Release route |
| --- | ---: | --- |
| Indexed-frame units, objects and effects | 206 | HD atlas when both sheet hashes match |
| Indexed-frame unit sheets over 64 Mi pixels at 4× | 14 | Standard sheet before any HD decode |
| Chrome, cursors and map-local illustrations or previews | 149 | Standard consumers and geometry |
| TRT terrain, PWT1 cells and other non-PNG data | Outside the 369 pins | Standard consumers |

The 64 Mi-pixel ceiling limits an individual 4× RGBA allocation to 256 MiB.
The 14 sheets include all five oversized outputs named in tick 1337. The
local audit lists the affected paths. The 19,929 eligible frames total
1,455,408,128 bytes of 2× RGBA pixels before atlas packing. The largest
eligible frame axis is 812 texels and fits the 2,048-texel sequence atlas.
This audit bounds the frame inputs. Full-game memory and frame timing
belong to desktop acceptance.

## Opt in and run the offline check

Set `OPENPW_HD_PACK` for the launch process to a local folder containing
`player-opw24-png-inputs.json` and `hd/manifest.json` alongside the relative
PNG tree under `hd/`. Launch with `Graphics.HighResolutionWorldRendering=True`
to enable the OPW-21 compositor when its conditions hold. An unset
`OPENPW_HD_PACK` keeps stock PNG loading. A bad manifest or input-list digest
rejects the pack at the first world-sheet lookup. A missing sheet or a sheet
digest mismatch uses the standard sheet and logs the path. Development and
verification copies stay under ignored `.runtime/` storage.

`tools/tests/HdPack/HdPackSmoke.csproj` runs against the patched OpenRA
assemblies. Set the `EngineBin` MSBuild property if the assemblies are
outside `engine/bin`. Run the resulting assembly with an empty ignored
fixture directory as its sole argument. It writes the authored sheets and
pins, exercises the normal content package alias and sequence atlas, and
checks both mismatched JSON pins, both mismatched sheet digests, the
standard route, the oversized and chrome routes, and logical dimensions.
The success marker is `OPW24_HD_RELEASE_PACK_INTEGRATION_FOCUSED PASS`.
One read-only spot check with the built mod also loaded all eight frames of
the pinned `effects/weapon-poison-arrow.png`. Its first frame used 6 × 30
atlas texels for the standard 3 × 15 logical size.

The lane's ignored `receipt.json` records the offline conversion and focused
checks. Tail integration, the final archive and installer, operator review
of a four-race HD desktop run, the full step check and publication remain
coordinator gates.

## OPW-45ac offline rebuild and current converter compatibility

Use Python 3.11 or newer. Set `OPENPW_HD_COMPONENT` to the local
`OpenPW-v0.6.1-RU-HD-component.zip` and choose a new output directory
on a volume with at least 6.2 GB free. From the checkout root, run

```powershell
rtk python tools/repack_hd.py "$env:OPENPW_HD_COMPONENT" .runtime/hd-pack
```

The script accepts the release ZIP with SHA-256
`6f384b6c95c2dd1e8a4b45726bb7004e1519467adaef4cec21b5358a8e8bf1dd`.
It checks both metadata pins above and writes only the pack. It checks
369 PNG hashes, RGBA8 headers and 4× dimensions before renaming the staged
directory. The PNGs occupy 6,186,599,955 bytes. Set `OPENPW_HD_PACK` to
the resulting directory for a local opt-in. Unset it to restore the default.

This rebuild reuses the archived GPU output. Fresh inference requires the
original `upscale_assets.py`, Real-ESRGAN x4plus and SwinIR-L realSR x4
checkpoints, SwinIR source and CUDA environment. The `pipeline` object in
`hd/manifest.json` records the identities. The ZIP contains no model weights.

On `84280d9` with wave 5, the RU player and CLI conversions matched 302
of 369 historical inputs. A disposable control restored the following two
converter blocks from `d8735328` and reproduced all 67 remaining hashes.

* `291483e0` changed `Maps.Preview` to average tile colors, sample overlay
  pieces and advance seeded grain across 256 cells per row. This accounts
  for 66 map previews. The HD loader excludes these previews.
* `e0c8dfe1` changed `Effects.Export` to preserve the Giant's bomb palette
  in flight and apply the smoke palette on impact. With the current input,
  the loader uses the standard sheet for all 21 frames of
  `effects/weapon-throw-bomb.png`. The historical HD sheet would restore the
  nearly transparent projectile. Keep the source digest check until a new
  approved render and its matching pins exist.
