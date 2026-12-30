#requires -Version 5.1
[CmdletBinding()]
param()

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
& "$PSScriptRoot\test.ps1"

# Package only named release files. Never zip a directory that may contain user data.
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$bin = Join-Path $PSScriptRoot 'artifacts\bin'
$version = [Diagnostics.FileVersionInfo]::GetVersionInfo("$bin\WinBlackBox.exe").ProductVersion
if ($version -notmatch '^\d+\.\d+\.\d+$') { throw "Invalid release version $version" }
$dist = Join-Path $PSScriptRoot 'artifacts\dist'
New-Item -ItemType Directory -Path $dist -Force | Out-Null
$file = "WinBlackBox-v$version-win-x64.zip"
$path = Join-Path $dist $file
$temp = Join-Path $dist ([Guid]::NewGuid().ToString('N') + '.tmp')
$payload = [ordered]@{
    'WinBlackBox.exe'          = "$bin\WinBlackBox.exe"
    'WinBlackBox.Recorder.exe' = "$bin\WinBlackBox.Recorder.exe"
    'LICENSE'                  = "$PSScriptRoot\LICENSE"
    'Quickstart.txt'           = "$PSScriptRoot\docs\Quickstart.txt"
}
$archive = [IO.Compression.ZipFile]::Open($temp, [IO.Compression.ZipArchiveMode]::Create)
try {
    foreach ($item in $payload.GetEnumerator()) {
        [IO.Compression.ZipFileExtensions]::CreateEntryFromFile($archive, $item.Value, $item.Key) | Out-Null
    }
}
finally { $archive.Dispose() }

$check = [IO.Compression.ZipFile]::OpenRead($temp)
try {
    $names = @($check.Entries | ForEach-Object { $_.FullName })
    if (Compare-Object -ReferenceObject @($payload.Keys) -DifferenceObject $names) { throw 'Unexpected release contents.' }
    foreach ($entry in $check.Entries) {
        $stream = $entry.Open()
        try { $actual = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash }
        finally { $stream.Dispose() }
        $expected = (Get-FileHash -LiteralPath $payload[$entry.FullName] -Algorithm SHA256).Hash
        if ($actual -ne $expected) { throw "Content verification failed for $($entry.FullName)" }
    }
}
finally { $check.Dispose() }

Move-Item -LiteralPath $temp -Destination $path -Force
$hash = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
Set-Content -LiteralPath "$path.sha256" -Value "$hash  $file" -Encoding Ascii
Write-Host "Verified $path"
Write-Host "$hash  $file"
