# Building the MP3Sharp 1.0.5-opw7.1 library

This archive includes the complete downstream source. The patch is
already applied. The upstream unit tests and their expected MD5 are
included unchanged.

Build the library from the extracted archive root with .NET SDK
10.0.100. NuGet restore needs NETStandard.Library 2.0.3 and
Microsoft.NETCore.Platforms 1.1.0.

```powershell
$project = 'MP3Sharp/MP3Sharp.csproj'
dotnet restore $project
dotnet build $project -c Release --no-restore "-p:PathMap=$((Get-Location).Path)=/_/mp3sharp" -p:EnableSourceControlManagerQueries=false
```

The library is `MP3Sharp/bin/Release/netstandard2.0/MP3Sharp.dll`. The
published package retains the authenticated Windows Release assembly
from the OpenPW mono regression. Its recorded build identity includes
SourceLink information from the original build checkout, so the
standalone source build has its own assembly and debug identity.
