<#
.SYNOPSIS
  Rebuilds the sharper _1p25x/_1p5x/_2x/_3x fonts for UI Scale (game/Content/Fonts/*_1p25x.xnb, *_1p5x.xnb, *_2x.xnb,
  *_3x.xnb) from their .spritefont files.

.DESCRIPTION
  The original 1x fonts were baked by XNA 3.1 and are never rebuilt. The _1p25x/_1p5x/_2x/_3x fonts are baked with
  XnaStyleFontProcessor (Tools/XnaStyleFontProcessor), which draws text through GDI+ as XNA 3.1 did, so they
  look like the originals; MonoGame's own font processor draws letters visibly differently.

  Windows only: it uses the fonts installed with Windows (Arial, Tahoma, Verdana, Consolas) and the font
  files in game/Content/Fonts. Needs the .NET 6 runtime (dotnet-mgcb 3.8.1.303 runs on it) and a .NET SDK.

.PARAMETER Fonts
  Only these fonts, e.g. -Fonts Arial12Bold,Tahoma10. Default: all.

.PARAMETER Scales
  Only these bakes, e.g. -Scales 1p5x. Default: all (1p25x, 1p5x, 2x, 3x).

.EXAMPLE
  pwsh Tools/BakeFonts.ps1
#>
param([string[]]$Fonts, [string[]]$Scales)
$ErrorActionPreference = 'Stop'

$root      = Split-Path $PSScriptRoot -Parent
$fontDir   = Join-Path $root 'game/Content/Fonts'
$project   = Join-Path $PSScriptRoot 'XnaStyleFontProcessor/XnaStyleFontProcessor.csproj'
$processor = Join-Path $PSScriptRoot 'XnaStyleFontProcessor/bin/Release/XnaStyleFontProcessor.dll'
$work      = Join-Path ([IO.Path]::GetTempPath()) 'StarDrive-BakeFonts'
$toolDir   = Join-Path $work 'mgcb'
$mgcb      = Join-Path $toolDir 'mgcb.exe'

dotnet build $project -c Release -v:q -nologo
if ($LASTEXITCODE) { throw 'Building XnaStyleFontProcessor failed' }

if (-not (Test-Path $mgcb)) {
    dotnet tool install dotnet-mgcb --version 3.8.1.303 --tool-path $toolDir
    if ($LASTEXITCODE) { throw 'Installing dotnet-mgcb failed' }
}

$bake = '_(\d|1p25|1p5)x$'
$sources = Get-ChildItem $fontDir -Filter '*x.spritefont' | Where-Object { $_.BaseName -match $bake } |
    Where-Object { -not $Fonts -or ($Fonts -contains ($_.BaseName -replace $bake, '')) } |
    Where-Object { -not $Scales -or ($Scales -contains ($_.BaseName -split '_')[-1]) }
if (-not $sources) { throw "No _1p25x/_1p5x/_2x/_3x .spritefont files match '$Fonts' '$Scales'" }

# bakes whose letters are drawn with their strokes widened by half a pixel
$widened = 'Arial8Bold_1p25x', 'Arial10_1p25x', 'Arial12_1p25x', 'Tahoma10_1p25x', 'Tahoma11_1p25x', 'Verdana10_1p25x', 'Verdana12_1p25x'

$out = Join-Path $work 'out'
Remove-Item $out -Recurse -Force -ErrorAction SilentlyContinue
$mgcbArgs = @("/outputDir:$out", "/intermediateDir:$(Join-Path $work 'obj')", '/platform:Windows',
              '/profile:Reach', '/compress:True', "/reference:$processor", '/rebuild',
              '/importer:FontDescriptionImporter', '/processor:XnaStyleFontProcessor')
$mgcbArgs += '/processorParam:Widen=0'
$mgcbArgs += $sources | Where-Object { $widened -notcontains $_.BaseName } | ForEach-Object { '/build:' + $_.Name }
$mgcbArgs += '/processorParam:Widen=0.5'
$mgcbArgs += $sources | Where-Object { $widened -contains $_.BaseName } | ForEach-Object { '/build:' + $_.Name }
Push-Location $fontDir
try {
    & $mgcb @mgcbArgs
    if ($LASTEXITCODE) { throw 'mgcb failed: the game''s fonts are unchanged' }
}
finally
{
    Pop-Location
    Remove-Item (Join-Path $fontDir '.mgstats') -ErrorAction SilentlyContinue
}

foreach ($s in $sources) {
    $xnb = Join-Path $out ($s.BaseName + '.xnb')
    if (-not (Test-Path $xnb)) { throw "mgcb made no $($s.BaseName).xnb" }
    Copy-Item $xnb (Join-Path $fontDir ($s.BaseName + '.xnb')) -Force
}
Write-Host "Baked $($sources.Count) fonts into $fontDir"
