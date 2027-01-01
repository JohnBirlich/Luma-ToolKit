# Run in PowerShell 7 from a clean checkout after publishing the single-file launcher.
param(
    [Parameter(Mandatory)][string]$Executable,
    [Parameter(Mandatory)][string]$Destination,
    [ValidateSet('Full','Offline','Both')][string]$Edition='Both',
    [string]$ModuleCache,
    [string]$PawnInstaller,
    [switch]$FetchMissing
)
$ErrorActionPreference='Stop'
$root=Split-Path $PSScriptRoot
$manifest=Join-Path $root 'src/LumaToolKit.Core/Converter/modules.json'
$files=Get-Content $manifest -Raw | ConvertFrom-Json
$version=([xml](Get-Content (Join-Path $root 'Directory.Build.props') -Raw)).Project.PropertyGroup.ToolkitVersion
if((Get-Item $Executable).VersionInfo.ProductVersion -ne $version){throw 'EXE version mismatch'}
$Executable=(Resolve-Path $Executable).Path
$dest=(New-Item $Destination -ItemType Directory -Force).FullName
if($Edition -ne 'Full'){
    if(!$ModuleCache){throw 'Provide a module cache'}
    $cache=(New-Item $ModuleCache -ItemType Directory -Force).FullName
    foreach($f in $files){
        if($f.file -ne [IO.Path]::GetFileName($f.file) -or $f.url -notlike 'https://*'){throw 'Invalid module entry'}
        $path=Join-Path $cache $f.file
        if(!(Test-Path -LiteralPath $path) -and $FetchMissing){
            $part=$path+'.'+[guid]::NewGuid().ToString('N')+'.part'
            try{
                Invoke-WebRequest $f.url -OutFile $part
                if((Get-FileHash $part).Hash -ne $f.sha256){throw $f.file}
                [IO.File]::Move($part,$path)
            }finally{if(Test-Path -LiteralPath $part){Remove-Item -LiteralPath $part}}
        }
        if((Get-Item -LiteralPath $path).Length -ne $f.size -or (Get-FileHash $path).Hash -ne $f.sha256){throw $f.file}
    }
    if($PawnInstaller){
        $PawnInstaller=(Resolve-Path -LiteralPath $PawnInstaller).Path
        if((Get-FileHash $PawnInstaller).Hash -ne '1F519A22E47187F70A1379A48CA604981C4FCF694F4E65B734AAA74A9FBA3032'){throw 'PawnIO hash'}
        $sig=Get-AuthenticodeSignature $PawnInstaller
        if($sig.Status -ne 'Valid' -or $sig.SignerCertificate.Thumbprint -ne 'F380DCC9F706E2756A5047B832FFE719E1BC35F5'){throw 'PawnIO signature'}
    }
}
foreach($type in 'Full','Offline'){
    if($Edition -ne 'Both' -and $Edition -ne $type){continue}
    $name="LTK-$type-v$version-win-x64.zip"
    $zip=Join-Path $dest $name
    if(Test-Path $zip){throw "Already exists $zip"}
    $temp=$zip+'.'+[guid]::NewGuid().ToString('N')+'.part'
    $entries=[ordered]@{'Luma-ToolKit.exe'=$Executable}
    foreach($file in 'apps.json','sources.json','profiles.json','README.txt','README.en.txt'){
        $entries[$file]=Join-Path $root "src/LumaToolKit/Defaults/$file"
    }
    $entries['LICENSE']=Join-Path $root 'LICENSE'
    $entries['THIRD_PARTY_NOTICES.txt']=Join-Path $root 'THIRD_PARTY_NOTICES.txt'
    $entries['CONVERTER.md']=Join-Path $root 'docs/CONVERTER.md'
    $entries['Modules/manifest.json']=$manifest
    $entries['Modules/formats.json']=Join-Path $root 'src/LumaToolKit.Core/Converter/routes.json'
    if($type -eq 'Offline'){
        $entries['Modules/Offline.flag']=Join-Path $root 'scripts/Offline.flag'
        if($PawnInstaller){$entries['PawnIO_setup.exe']=$PawnInstaller}
        foreach($f in $files){$entries["Modules/Converter/$($f.file)"]=Join-Path $cache $f.file}
    }
    $z=[IO.Compression.ZipFile]::Open($temp,'Create')
    try{
        foreach($item in $entries.GetEnumerator()){
            $compression=if($item.Key -like 'Modules/Converter/*'){'NoCompression'}else{'Optimal'}
            [void][IO.Compression.ZipFileExtensions]::CreateEntryFromFile($z,$item.Value,('PortableLauncher/'+$item.Key),$compression)
        }
    }finally{$z.Dispose()}
    $z=[IO.Compression.ZipFile]::OpenRead($temp)
    try{
        if($z.Entries.Count -ne $entries.Count){throw 'File count mismatch'}
        foreach($item in $entries.GetEnumerator()){
            $stream=$z.GetEntry('PortableLauncher/'+$item.Key).Open()
            try{if((Get-FileHash -InputStream $stream).Hash -ne (Get-FileHash $item.Value).Hash){throw $item.Key}}
            finally{$stream.Dispose()}
        }
    }finally{$z.Dispose()}
    [IO.File]::Move($temp,$zip)
    "$((Get-FileHash $zip).Hash)  $name" | Tee-Object -FilePath (Join-Path $dest 'SHA256SUMS.txt') -Append
}
