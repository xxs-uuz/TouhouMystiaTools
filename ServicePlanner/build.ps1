param(
    [switch]$Install,
    [string]$GameRoot = (Split-Path $PSScriptRoot),
    [ValidateSet('ServicePlanner','PantryConsole','NormalSaveSlots')]
    [string]$Module = 'ServicePlanner'
)
$ErrorActionPreference='Stop'
$root=(Resolve-Path -LiteralPath $GameRoot).Path
$source=Join-Path (Split-Path $PSScriptRoot) $Module
$core=Join-Path $root 'BepInEx/core'
$interop=Join-Path $root 'BepInEx/interop'
$plugins=Join-Path $root 'BepInEx/plugins'
$meta=(Get-Item "$plugins/MetaMystia-v0.32.0.dll").FullName
$tmp=Join-Path ([IO.Path]::GetTempPath()) 'MystiaRareServiceBuild'
[void][IO.Directory]::CreateDirectory($tmp)
[void][Reflection.Assembly]::LoadFrom("$core/Mono.Cecil.dll")
$metaAssembly=[Mono.Cecil.ModuleDefinition]::ReadModule($meta)
$references=@($meta)
foreach($dep in 'system.commandline','metamystia.common','metamystia.network'){
    $res=$metaAssembly.Resources|Where-Object Name -eq "costura.$dep.dll.compressed"
    $out=Join-Path $tmp "$dep.dll"
    $inputStream=$res.GetResourceStream()
    $deflate=[IO.Compression.DeflateStream]::new($inputStream,[IO.Compression.CompressionMode]::Decompress)
    $dest=[IO.File]::Create($out)
    try{$deflate.CopyTo($dest)}finally{$dest.Dispose();$deflate.Dispose();$inputStream.Dispose()}
    $references+=$out
}
$metaAssembly.Dispose()
$references+=Join-Path $root 'dotnet/Microsoft.Win32.Primitives.dll'
$references+=Get-ChildItem "$root/dotnet/*.dll" | Where-Object {$_.Name -match '^(System\.|netstandard\.dll|mscorlib\.dll)' -and $_.Name -notmatch 'Native\.dll'} | ForEach-Object FullName
$references+=Get-ChildItem "$core/*.dll" | Where-Object {$_.Name -match '^(BepInEx|0Harmony|Il2CppInterop.Runtime)'} | ForEach-Object FullName
$references+=Get-ChildItem "$interop/*.dll" | Where-Object {$_.Name -match '^(Assembly-CSharp|Il2Cppmscorlib|Il2CppSystem|DEYU\.|UnityEngine\.|Unity\.)'} | ForEach-Object FullName
$dotnet=(Get-Command dotnet).Source
$sdk=(& $dotnet --version).Trim()
$csc=Join-Path (Split-Path $dotnet) "sdk/$sdk/Roslyn/bincore/csc.dll"
$names=@{ServicePlanner='Mystia.RareService';PantryConsole='Mystia.PantryConsole';NormalSaveSlots='Mystia.NormalSaveSlots.23158340'}
$dll=Join-Path $tmp ($names[$Module]+'.dll')
& $dotnet $csc /nologo /noconfig /nostdlib+ /target:library /optimize+ "/out:$dll" @($references|ForEach-Object {"/r:$_"}) @(Get-ChildItem "$source/*.cs"|ForEach-Object FullName)
if($LASTEXITCODE){throw 'Compile failed'}
if($Install){
    if(Get-Process -Name 'Touhou Mystia Izakaya' -ErrorAction SilentlyContinue){throw 'Close game before installing'}
    Copy-Item $dll $plugins
    Get-FileHash "$plugins/Mystia.RareService.dll"
}else{$dll}
