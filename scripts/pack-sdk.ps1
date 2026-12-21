#requires -Version 5.1
[CmdletBinding()]
param(
    [string]$HostRoot
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
if (-not $HostRoot) { $HostRoot = Join-Path $PSScriptRoot '..\.sdk\SumaFile' }
$packages = Join-Path $PSScriptRoot '..\.sdk\packages'
$target = Join-Path $packages 'SimpleFile.PluginSdk.dll'
$project = Join-Path $HostRoot 'src-winui\SimpleFile.PluginSdk\SimpleFile.PluginSdk.csproj'
if (-not (Test-Path -LiteralPath $project -PathType Leaf)) {
    throw "Missing SumaFile SDK project at $project. Bootstrap the pinned host checkout first."
}

# A freshly packed nupkg has new ZIP timestamps even at the same SDK revision.
# Keep the local package for template authors, but compile against the DLL from
# this exact build so locked restores never reuse a same-version cached package.
Push-Location $HostRoot
try {
    & dotnet pack src-winui/SimpleFile.PluginSdk -c Release -o $packages -p:RestoreLockedMode=true
    if ($LASTEXITCODE -ne 0) { throw "Packing SumaFile.PluginSdk failed with exit code $LASTEXITCODE." }
} finally {
    Pop-Location
}

Add-Type -AssemblyName System.IO.Compression.FileSystem
$packed = @(Get-ChildItem -LiteralPath $packages -Filter 'SumaFile.PluginSdk.*.nupkg' -File)
if ($packed.Count -ne 1 -or $packed[0].Name -ne 'SumaFile.PluginSdk.1.1.0.nupkg') {
    throw 'Expected only SumaFile.PluginSdk.1.1.0.nupkg in .sdk/packages. Check the SDK pin and stale packages.'
}
$archive = [System.IO.Compression.ZipFile]::OpenRead($packed[0].FullName)
try {
    $sdk = $archive.GetEntry('lib/net10.0-windows7.0/SimpleFile.PluginSdk.dll')
    if (-not $sdk) { throw 'SDK package lacks the expected net10.0-windows assembly.' }
    [System.IO.Compression.ZipFileExtensions]::ExtractToFile($sdk, $target, $true)
} finally {
    $archive.Dispose()
}
