[CmdletBinding()]
param()

$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
# Keep the library's legacy post-build copy inside the test artifacts folder.
$artifacts = Join-Path $repoRoot 'artifacts'
dotnet test (Join-Path $repoRoot 'SchwabApiCS.Tests/SchwabApiCS.Tests.csproj') --nologo `
    "-p:BaseOutputPath=$artifacts/bin/" "-p:SolutionDir=$artifacts/solution/"
if ($LASTEXITCODE -ne 0) { throw "SchwabApiCS regression tests failed (exit $LASTEXITCODE)." }
