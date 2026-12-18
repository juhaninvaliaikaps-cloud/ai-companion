param([Parameter(Mandatory)][string]$Player, [Parameter(Mandatory)][string]$Study)
$ErrorActionPreference = 'Stop'
if (!(Test-Path -LiteralPath (Join-Path $Player 'Happi.exe'))) { throw 'Expected a Happi Windows build.' }
if ((Get-FileHash -LiteralPath $Study).Hash -ne '26B8918B32F072A84BB134D3C0779A06374333D7D5C032D3A75CB56449DFE0EB') {
    throw 'Select the original JUH-316 neck-turn/Happi-Body.html'
}
$folder = Join-Path $Player HandWalk
New-Item $folder -ItemType Directory -Force | Out-Null
foreach ($file in 'walk.cjs','package.json','package-lock.json') {
    Copy-Item -LiteralPath (Join-Path $PSScriptRoot $file) -Destination $folder
}
Copy-Item -LiteralPath $Study -Destination (Join-Path $folder Happi-Body.html)
Push-Location $folder
try {
    npm.cmd ci --ignore-scripts --no-audit --no-fund
    if ($LASTEXITCODE -ne 0) { throw 'Canvas installation failed.' }
} finally { Pop-Location }
