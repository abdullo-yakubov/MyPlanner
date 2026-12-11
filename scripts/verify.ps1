# Local quality gate without the Android build: restore, build, test, format.
$ErrorActionPreference = 'Stop'
$solution = Join-Path $PSScriptRoot '..\MyPlanner.Core.slnf'

function Invoke-Step([string]$Name, [scriptblock]$Command) {
    Write-Host "== $Name"
    & $Command
    if ($LASTEXITCODE -ne 0) { throw "$Name failed with exit code $LASTEXITCODE" }
}

Invoke-Step 'restore' { dotnet restore $solution }
Invoke-Step 'build' { dotnet build $solution --no-restore }
Invoke-Step 'test' { dotnet test $solution --no-build }
Invoke-Step 'format' { dotnet format $solution --verify-no-changes --no-restore }
Write-Host 'All checks passed.'
