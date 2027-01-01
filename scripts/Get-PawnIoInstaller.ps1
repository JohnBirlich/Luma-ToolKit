param(
    [Parameter(Mandatory)][string]$DestinationDirectory,
    [string]$SourcePath
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$spec = Get-Content -LiteralPath (Join-Path $root 'src/LumaToolKit.Core/Services/PawnIoInstallerPackage.cs') -Raw
function Extract([string]$pattern) {
    $m = [regex]::Match($spec,$pattern)
    if (-not $m.Success) { throw 'PawnIO package specification missing' }
    $m.Groups[1].Value
}
$hash = Extract 'const string Sha256 = "([0-9A-F]{64})"'
$thumb = Extract 'const string SignerThumbprint = "([0-9A-F]{40})"'
$size = [int](Extract 'const int Size = ([0-9]+)')
$url = Extract 'DownloadUri = new\("(https://github\.com/namazso/PawnIO\.Setup/releases/download/[^"]+/PawnIO_setup\.exe)"\)'
if (-not (Test-Path -LiteralPath $DestinationDirectory -PathType Container)) { throw 'Destination directory must exist' }
$destination = Join-Path (Resolve-Path -LiteralPath $DestinationDirectory).Path 'PawnIO_setup.exe'
if (Test-Path -LiteralPath $destination) { throw 'Destination exists; refusing to overwrite' }
$temp = Join-Path ([IO.Path]::GetTempPath()) ('ltk-pawnio-' + [guid]::NewGuid().ToString('N') + '.exe')
try {
    if ($SourcePath) { Copy-Item -LiteralPath $SourcePath -Destination $temp }
    else { Invoke-WebRequest -Uri $url -OutFile $temp }
    if ((Get-Item -LiteralPath $temp).Length -ne $size -or (Get-FileHash -LiteralPath $temp -Algorithm SHA256).Hash -ne $hash) { throw 'PawnIO size/hash mismatch' }
    $signature = Get-AuthenticodeSignature -LiteralPath $temp
    if ($signature.Status -ne 'Valid' -or $signature.SignerCertificate.Thumbprint -ne $thumb) { throw 'PawnIO signature mismatch' }
    [IO.File]::Copy($temp,$destination,$false)
    if ((Get-FileHash -LiteralPath $destination -Algorithm SHA256).Hash -ne $hash) { throw 'PawnIO copy hash mismatch' }
    Write-Host "Verified official PawnIO installer: $destination"
} finally {
    if (Test-Path -LiteralPath $temp) { Remove-Item -LiteralPath $temp -Force }
}
