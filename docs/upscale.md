# Offline 2× image upscaling

`tools/upscale.py` turns a single-frame authored image into a 2× RGBA PNG. Pillow handles the default nearest-neighbor pass and expands each source pixel into a 2×2 block. The optional Windows Real-ESRGAN pass processes RGB and uses that same nearest-neighbor expansion for source alpha.

## Run from the fork worktree

Use Python with Pillow installed. The OPW-3 replay used Python 3.14.7 and Pillow 13.0.0. Keep local output under `.runtime`.

```powershell
$py = 'D:\PW\primitive-wars-goal\.venv\Scripts\python.exe'
New-Item -ItemType Directory -Force .runtime/opw3 | Out-Null
& $py -I -B tools/upscale.py mods/pw/tilesets/test/test.png .runtime/opw3/tile-nearest.png
& $py -I -B tools/upscale.py .runtime/authored-sheet.png .runtime/opw3/sheet-nearest.png --cell-size 16 16
```

`--cell-size WIDTH HEIGHT` describes the source grid in pixels. Both values must be positive and divide the respective RGBA input dimensions. Each output cell starts at twice its source coordinates and has twice its width and height. The sheet keeps the same row and column counts. The CLI writes raster data and leaves any engine-side frame metadata to the asset author.

## Optional model pass

Use the `realesrgan-ncnn-vulkan-20220424-windows.zip` asset from Real-ESRGAN v0.2.5.0. The SHA-256 below pins the archive used in OPW-8 and OPW-3. The CLI separately checks the executable, its `vcomp140.dll` and both RealESR-AnimeVideo-v3 2× model files before inference. [Release archive](https://github.com/xinntao/Real-ESRGAN/releases/download/v0.2.5.0/realesrgan-ncnn-vulkan-20220424-windows.zip)

```powershell
$archive = '.runtime/inputs/realesrgan-ncnn-vulkan-20220424-windows.zip'
$expected = 'abc02804e17982a3be33675e4d471e91ea374e65b70167abc09e31acb412802d'
if ((Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash -ne $expected) {
    throw 'Real-ESRGAN archive SHA-256 mismatch'
}
Expand-Archive -LiteralPath $archive -DestinationPath .runtime/opw3/tool
$icd = 'C:\Program Files\Google\Chrome\Application\158.0.8127.37\vk_swiftshader_icd.json'
& $py -I -B tools/upscale.py mods/pw/tilesets/test/test.png .runtime/opw3/tile-model.png `
    --tool-dir .runtime/opw3/tool --driver $icd
```

Supply the path to an installed Vulkan ICD JSON. The command sets Vulkan selection and disables implicit layers in the inference child. Each model call uses at most two logical CPUs, OpenMP capped at two threads, `-j 1:1:1`, an inference tile size of 128 pixels and a 25-second timeout. For inspection, add `--model-work-dir .runtime/opw3/tile-work` to retain the model input and raw RGB output in a new directory. The CLI prints the child command, working directory and environment overrides.

## Reproduce the fixture checks

With the retained OPW-8 inputs in `.runtime/inputs` and its unmodified `probe.py` and `test_probe.py` in `.runtime/opw8-baseline`, run the following. The OPW-8 comparison stages the pinned tool files before the CLI replay.

```powershell
& $py -I -B .runtime/opw8-baseline/probe.py
& $py -I -B .runtime/opw8-baseline/probe.py --compare --driver $icd
& $py -I -B -m ruff check --no-cache --isolated tools/upscale.py tools/test_upscale.py `
    .runtime/opw8-baseline/probe.py .runtime/opw8-baseline/test_probe.py
$env:OPW3_SWIFTSHADER_ICD = $icd
& $py -I -B -m pytest -q -s -p no:cacheprovider --basetemp .runtime/opw3/verify `
    .runtime/opw8-baseline/test_probe.py tools/test_upscale.py
```

The replay runs both CLI modes twice on the 32×32 project test tile and a 32×32 authored sheet with four 16×16 cells. It checks each output pixel's alpha, dimensions, OPW-8 tile registration and sheet marker placement. It also checks raw RGB sheet markers and compares each generated PNG byte for byte across runs. `verification.json` and the per-run backend logs are saved under `.runtime/opw3/verify`.

## Evidence limits

Byte repeatability applies to the tested Windows environment, SwiftShader ICD, pinned model and two fixtures. Hardware Vulkan and larger atlases remain unverified. The model processes the whole sheet as one image. It does not isolate cells or add padding, so neighboring cells or black RGB under transparent source pixels can influence visible edges. OPW-3 verified placement with the existing fixture padding and did not exercise inference tile boundaries on a larger image. The checks measure dimensions, alpha, placement and repeatability. Visual quality and suitability for production assets still need review per asset.
