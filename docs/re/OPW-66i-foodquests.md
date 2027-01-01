# OPW-66i Food and story objects

Rows 8 and 9 of [OPW-59](OPW-59-parity.md) already have the required
runtime behavior at 8e0b584. This change adds regression coverage.

## First pulse

[OPW-60](OPW-60-obi.md) and the OPW-65h comparison report identical EN/RU
bytes at 0x462a30-0x462adf and 0x4630b3-0x46333f, including the eligibility
check at 0x4632a1-0x4632ca. Starting from JW2 +0x140c = 0, 0x456a5f
advances 0x54ab90 before the call at 0x456aa5. The first positive counter
with its low five bits clear is 32. At 0x462a30 the flag at 0x5675fc
is 1 for types 1-4. All 23 active Food records start at 1/1, so countdown
+0x2c and amount +0x30 both reach zero on that pulse, unlinking at 0x4634ab.

PwTime.TicksPerOriginal is 2, so 32 * 2 = W64. OpenRA.Game/World.cs
increments WorldTick before dispatching ITick. PwMeat.Tick in Meat.cs
therefore tests W1 first and decrements at W64. Take schedules disposal
at frame end. The lifecycle fixture places both imported sprite types
with PwMeatAmount 1, checks both at W63 and checks absence at W65.
This agrees with the six converted-map runs in OPW-60. No phase offset
or change to dynamic drops is needed.

## Eligibility and scripts

OPW-65h found the same eligibility data in both editions of Jw2_10.trc
member 2. Above ID 4, manual orders (0x4630b3) and automatic search
(0x4631f6) use Item.itm count +0x4c and types +0x50. IDs 14, 16, 19,
18 and 22 have zero entries and replacement -1 at +0x90. Only 5, 6, 7
and 9 have nonempty lists. Transform effects are outside this check.

All five inherit ^StoryItem without PwMeat. PwMeatEater.IsMeat gates
targeting, order resolution and automatic discovery. The campaign fixture
tries the cursor and direct orders with a carrier, checks ordinary Food
as a positive control and places the carrier on ID 16. It verifies static
persistence across the pulse and explicit Lua Destroy removal. Existing
campaign.lua action 2 already installs a 768-unit proximity trigger for
the spawned 18 and 22. Enemy passage leaves them intact and human or
allied movement removes them. Static placement installs no such trigger.
The fixture proves script removability only. Original mission-specific
removal conditions and effects for the four static records remain untraced.

## Verification and rollback

Private patched engine, Null, seed 45, shared Standard content with
OPENPW_UI_LOCALE set to en and ru. Each pair matched exactly.

| Map | Checks per locale | Final world tick | Sync hash |
| --- | ---: | ---: | ---: |
| lifecycle-test | 87 | 2714 | -1974784635 |
| campaign-items-test | 27 | 453 | 460427883 |

The original English-only tooltip assertions failed in Russian. The fixture
now selects exact expected names using the unrelated berry bush translation.
Debug win-x64 built with 0 errors and 293 warnings. Utility pw --check-yaml
passed for 100 maps with the make.ps1 environment. Revert this commit to
restore the prior fixtures. No campaign reconversion is needed.
