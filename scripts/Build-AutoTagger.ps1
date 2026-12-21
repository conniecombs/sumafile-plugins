#requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$WorkRoot,
    [switch]$RefreshLocks
)
# Build just the optional package against the same SDK and managed targets as the full solution.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$repo = Split-Path $PSScriptRoot -Parent
$stage = Join-Path ([IO.Path]::GetFullPath($WorkRoot)) ("tagger-" + [guid]::NewGuid().ToString('N'))
$ui = 'plugins\intelligent-auto-tagger\ui\SumaFile.IntelligentAutoTagger'
$tests = 'tests\IntelligentAutoTagger.Tests'
$sdk = Join-Path $stage '.sdk\packages\SimpleFile.PluginSdk.dll'
Write-Host "Staging in $stage"
foreach ($folder in '.sdk\packages',$ui,$tests) {
    New-Item -ItemType Directory -Path (Join-Path $stage $folder) -Force | Out-Null
}
foreach ($item in 'global.json','Directory.Build.props','Directory.Build.targets','Directory.Packages.props',
    'plugins\Directory.Build.props','plugins\Directory.Build.targets') {
    Copy-Item -LiteralPath (Join-Path $repo $item) -Destination (Join-Path $stage $item)
}
foreach ($folder in $ui,$tests) {
    Get-ChildItem -LiteralPath (Join-Path $repo $folder) -File |
        Where-Object { $_.Extension -in '.cs','.csproj' -or $_.Name -eq 'packages.lock.json' } |
        Copy-Item -Destination (Join-Path $stage $folder)
}
foreach ($item in 'plugin.json','models.json') {
    Copy-Item -LiteralPath "$repo\plugins\intelligent-auto-tagger\$item" -Destination "$stage\plugins\intelligent-auto-tagger"
}
if (!(Test-Path -LiteralPath "$repo\.sdk\packages\SimpleFile.PluginSdk.dll")) {
    throw 'Run node scripts/build.mjs --sdk-only from the repository root first.'
}
Copy-Item -LiteralPath "$repo\.sdk\packages\SimpleFile.PluginSdk.dll" -Destination $sdk
Push-Location -LiteralPath $stage
try {
    $proj = "$tests\IntelligentAutoTagger.Tests.csproj"
    $locked = (!$RefreshLocks).ToString().ToLowerInvariant()
    dotnet restore $proj "-p:RestoreLockedMode=$locked"
    if ($LASTEXITCODE) { throw 'Restore failed.' }
    if ($RefreshLocks) {
        foreach ($folder in $ui,$tests) {
            Copy-Item -LiteralPath "$stage\$folder\packages.lock.json" -Destination "$repo\$folder"
        }
    }
    dotnet test $proj -c Release --no-restore --logger 'console;verbosity=detailed'
    if ($LASTEXITCODE) { throw 'Build or tests failed.' }
    $name = 'SumaFile.IntelligentAutoTagger'
    $archive = "$stage\target\marketplace\Release\$name.sfplugin"
    $zip = [IO.Compression.ZipFile]::OpenRead($archive)
    try {
        $expected = @('plugin.json',"$name.dll","$name.deps.json")
        if ($zip.Entries.Count -ne 3 -or (Compare-Object $expected $zip.Entries.FullName -CaseSensitive)) {
            throw 'Unexpected package contents.'
        }
        foreach ($item in $zip.Entries) {
            $original = if ($item.FullName -eq 'plugin.json') { "$stage\plugins\intelligent-auto-tagger\plugin.json" }
                else { "$stage\$ui\bin\Release\net10.0-windows10.0.19041.0\$($item.FullName)" }
            $stream = $item.Open()
            try {
                if ((Get-FileHash -InputStream $stream).Hash -ne (Get-FileHash -LiteralPath $original).Hash) {
                    throw "Wrong payload for $($item.FullName)."
                }
            } finally { $stream.Dispose() }
        }
    } finally { $zip.Dispose() }
    Write-Host "Validated $archive"
} finally { Pop-Location }
