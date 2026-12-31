# Offscreen font measurements

From the repository root on Windows x64, run `make.cmd all` with the project's .NET 10 SDK. The test loads the built engine, its FreeType library and the two common FreeSans faces. It has no dependency on a game installation or desktop window.

```powershell
rtk dotnet build tools/tests/FontMetrics -c Release -warnaserror
rtk cmd /c "dotnet tools/tests/FontMetrics/bin/Release/net10.0/FontMetrics.dll > glyphs.csv 2> pairs.csv"
```

Check the exit code before reading either file. On success, stdout contains 903 glyph records and stderr contains 35 pair records, each with a CSV header. Each of seven roles reads its current size and ascender from `mods/pw/mod.chrome.yaml`. The test renders each glyph at scale 1 and checks that its advance agrees with `SpriteFont.Measure`. It hashes the complete alpha plane, then crops pixels above 155 to tight bounds and hashes a row-major mask of 0 and 1 bytes.

Run `rtk dotnet tools/tests/FontMetrics/bin/Release/net10.0/FontMetrics.dll --scores` to check the seven Russian result headings and Continue button against the column and frame widths. The probe reads the actual Russian strings and measures the same fonts as the widget at five combinations of window size and display scale.

The pair delta equals the measured width of the pair minus the sum of both isolated widths. The HUD widget adds locale-specific spacing when it draws counters. Compare the observed pitch on screenshots separately. This test does not measure widget placement, bitmap captions, shadows, or the contents of a frame. A successful exit verifies the measurements only.
