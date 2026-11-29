# OpenPW MP3Sharp distribution

Publish `MP3Sharp.1.0.5-opw7.1.nupkg` and
`MP3Sharp-1.0.5-opw7.1-source.zip` side by side. The source archive
includes the complete patched library, upstream license and attribution,
GPLv3 text, dated change notice, and build instructions. The NuGet
package contains the source archive and license files too.

For a fresh checkout, place the package in `.runtime/nuget/feed/` and run
`make.cmd all` on Windows or `make` on Linux/macOS. The package SHA-256 is
`bdaf3099f366bd4b49dc34dd8730e7d0f7338450e83431008d40fc84b19d5f83`.
The GitHub Windows release workflow stages the same package from the
repository variable `MP3SHARP_PACKAGE_URL` and publishes the
corresponding source next to the Windows downloads. For manual game
distribution, include the corresponding source archive with the binaries.

OpenPW verifies the upstream engine source archive from
`a539bcd57def6eab4319c2a34c46635d46a57fd3` and applies
`openra-1.0.5-opw7.1.patch` during acquisition. The resulting version
ends in `-opw7.1`. The change is the exact MP3Sharp package reference.

To assemble the publication artifacts from the authenticated upstream
source ZIP and the authenticated scratch package, pass both inputs to
`prepare.py` and supply a new output directory under `.runtime`.
The packager changes the package notices and metadata while retaining the
authenticated DLL bytes. Stage the emitted package from the `feed`
subdirectory for the normal build.

After building on Windows, verify the resolved dependency manifests
and the decoded synthetic mono and stereo streams. Use .NET on PATH
and a path to FFmpeg with libmp3lame.

```powershell
python -B packaging/mp3sharp/check.py . .runtime/mp3sharp-probe $ffmpeg
```
