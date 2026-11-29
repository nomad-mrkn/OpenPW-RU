# OpenPW Lua script encoding

OpenPW pins `OpenRA-Eluant` to `1.0.23-opw6.697` for UTF-8 Lua source
loading. This package uses Eluant source revision
`cbaaad548d81c0f5739c6a03b10b01e807029e92`. Its SHA-256 is
`d64c1631ff2d75bce34e021f4b2b96305a0f5911be965b0b569098efa5c5ec3b`.

Stage `openra-eluant.1.0.23-opw6.697.nupkg` in `.runtime/nuget/feed/`
alongside the pinned MP3Sharp package before building. The Windows release
workflow takes the package from the `ELUANT_PACKAGE_URL` repository variable
and verifies its SHA-256. Engine acquisition applies the exact package
reference to the pinned OpenRA archive on Windows and Unix.
