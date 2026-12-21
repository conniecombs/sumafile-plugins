#requires -Version 7.2
[CmdletBinding()]
param(
    [ValidateSet(224,384)][int]$Resolution = 224,
    [string]$FromFolder,
    [Parameter(Mandatory)][string]$Destination
)
# The only networked setup step. Always use a fresh folder so a partial download cannot spoil an existing pack.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$pins = Get-Content -LiteralPath "$PSScriptRoot\..\plugins\intelligent-auto-tagger\models.json" -Raw | ConvertFrom-Json
$chosen = $pins.models | Where-Object side -EQ $Resolution
$folder = [IO.Path]::GetFullPath($Destination)
if (Test-Path -LiteralPath $folder) { throw 'Choose a new model folder.' }
New-Item -ItemType Directory -Path $folder | Out-Null
foreach ($asset in $pins.tokenizer,$chosen) {
    $name = $asset.file
    $source = if ($name -eq $chosen.file) { "onnx/$name" } else { $name }
    $url = "https://huggingface.co/$($chosen.repository)/resolve/$($chosen.revision)/$source"
    $out = Join-Path $folder $name
    if ($FromFolder) {
        Copy-Item -LiteralPath (Join-Path $FromFolder $name) -Destination "$out.partial"
    } else {
        Invoke-WebRequest -Uri $url -OutFile "$out.partial" -MaximumRetryCount 2
    }
    if ((Get-Item -LiteralPath "$out.partial").Length -ne $asset.size -or
        (Get-FileHash -LiteralPath "$out.partial" -Algorithm SHA256).Hash -ne $asset.sha256) {
        throw "Size or SHA-256 mismatch for $name. Leave this folder unused."
    }
    Rename-Item -LiteralPath "$out.partial" -NewName $name
}
Write-Host "Verified $($chosen.name). Choose this folder in Intelligent Auto-Tagger settings."
Write-Output $folder
