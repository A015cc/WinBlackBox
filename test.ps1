#requires -Version 5.1
[CmdletBinding()]
param([switch] $Screenshots)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
& "$PSScriptRoot\build.ps1" -Tests
$old = $env:WINBLACKBOX_LANG
try {
    foreach ($language in @('en', 'zh')) {
        $run = Join-Path $PSScriptRoot ("artifacts\tests\{0}-{1}" -f $language, [Guid]::NewGuid().ToString('N'))
        New-Item -ItemType Directory -Path $run | Out-Null
        Copy-Item -LiteralPath "$PSScriptRoot\artifacts\tests\Tests.exe" -Destination $run
        $env:WINBLACKBOX_LANG = $language
        & "$run\Tests.exe"
        if ($LASTEXITCODE) { throw "Tests failed for $language." }
        if ($Screenshots) {
            Copy-Item -LiteralPath "$run\dashboard.png" -Destination "$PSScriptRoot\docs\images\dashboard-$language.png"
        }
    }
}
finally {
    $env:WINBLACKBOX_LANG = $old
}
