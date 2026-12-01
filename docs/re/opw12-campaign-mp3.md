# OPW-12a campaign narration

The OPW-11 converter copies `Jw2_06.trc` narration sections directly into
`maps/primitive-NN/intro.mp3` and `outro.mp3`. The P06 and P10 exception logs
show the engine rejecting `intro.mp3`. The packaged loader checks the first
bytes for either ID3 or `FF FB` before it constructs an MP3Sharp stream.

The TRC directory gives an offset relative to its data area (absolute
`0xc020` in both editions) and separate packed and unpacked sizes. The
following intro entries are all stored uncompressed. The OPW-11 bytes match
the entire directory slice in each case.

| Entry | Index | RU absolute offset | RU bytes | RU first frame offset and header | EN absolute offset | EN bytes | EN first frame offset and header |
|---|---:|---:|---:|---|---:|---:|---|
| P01_S.MP3 | 0 | 49184 | 613982 | 0, `FF FB 92 C0` | 49184 | 650323 | 0, `FF FB 90 C4` |
| P02_S.MP3 | 128 | 9880821 | 835499 | 417, `FF FB 90 C0` | 10772119 | 837078 | 0, `FF FB 90 C4` |
| P06_S.MP3 | 640 | 46595649 | 1455750 | 417, `FF FB 90 C0` | 48797650 | 1361260 | 0, `FF FB 90 C4` |
| P10_S.MP3 | 1152 | 83871892 | 797465 | 417, `FF FB 90 C0` | 87792459 | 822512 | 0, `FF FB 90 C4` |

An incorrect TRC offset or packed size would move or truncate the entry
boundary. The independent directory read, the stock RU package output and
a fresh headless OPW-11 export all gave identical payloads. P02, P06 and
P10 intros each end exactly where the following outro begins. Their
directory checksums match the corresponding EN checksums and differ from
the RU payload byte sums, so a checksum cannot establish the RU payload
boundary.

Exactly 417 zero bytes precede the first MPEG-1 Layer III frame in both
narrations of RU P02 through P12. The first frame at byte 417 ends at byte
834, where the second frame begins. RU P01 and all EN Primitive narrations
begin at byte zero. This establishes that the affected sections contain
one zero-filled slot at the front. How the slot was created is unknown.

Before the change, the OPW-11 loader rejected all 22 prefixed exports.
A copy of each entry with exactly those 417 bytes removed decoded to
nonempty PCM in the packaged engine and MP3Sharp build. The two RU P01
controls and all 24 EN exports also decoded. The campaign exporter now
checks the MPEG header and frame bound at the expected offset and checks
the second frame before removing a slot. The remaining bytes, including
the tail, are written verbatim. Missing section names and malformed tracks
surface with their source identity.

Both archives contain 96 named narration entries. All 24 narrations in
the Primitive campaign that OpenPW currently exports are present in each
edition. The other campaigns are outside this export. The short
`E02_E.MP3` entry exists in both archives at 540 bytes and begins with
MPEG-2 Layer III sync `FF F3`.
