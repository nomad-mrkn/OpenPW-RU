# OPW-12b unit voice WAVs

The OPW-11 RU P01 exception reaches `PwVoiced.PlayVoice` and
`Sound.LoadSound` on `primitive-chief-select-0.wav`. The output is
byte-for-byte identical to the first group 0 RIFF slot in
`Jw2_09.trc` entry 9, `Chief.chr`.

The chief record starts at archive offset `0x9ef9a2` and is stored
uncompressed. Its CHR header and palette occupy `0x28bc` bytes. Walking
350 frames by `32 + frame payload size` from there places the first RIFF
at CHR offset `0x13a8a0`. The `0x1928` RIFF size gives a
`0x1930`-byte slot. The next selection RIFF starts precisely at
`0x13c1d0`. Both installs use those boundaries.

| First chief select | RU | EN |
|---|---:|---:|
| Format | mono PCM, 16 bits, 11025 Hz | mono PCM, 16 bits, 11025 Hz |
| PCM offset within WAV | 44 | 44 |
| Declared PCM bytes | 6144 | 6348 |
| End of final `LIST` chunk | 6276 | 6448 |
| Remaining bytes | 172, all zero | 0 |

Two explanations fit the release symptom initially. The CHR reader
could have crossed a payload boundary, or the RIFF size could describe
the whole slot, including unused space after the audio and metadata.
The next RIFF's offset, the unchanged slot lengths between editions,
and the complete `fmt `, `data`, and `LIST` chunks support the
second explanation. The fix treats the all-zero suffix at a chunk
boundary after `data` as slot fill. The exact process that wrote that
fill is unknown.

In the pinned OpenRA build, `WavLoader` calls `WavReader.LoadSound`.
The reader walks chunks to the stream's length and reads the type and
size of each chunk. An eight-byte zero block looks like an unknown chunk
of size zero. The chief's 172-byte suffix leaves four bytes after
21 such reads, so reading the final size throws and `WavLoader`
returns false. Nonsilent sample bytes and the input `LIST` metadata
both precede the fill.

`ChrFile` keeps using the original RIFF length to advance across the
CHR. It removes the zero suffix from the emitted WAVE and updates
the RIFF length. The complete chunks, including silent samples and
metadata, are copied verbatim. With no recognized suffix, the WAV is
copied verbatim.

## Reproducible check

The synthetic probe uses the production `ChrFile` and pinned
`WavLoader`. It covers short fill, fill that the loader could already
walk, the next RIFF in the same and following sound groups, odd-sized
chunk padding, clean PCM, and preservation of a nonzero incomplete
suffix.

The lane replay runs the portable utility's `--install-assets --only units`
stage against both installs before and after replacing the mod assembly
with the rebuilt one. It verifies the freshly emitted WAV count, loads
each WAV through the OPW-11 package's engine assemblies, drains the PCM
stream, and compares SHA-256 to the independently parsed source payload.
Each audited filename, clip offset, container digest, decode outcome,
and PCM digest is in the ignored lane receipt and its linked inventories.

| Fresh unit-stage result | RU | EN |
|---|---:|---:|
| CHR RIFF slots across all groups | 517 | 517 |
| Exported WAVs | 464 | 464 |
| Published loader rejects | 57 | 0 |
| Updated loader rejects | 0 | 0 |
| WAV containers trimmed | 82 | 0 |
| PCM streams matching original sample bytes | 464 | 464 |

The loader had previously accepted 25 of the 82 trimmed RU clips.
Their zero suffixes were multiples of eight bytes. The trimmed chief
selection is 6276 bytes and still decodes to 6144 PCM bytes. The EN
chief selection still decodes to 6348 bytes. All EN WAVs are
byte-for-byte identical to the published converter outputs.

## Other audio in the OPW-11 reproducer

The pinned WAV loader checked all 565 files in the owner's
`sounds/` folder. All 101 WAVs outside the unit stage decoded,
including UI, race notifications, weapons and spells.

Both campaign clips (`intro.mp3` and `outro.mp3`) for every mission
from P02 through P12 start with at least 16 zero bytes. Those 22 files
contain nonzero bytes later. The incident reports startup failures for
P06 and P10. The receipt links the per-file SHA-256 inventory. Campaign
audio remains in OPW-12a.
