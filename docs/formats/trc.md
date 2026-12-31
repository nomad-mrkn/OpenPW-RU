# TRC container (`Jw2_*.trc`, `*.jw2`, `*.sav`)

All game data, maps and saves use the same container. Little-endian throughout.

## Layout

| Offset | Size | Field |
|---|---|---|
| 0x00 | 4 | Magic `"TRC\x1a"` |
| 0x04 | 4 | Entry count |
| 0x08 | 4 | Entry count again |
| 0x0c | 4 | Data offset = `0x20 + 32 * count` |
| 0x10 | 16 | Zero |
| 0x20 | 32 × count | Directory |
| data offset | | Entry data |

Directory entry (32 bytes):

| Offset | Size | Field |
|---|---|---|
| 0x00 | 12 | Name, CP949. Truncated to 12 bytes, not always NUL-terminated. All `0xCC` = masked (no name) |
| 0x0c | 4 | Offset, relative to the data offset |
| 0x10 | 4 | Unpacked size |
| 0x14 | 4 | Packed size. Differs from the unpacked size when the entry is zlib-compressed (`78 9c`) |
| 0x18 | 4 | Checksum, see below |
| 0x1c | 4 | Zero |

## Notes

- Names repeat inside one archive (e.g. `Char_small.p` once per race in `Jw2_02`). The game addresses entries by
  **index**: `FUN_00403410` loads `JW2_09.TRC` entries 0..169 by number, so directory order matters.
- Masked entries are found by content: WAV in `Jw2_05`, MP3 in `Jw2_15`, AI scripts and race names in `Jw2_17`.
- Checksum: for most uncompressed entries, the low 16 bits of the sum of the bytes (400/400 entries in the small
  archives, 159/170 in `Jw2_09`). Compressed entries store `0x20000 | x`, where the low byte of `x` matches the
  unpacked sum. Not needed for reading.
- `Pw.exe` lists the archive names in a table of 74-byte records at `0x58c523`. It references `JW2_08.TRC`, the
  video archive (below), which the setup leaves on the CD; the installed game runs without it. `JW2_04` is not
  referenced, and `JW2_13` is the setup's own archive (below).

## The CD and the installed game

The retail CD (one data track, ISO 9660; checked 2026-11-21) holds `Setup.exe`, `Autorun.inf`, `Readme.txt`,
`manual/PWManual.pdf`, `programming/PROGRAMMING.pdf`, the 17 skirmish maps (`Maps/`, `Maps/Rank/`) and
`Jw2_01`…`Jw2_17` without `JW2_04`. Compared with an installed copy:

- `Jw2_02`, `03`, `05`, `06`, `07`, `09`…`12`, `14`…`17` and the maps are byte-identical. `Jw2_01` differs only in
  `Mousec.dat` (122 bytes, a network identifier). The game reads cursor art from `Mouse100.mcs`.
- **`JW2_13.TRC`** is what `Setup.exe` unpacks into the game folder: `Pw.exe` (the retail exe), `Binkw32.dll`,
  `Ijl11.dll`, `Mss32.dll`, `Mp3dec.asi`, `Pwhelp.chm`, and three masked entries, which are `MapEditor.exe`,
  `Auto Patch Client.exe` and `UnInstall.exe` (each byte-identical to the installed file).
- **`JW2_08.TRC`** (the videos) is on the CD only; the setup doesn't copy it.

So the installer accepts either an installed copy or the CD's files copied to a folder: it needs only the archives
it reads (`GameFolder.RequiredArchives`), not `Pw.exe`.

## `JW2_05.TRC` global sounds

The entries below are zero-based `RIFF/WAVE` members (C, checked against the archive). Race numbers are
Primitive 0, Elf 1, Tyrano 2 and Demon 3. The trigger column gives decompiled routes (D).

