# OPW-65e. Campaign opponents

[Tracker row 15](OPW-59-parity.md) remains partially open. Campaign,
assault and detector decisions now read the same opponent on each player
actor. The selection path extends [OPW-61](OPW-61-campaign.md).

## Evidence

REA identified the English x86 PE. I disassembled writer A and the
retry path with Capstone and compared the following half-open VA ranges
directly in the English and Russian executables (image base 0x400000,
.text RVA equals raw offset). All three ranges matched byte for byte.

| Range | Observation |
| --- | --- |
| 0x41ca80–0x41ce80 | Ranking, target lookup and retry |
| 0x418f40–0x419060 | Global refresh |
| 0x41e790–0x41e800 | Production read at 0x41e7c2 |

SHA-1 for EN is `1f5766b136076fd0a43236f70bcc68f0fa158bc0` and
for RU is `78348eb660b2e64b138aa44edbb3e478dc47ffe3`.

Writer A checks the main-building count at 0xeb9070 and reads the first
pointer from 0xeb9090 at 0x41cad7. Coordinates are at +0xb8 and +0xbc.
The scan skips owners >= 8 and allies (0x563430). Types 96, 112, 128
and 144 have zero bias. Other buildings add 0x186a0 (100000) and units
add 0x30d40 (200000). The call at 0x41cba3 supplies distance via
0x418bf0. An unsigned equal-or-higher score branches to 0x41cbca.
At 0x41cbf1 the winner goes to 0xebc3f0 + 4 × AI slot.

At 0x41cdf8 the game tries 0x41cc10 and then 0x41cd30. A successful
lookup keeps the owner. Failure reaches 0x41ce44, which calls writer A.
Success there loops back at 0x41ce76 to resolve an actor for that owner.

## Port and limits

The existing PwAssaultBotModule on each player holds one entry. This
models the eight indexed slots without imposing a player limit on test
maps. Campaign and squad saves retain their Opponent keys. A preview
can rank candidates without changing the entry. The first live berry
drop-off supplies its exact center. Without one the caller's cell remains
the fallback because the original map default has no established mapping.
MinByOrDefault replaces only a strictly worse score. Within the chosen
owner the first actor in the best class wins, without a distance tie-break.

OpenRA actor order, combatant relationships, HealthInfo and building
traits approximate the original list, owner mask and flags at 0x6773c4
and +0xa0. Writer B at 0x418f40 refreshes slots by distance alone.
Its cadence relative to A, the meaning of type 0x14 at 0xec5b50 and
the effects of 0x419060 need runtime evidence. No global refresh or
type exclusion was added. The production consumer at 0x41e7c2 still
lacks a verified equivalent. No paired original runtime trace was taken.

## Verification

On campaign-ai-test, the first Heaven gives Fort and Scout equal scores
in cells (41 + 8/4 and 40 + 12/4). Fort appears first. The second Heaven
and the old rounded cell center favor Scout. Scout also has a nearer
tower and unit. Its closer Sanctuary at original tick 12 tests retention.
Only Fort supplies the initial Pixie and Dragon triggers. After Fort
loses all targets, Scout's four MudMen must trigger a second Pixie.

I used a private patched engine copy and private Standard v0.7.5-RU
content, Null at 800×600, seed 45, changing OPENPW_UI_LOCALE only.
The old bot at 8e0b584 failed both Fort checks, so the two checks inside
the success callback never ran.

| Bot and locale | Checks passed | World tick | Sync hash |
| --- | ---: | ---: | ---: |
| Old EN, extended fixture | 61/63 | 50000 | 2139726498 |
| Updated EN | 65/65 | 11493 | -2117213165 |
| Updated RU | 65/65 | 11493 | -2117213165 |

Debug win-x64 built with 280 warnings and zero errors. The full build's
mod DLL matched the separately built Debug DLL used for the two runs
by SHA-256. The utility passed `pw --check-yaml` on 109 maps with
the make.ps1 mod paths and private support directory.

Revert this commit to restore separate module state, cell origins and
the old fixture. No engine or save schema change is required.
