# OPW-21 world-sprite prototype

The check requires identical rasterized silhouette and anchor pixels for the
18×14 and 36×28 versions of one synthetic sprite at the same camera. The
36×28 candidate must resolve alternating one-pixel stripes in the final
320×240 frame. A stock-engine capture with the same 36×28 texture controls
for detail that survives the existing compositor.

OpenRA's `Sprite.Bounds` identifies atlas texels and `Sprite.Size` gives the
quad's logical dimensions. The existing constructor's `scale` argument
sets the latter independently of the UVs. The prototype uses a scale of
`0.5` for the 2× texture and keeps the sprite offset in logical pixels.
Changing only the texture and scale preserves projected geometry but still
rasterizes to the stock world buffer at one sample per world pixel. Sampling
twice in the world pass preserves the additional texels before compositing.

The opt-in `Graphics.HighResolutionWorldRendering` setting uses two samples
per world pixel when the output is exactly twice the viewport on both axes
and those samples fit the existing world framebuffer. This prototype targets
sprite worlds with no depth buffer or custom world renderers. The world
projection, camera offset, compositor sampling rectangle and world scissor
use the same sample density. The validation scope is a fixed camera, one
RGBA atlas sprite and nested world scissors. Live GUI acceptance belongs to
the operator.

## Replay

Place the pinned engine ZIP at `.runtime/opw21-stage3a-rendering-803/engine.zip`
and a Windows x64 .NET 10 SDK at
`.runtime/opw21-stage3a-rendering-803/sdk/`. The check verifies the ZIP
against `mod.config` before extraction. It restores to the lane's `nuget/`
cache. Supply the published `OpenRA-Eluant 1.0.23-opw6.697` package via an
existing lane cache or `--feed` pointing to a lane-local NuGet feed.
The test uses Pillow from the shared Python environment.

```powershell
& D:/PW/primitive-wars-goal/.venv/Scripts/python.exe tools/world-sprite-smoke/check.py
```

The runner builds stock and candidate OpenRA from the verified archive with
the two existing engine patches. A fixture-only SDL flag keeps both windows
hidden from creation. The harness supplies grid dimensions directly to
`WorldRenderer` without creating a map or actors. It loads the authored
fixture into an OpenRA atlas, renders via `SpriteRenderable` and
`WorldSpriteRenderer`, runs the normal world-to-screen compositor and
reads the resulting pixels with `Renderer.SaveScreenshot`.

The lane's `delivery.json` records the build and capture commands, renderer,
source and output hashes, and pixel measurements. Screenshots, fixture PNGs
and raw logs are in the linked replay directory.
