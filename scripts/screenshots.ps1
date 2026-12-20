<#
.SYNOPSIS
    Captures mobile-width screenshots of key screens from WebPreview with demo data.
.DESCRIPTION
    Builds and starts tools/WebPreview with --demo, renders each route with headless
    Chrome/Edge at 430px width and saves PNG files to artifacts/screenshots.
    Pixel baselines and automatic diffing are planned, not implemented.
#>
[CmdletBinding()]
param(
    [int]$Port = 5299,
    [int]$Width = 430,
    [int]$Height = 2000,
    [string]$Output = '',
    [string[]]$Routes = @('', 'analytics', 'more', 'tasks', 'habits', 'timer')
)

$ErrorActionPreference = 'Stop'
$root = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path

function Find-Browser {
    $candidates = @(
        $env:BROWSER_PATH,
        'C:\Program Files\Google\Chrome\Application\chrome.exe',
        'C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe',
        'C:\Program Files\Microsoft\Edge\Application\msedge.exe',
        '/usr/bin/google-chrome',
        '/usr/bin/chromium',
        '/usr/bin/chromium-browser',
        '/Applications/Google Chrome.app/Contents/MacOS/Google Chrome'
    )
    foreach ($candidate in $candidates) {
        if ($candidate -and (Test-Path $candidate)) { return $candidate }
    }
    throw 'Chrome or Edge not found. Set BROWSER_PATH.'
}

$browser = Find-Browser
if (-not $Output) { $Output = [IO.Path]::Combine($root, 'artifacts', 'screenshots') }
New-Item -ItemType Directory -Force $Output | Out-Null
$Output = (Resolve-Path $Output).Path

$project = [IO.Path]::Combine($root, 'tools', 'WebPreview')
$bin = [IO.Path]::Combine($root, 'artifacts', 'webpreview-bin')
dotnet build $project -o $bin --nologo -v quiet
if ($LASTEXITCODE -ne 0) { throw 'WebPreview build failed.' }

$exeName = if ($env:OS -eq 'Windows_NT') { 'WebPreview.exe' } else { 'WebPreview' }
$exe = Join-Path $bin $exeName
$env:ASPNETCORE_ENVIRONMENT = 'Development'
$url = "http://localhost:$Port"
$server = Start-Process -FilePath $exe -ArgumentList '--urls', $url, '--demo' -WorkingDirectory $project -PassThru -NoNewWindow

try {
    $ready = $false
    for ($i = 0; $i -lt 60 -and -not $ready; $i++) {
        Start-Sleep -Milliseconds 500
        try { Invoke-WebRequest $url -UseBasicParsing -TimeoutSec 2 | Out-Null; $ready = $true } catch { }
    }
    if (-not $ready) { throw "WebPreview did not start on $url." }

    $userData = Join-Path ([IO.Path]::GetTempPath()) "myplanner-shots-$Port"
    foreach ($route in $Routes) {
        $name = if ($route) { $route -replace '[^a-zA-Z0-9-]', '-' } else { 'today' }
        $file = Join-Path $Output "$name.png"
        $ErrorActionPreference = 'Continue'
        & $browser --headless=new --disable-gpu --no-sandbox --hide-scrollbars `
            --force-device-scale-factor=1 "--user-data-dir=$userData" `
            "--window-size=$Width,$Height" --virtual-time-budget=6000 `
            "--screenshot=$file" "$url/$route" 2>&1 | Out-Null
        $ErrorActionPreference = 'Stop'
        if (-not (Test-Path $file)) { throw "Screenshot not created for route '/$route'." }
        Write-Host "OK  /$route -> $file"
    }
}
finally {
    if (-not $server.HasExited) { Stop-Process -Id $server.Id -Force }
}
