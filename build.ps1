#requires -Version 5.1
[CmdletBinding()]
param([switch] $Tests)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$framework = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319'
$compiler = Join-Path $framework 'csc.exe'
if (-not (Test-Path -LiteralPath $compiler)) {
    throw 'Install .NET Framework 4.8 on 64-bit Windows.'
}

$out = Join-Path $PSScriptRoot 'artifacts\bin'
New-Item -ItemType Directory -Path $out -Force | Out-Null
$src = Join-Path $PSScriptRoot 'src'
$core = @(Get-ChildItem -LiteralPath "$src\Core" -Filter '*.cs' -File | Sort-Object Name | Select-Object -ExpandProperty FullName)
$recorder = @(Get-ChildItem -LiteralPath "$src\Recorder" -Filter '*.cs' -File | Sort-Object Name | Select-Object -ExpandProperty FullName)
$viewer = @(Get-ChildItem -LiteralPath "$src\Viewer" -Filter '*.cs' -File | Sort-Object Name | Select-Object -ExpandProperty FullName)
$flags = @('/nologo', '/codepage:65001', '/platform:x64', '/optimize+', '/warnaserror+', "/win32icon:$src\WinBlackBox.ico")
$wpf = @(
    "/r:$framework\WPF\PresentationCore.dll",
    "/r:$framework\WPF\PresentationFramework.dll",
    "/r:$framework\WPF\WindowsBase.dll",
    "/r:$framework\System.Xaml.dll",
    "/resource:$src\Viewer\Dashboard.xaml,Dashboard.xaml"
)

& $compiler @flags /target:winexe "/out:$out\WinBlackBox.Recorder.exe" @core @recorder
if ($LASTEXITCODE) { throw 'Recorder compilation failed.' }
& $compiler @flags /target:winexe "/out:$out\WinBlackBox.exe" @wpf @core @viewer
if ($LASTEXITCODE) { throw 'Viewer compilation failed.' }
Write-Host "Built $out"
if ($Tests) {
    $test = Join-Path $PSScriptRoot 'artifacts\tests'
    New-Item -ItemType Directory -Path $test -Force | Out-Null
    $cases = @(Get-ChildItem -LiteralPath "$PSScriptRoot\tests" -Filter '*.cs' -File | Sort-Object Name | Select-Object -ExpandProperty FullName)
    & $compiler @flags /define:TEST /target:exe /main:WinBlackBox.Tests "/out:$test\Tests.exe" @wpf @core @recorder @viewer @cases
    if ($LASTEXITCODE) { throw 'Test compilation failed.' }
}
