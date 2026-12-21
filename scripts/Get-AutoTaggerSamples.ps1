#requires -Version 7.2
[CmdletBinding()]
param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
# Public test fixtures only. This script is never called by the plugin.
$hashes = [ordered]@{
    'chelsea.png' = '596AA1E7CB875EB79F437E310381D26B338A81C2DA23439704A73C4651E8C4BB'
    'dog.jpg' = 'F3F87BB8AB3C26C7ECFD3AC60421D7F32B0503D1D6C5BAF8BAC42ED93D86351A'
    'coffee.png' = 'CC02F8CA188B167C775A7101B5D767D1E71792CF762C33D6FA15A4599B5A8DE7'
    'astronaut.png' = '88431CD9653CCD539741B555FB0A46B61558B301D4110412B5BC28B5E3EA6CB5'
    'rocket.jpg' = 'C2DD0DE7C538DF8D111E479619B129464D0269D0AE5FD18CA91D33A7FDFEA95C'
    'camera.png' = 'B0793D2ADDA0FA6AE899C03989482BFF9A42D3D5690FC7E3648F2795D730C23A'
}
$folder = [IO.Path]::GetFullPath($Destination)
if (Test-Path -LiteralPath $folder) { throw 'Choose a new sample folder.' }
New-Item -ItemType Directory -Path $folder | Out-Null
foreach ($file in $hashes.Keys) {
    $url = if ($file -eq 'dog.jpg') { 'https://raw.githubusercontent.com/pytorch/hub/master/images/dog.jpg' }
        else { "https://raw.githubusercontent.com/scikit-image/scikit-image/v0.24.0/skimage/data/$file" }
    $out = Join-Path $folder $file
    Invoke-WebRequest -Uri $url -OutFile $out -MaximumRetryCount 2
    if ((Get-FileHash -LiteralPath $out).Hash -ne $hashes[$file]) { throw "Changed test fixture $file" }
}
Write-Output $folder
