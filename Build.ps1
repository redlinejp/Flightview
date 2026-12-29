#Requires -Version 5.1
<#
.SYNOPSIS
    Compile Flightview using the assemblies in a local Nuclear Option installation.
.DESCRIPTION
    No downloads, game launch or installation. Only the bin folder in this
    checkout receives output. Run on 64-bit Windows with BepInEx 5 installed.
#>
[CmdletBinding()]
param([Parameter(Mandatory)][ValidateNotNullOrEmpty()][string]$GameDir)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$game = (Get-Item -LiteralPath $GameDir).FullName
$managed = Join-Path $game 'NuclearOption_Data\Managed'
$core = Join-Path $game 'BepInEx\core'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'The 64-bit .NET Framework C# compiler is required.'
}
$gameReferences = @(
    'mscorlib'
    'System'
    'System.Core'
    'netstandard'
    'UnityEngine'
    'UnityEngine.CoreModule'
    'UnityEngine.TextCoreFontEngineModule'
    'UnityEngine.TextCoreTextEngineModule'
    'UnityEngine.UI'
    'UnityEngine.UIModule'
    'Unity.TextMeshPro'
    'UnityEngine.ImageConversionModule'
    'UnityEngine.PhysicsModule'
    'UnityEngine.IMGUIModule'
    'UnityEngine.InputLegacyModule'
    'UnityEngine.TextRenderingModule'
    'Unity.RenderPipelines.Universal.Runtime'
    'Unity.RenderPipelines.Core.Runtime'
    'UnityEngine.XRModule'
    'Assembly-CSharp'
    'Mirage'
    'Rewired_Core'
    'UniTask'
    'com.rlabrecque.steamworks.net'
)
$loaderReferences = @('BepInEx', '0Harmony', 'Mono.Cecil')
$references = @(
    foreach ($name in $gameReferences) { Join-Path $managed "$name.dll" }
    foreach ($name in $loaderReferences) { Join-Path $core "$name.dll" }
)
$referenceArgs = foreach ($path in $references) {
    if (!(Test-Path -LiteralPath $path -PathType Leaf)) {
        throw "Missing reference $path. Check the game folder, game version and BepInEx installation."
    }
    "/reference:$path"
}
$resourceArgs = @()

$sources = @(Get-ChildItem -LiteralPath (Join-Path $PSScriptRoot 'src') -Filter '*.cs' -File |
    Sort-Object Name | ForEach-Object FullName)
if ($sources.Count -eq 0) { throw 'Missing C# sources.' }
$bin = Join-Path $PSScriptRoot 'bin'
[void][IO.Directory]::CreateDirectory($bin)
$output = Join-Path $bin 'Flightview.dll'
& $compiler /nologo /noconfig /nostdlib+ /optimize+ /warnaserror+ /target:library "/out:$output" @referenceArgs @resourceArgs @sources
if ($LASTEXITCODE -ne 0) { throw "Compilation failed with exit code $LASTEXITCODE." }
Write-Output "Built $output"
