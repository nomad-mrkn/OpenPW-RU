# Campaign progress checks

Run from the repository root on Windows with .NET 10 and the Release engine and mod in `engine/bin`.
Each case starts a fresh process because OpenPW caches progress for the session. The probe uses a temporary
support folder and leaves the player's profile alone.

```powershell
rtk dotnet build tools/tests/ProfileRetry/ProfileRetry.csproj -c Release
if ($LASTEXITCODE) { exit $LASTEXITCODE }
$cases = 'first','retry','read','merge','duplicate','unknown','ambiguous','concurrent','timeout',
    'pending','invalid-pending','damaged-profile','damaged-pending'
foreach ($case in $cases) {
    rtk dotnet tools/tests/ProfileRetry/bin/Release/net10.0/ProfileRetry.dll $case
    if ($LASTEXITCODE) { exit $LASTEXITCODE }
}
```

Expect one PASS per case. The concurrent test checks 49 wins after 12 rounds with four writers. The timeout
test holds the profile lock until a child process records its win and exits. The next reader must recover
both wins. The remaining recovery tests cover refreshing an open session, preserving damaged files, and
merging the outstanding win after the profile is readable again.
