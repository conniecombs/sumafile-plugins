#requires -Version 7.2
[CmdletBinding()]
param(
    [Parameter(Mandatory)][string]$Destination,
    [string]$LocalSource
)

# Optional benchmark data only. No dependency from the plugin, installer or normal tests.
# The COCO terms apply to these assets. Keep the upstream attribution and license data beside them.
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$folder = [IO.Path]::GetFullPath($Destination)
if (Test-Path -LiteralPath $folder) { throw 'Choose a new folder outside the repository.' }
$source = if ($LocalSource) { (Resolve-Path -LiteralPath $LocalSource).Path } else { '' }
New-Item -ItemType Directory -Path $folder | Out-Null

$annotations = Join-Path $folder 'instances_val2017.json'
if ($source) {
    Copy-Item -LiteralPath (Join-Path $source 'instances_val2017.json') -Destination $annotations
} else {
    $url = 'https://huggingface.co/datasets/pcuenq/coco2017-instances/resolve/0d2b1478a7c692d6227612841b28512da3def874/instances_val2017.json'
    Invoke-WebRequest -Uri $url -MaximumRetryCount 2 -OutFile $annotations
}
if ((Get-FileHash -LiteralPath $annotations).Hash -ne 'E8C7F7908F1D7278341FAE127D0DA654F102F11BD7B21D8AEEFA635B8C810B6F') {
    throw 'The COCO annotation digest changed.'
}

$doc = [Text.Json.JsonDocument]::Parse([IO.File]::ReadAllText($annotations))
try {
    # Draw a stable subset without looking at the image, category, size or scores.
    [string[]]$names = foreach ($image in $doc.RootElement.GetProperty('images').EnumerateArray()) {
        $image.GetProperty('file_name').GetString()
    }
    $subset = $names | Sort-Object {
        [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::ASCII.GetBytes($_)))
    } | Select-Object -First 512
} finally { $doc.Dispose() }
$rows = $subset | ForEach-Object -ThrottleLimit 6 -Parallel {
    $ErrorActionPreference = 'Stop'
    if ($_ -cnotmatch '^[0-9]{12}\.jpg$') { throw 'Invalid image filename.' }
    $file = Join-Path $using:folder $_
    if ($using:source) {
        Copy-Item -LiteralPath (Join-Path $using:source $_) -Destination $file
    } else {
        Invoke-WebRequest -Uri "https://s3.amazonaws.com/images.cocodataset.org/val2017/$_" `
            -MaximumRetryCount 2 -TimeoutSec 45 -OutFile $file
    }
    "$_ $((Get-FileHash -LiteralPath $file).Hash)"
}
$index = ($rows | Sort-Object) -join "`n"
$hash = [Convert]::ToHexString([Security.Cryptography.SHA256]::HashData([Text.Encoding]::ASCII.GetBytes($index)))
if ($rows.Count -ne 512 -or $hash -ne '7B5AA17ED680CF801AF7E29EB8BC9AC2012CE6986E9BF66EAE62AA7358CA203C') {
    throw 'Incomplete or changed COCO sample. The benchmark requires the exact 512 JPEGs.'
}
Write-Output $folder