| Event | Entry | Trigger in `Pw.exe` |
|---|---|---|
| Action rejected | 2 | `0x462870`, including failed building placement at `0x45e351` and `0x45fc31` |
| Lobby message | 4 | `0x438732` via `0x462459` |
| Lobby countdown | 5 | `0x438a1b` via `0x462473`. OpenPW lacks this countdown. |
| Mission result | 6 or 7 | `0x46248d`, called from the result screen at `0x46ab5f` |
| Under attack | `9 + 2 × race` or the following entry | `0x458203` checks damage to a locally owned actor from a different owner and applies a shared 10,000 ms cooldown. `0x46288b` chooses one of the two clips after the minimap admits the alert. |
| Building selection and destruction | 18, 20–28 | [Character record](chr.md#sounds) fields at 0x2448–0x2458 |
| Wizard starts or resumes construction | 21 | The worker enters state 0x5b. Calls at `0x45f9ae`, `0x45fc9f` and `0x45fe05` queue a positional sound via `0x462306`. |
| Research completed | `29 + race` | `0x462849` after local research completes at `0x4570f6` |

Local training and construction completion use the new unit's or builder's [character sounds](chr.md#sounds).

## `JW2_08.TRC`: the videos

Bink videos (`BIKi`), 380 MB in all, none compressed; on the retail CD (checked: every entry starts with a Bink
header). Names as stored (12 bytes, masked ones all `0xCC`); sizes in bytes.

| # | Name | Size | Likely content |
|---:|---|---:|---|
| 0 | (masked) | 328,888 | |
| 1 | `1_arxel.bik` | 2,392,348 | Arxel Tribe logo |
| 2 | `2_open.bik` | 75,750,444 | opening cinematic |
| 3 | (masked) | 15,943,876 | |
| 4 | `P_01.bik` | 22,953,288 | campaign video: Primitive, mission 1 |
| 5 | `E_01.bik` | 7,371,476 | Elf, mission 1 |
| 6 | `T_01.bik` | 9,766,608 | Tyrano, mission 1 |
| 7 | `D_01.bik` | 10,112,704 | Demon, mission 1 |
| 8 | `P_06.bik` | 6,894,720 | Primitive, mission 6 |
| 9 | `E_06.bik` | 5,617,808 | Elf, mission 6 |
| 10 | `T_06.bik` | 6,378,092 | Tyrano, mission 6 |
| 11 | `D_06.bik` | 8,303,256 | Demon, mission 6 |
| 12 | `P_12.bik` | 35,362,356 | Primitive, mission 12 |
| 13 | `E_12.bik` | 36,957,768 | Elf, mission 12 |
| 14 | `T_12.bik` | 56,562,260 | Tyrano, mission 12 |
| 15 | `D_12.bik` | 79,359,468 | Demon, mission 12 |

### Campaign result lookup

In both English and Russian executables, the ordinary result path at `0x466680` increments the zero-based
active stage on victory and keeps it on defeat. After the scores, the call at `0x456b94` reaches `0x467441`.
For the 16-entry disc, read table `0x58de30` at index `4 * selector + tribe`. Number the tribes from 0 to 3
in Primitive, Elf, Tyrano, Demon order.

| Result | Selector | Table index | Disc member | Next screen |
| --- | ---: | ---: | ---: | --- |
| VI win or VII loss | 6 | 24–27 | 8–11 | VII |
| Elf IX loss | 11 | 45 | None | Elf XII |
| Elf IX win | 12 | 49 | 13 | Single Player |
| XII win | 12 | 48–51 | 12–15 | Single Player |

The request and active stage can differ. In both sampled installations, request member
`4 + 128 * request + 32 * tribe` in `Jw2_06.trc` uses zero-based indices. Only Elf IX redirects among
the 48 requests per edition. Member 1060 supplies the IX introduction and selector 11. The game reads
the two XII pictures from members 1462 and 1463 and the active scenario from 1444. A defeat therefore
requests XII. A victory ends the campaign while the profile still credits the IX request.

The separate entry path at `0x467503` handles the opening of a campaign. A second result table at
`0x58df30` refers to another disc layout. The converter accepts only the 16-entry layout above.

Use [the local conversion commands](../re/skirmish-and-intro.md#local-import) to decode members 0 to 2 or 8 to 15
with FFmpeg. Each result clip has 640 × 320 pixels at 15 frames per second. The converter writes raw BGRA frames
and signed little-endian stereo PCM at 22,050 Hz, 16 bits per sample. OpenPW streams the frames from the local
profile. It can advance without the optional movie files. See [the route checks](../../tools/tests/CampaignRoutes/README.md).

## Confirmed by

- `research/tools/trc_extract.py`: all 33 containers of the installed game unpack, every zlib entry matching its
  declared size.
- Ghidra: `FUN_00403410`, `FUN_004030e0` (reading `JW2_09.TRC` by index).
