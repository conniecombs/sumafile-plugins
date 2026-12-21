#requires -Version 5.1
# Build the two configurations from the same clean checkout. Only a tagged
# workflow publishes the resulting files. Never pass app signing keys here.
[CmdletBinding()]
param(
    [Parameter(Mandatory)][ValidatePattern('^(0|[1-9]\d*)\.(0|[1-9]\d*)\.(0|[1-9]\d*)$')][string]$Version,
    [string]$SdkSource
)
Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$root = (Resolve-Path -LiteralPath "$PSScriptRoot\..").Path
$destination = "$root\artifacts\releases\$Version"
if (Test-Path -LiteralPath $destination) { throw "Refusing to overwrite $destination" }
$work = "$root\artifacts\set-$([guid]::NewGuid().ToString('N'))"
$out = "$work\assets"
New-Item -ItemType Directory -Path $out | Out-Null

function Add-PluginEntry($Zip, [string]$Source, [string]$Name) {
    $item = Get-Item -LiteralPath $Source
    if (($item.Attributes -band [IO.FileAttributes]::ReparsePoint) -or $item.PSIsContainer -or !$item.Length) { throw "Invalid input $Source" }
    [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile(
        $Zip, $item.FullName, $Name, [IO.Compression.CompressionLevel]::Optimal)
}

function Write-PluginArchive([string]$Configuration) {
    $build = "$work\$Configuration"
    $options = @('--configuration', $Configuration, '--output', $build)
    if ($Configuration -eq 'Debug') { $options += '--test' }
    if ($SdkSource) { $options += @('--sdk-source', $SdkSource) }
    & node scripts/build.mjs @options
    if ($LASTEXITCODE) { throw "Plugin build failed for $Configuration" }
    if ($Configuration -eq 'Release') {
        & dotnet test SumaFile.Plugins.sln -c Release --no-build --no-restore
        if ($LASTEXITCODE) { throw 'Release tests failed' }
    }

    $index = Get-Content -LiteralPath "$build\set\set.json" -Raw | ConvertFrom-Json
    if ($index.sourceCommit -cne $commit -or $index.configuration -cne $Configuration) {
        throw 'The set does not match this build'
    }
    $stem = "sumafile-plugins-$Version-win-x64-$Configuration"
    $zip = [IO.Compression.ZipFile]::Open("$out\$stem.zip", [IO.Compression.ZipArchiveMode]::Create)
    try {
        foreach ($name in 'LICENSE.txt','THIRD-PARTY.json','THIRD-PARTY-NOTICES.txt','set.sha256','set/set.json') {
            Add-PluginEntry $zip "$build\$name" $name
        }
        foreach ($name in $index.files.PSObject.Properties.Name) {
            Add-PluginEntry $zip "$build\set\$name" "set/$name"
        }
        if ($Configuration -eq 'Debug') {
            Add-PluginEntry $zip 'target\debug\sumafile-remote-test-server.exe' 'test-tools/sumafile-remote-test-server.exe'
            $template = 'templates\sumafile-plugin\ui\Example.Plugin\bin\Debug\net10.0-windows'
            foreach ($name in 'Example.Plugin.dll','Example.Plugin.deps.json','plugin.json') {
                Add-PluginEntry $zip "$template\$name" "test-tools/template/$name"
            }
        }
    } finally { $zip.Dispose() }

    # Make the file index and inventory reviewable without unpacking binaries.
    Copy-Item -LiteralPath "$build\set\set.json" -Destination "$out\$stem.json"
    Copy-Item -LiteralPath "$build\THIRD-PARTY.json" -Destination "$out\$stem-inventory.json"
}

Push-Location $root
try {
    $commit = git rev-parse HEAD
    if ($LASTEXITCODE -or $commit -notmatch '^[a-f0-9]{40}$') { throw 'Expected a Git checkout' }
    Write-PluginArchive Debug
    $report = $env:SF_TAGGER_REPORT
    try {
        if ($report) { $env:SF_TAGGER_REPORT = [IO.Path]::ChangeExtension($report, 'release.json') }
        Write-PluginArchive Release
    } finally { $env:SF_TAGGER_REPORT = $report }
    $hashes = Get-ChildItem -LiteralPath $out -File | Sort-Object Name | ForEach-Object {
        (Get-FileHash -LiteralPath $_.FullName -Algorithm SHA256).Hash.ToLowerInvariant() + '  ' + $_.Name
    }
    Set-Content -LiteralPath "$out\SHA256SUMS.txt" -Value $hashes -Encoding Ascii
    [void][IO.Directory]::CreateDirectory((Split-Path -Parent $destination))
    [IO.Directory]::Move($out, $destination)
    Write-Host "Prepared $destination from $commit"
    $hashes | Write-Host
} finally { Pop-Location }
