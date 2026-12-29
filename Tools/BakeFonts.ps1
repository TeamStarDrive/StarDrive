<#
.SYNOPSIS
  Rebuilds the sharper _1p25x/_1p5x/_2x/_3x fonts for UI Scale (game/Content/Fonts/*_1p25x.xnb, *_1p5x.xnb, *_2x.xnb,
  *_3x.xnb) and the 1x Orbitron fonts from their .spritefont files.

.DESCRIPTION
  The original 1x fonts were baked by XNA 3.1 and are never rebuilt. Orbitron12, Orbitron16 and Orbitron20, which
  replaced Pirulen, are baked here at 1x too, every lowercase letter drawn as its capital, as Pirulen has capitals only,
  and without GDI+'s grid fitting, whose hinting crowds and thickens their letters at 12 pixels. The UI Scale fonts
  of Arial, Tahoma, Verdana and Consolas (Arial12Bold_2x, Tahoma10_1p5x, Consolas18_3x and the rest) are drawn with
  Liberation Sans and Liberation Mono, also without grid fitting, whose hinting spaces their letters unevenly.
  The Orbitron 1x fonts and every _1p25x/_1p5x/_2x/_3x font are baked with
  XnaStyleFontProcessor (Tools/XnaStyleFontProcessor), which draws text through GDI+ as XNA 3.1 did, so they
  look like the originals; MonoGame's own font processor draws letters visibly differently.

  Windows only, for GDI+: it uses the font files in game/Content/Fonts. Needs the .NET 6 runtime (dotnet-mgcb
  3.8.1.303 runs on it) and a .NET SDK.

.PARAMETER Fonts
  Only these fonts, e.g. -Fonts Arial12Bold,Tahoma10. Default: all.

.PARAMETER Scales
  Only these bakes, e.g. -Scales 1p5x. Default: all (1x for the Orbitron fonts, 1p25x, 1p5x, 2x, 3x).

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
function FontOf($name) { $name -replace $bake, '' }
function ScaleOf($name) { if ($name -match $bake) { ($name -split '_')[-1] } else { '1x' } }

# the 1x fonts baked here; the other 1x fonts are the original XNA 3.1 bakes
$oneX = 'Orbitron12', 'Orbitron16', 'Orbitron20'
# fonts drawn at every scale with their lowercase letters as capitals and without grid fitting
$allCaps = 'Orbitron12', 'Orbitron16', 'Orbitron20'
# fonts whose UI Scale bakes are drawn with Liberation Sans or Liberation Mono, without grid fitting
$liberation = 'Arial8Bold', 'Arial10', 'Arial11Bold', 'Arial12', 'Arial12Bold', 'Arial14Bold', 'Arial20Bold',
              'Tahoma10', 'Tahoma11', 'TahomaBold9', 'Verdana10', 'Verdana12', 'Verdana12Bold', 'Verdana14Bold',
              'Consolas18'

$sources = Get-ChildItem $fontDir -Filter '*.spritefont' |
    Where-Object { $_.BaseName -match $bake -or $oneX -contains $_.BaseName } |
    Where-Object { -not $Fonts -or ($Fonts -contains (FontOf $_.BaseName)) } |
    Where-Object { -not $Scales -or ($Scales -contains (ScaleOf $_.BaseName)) }
if (-not $sources) { throw "No .spritefont files to bake match '$Fonts' '$Scales'" }

$out = Join-Path $work 'out'
$obj = Join-Path $work 'obj'
Remove-Item $out, $obj -Recurse -Force -ErrorAction SilentlyContinue
$mgcbArgs = @("/outputDir:$out", "/intermediateDir:$obj", '/platform:Windows',
              '/profile:Reach', '/compress:True', "/reference:$processor", '/rebuild',
              '/importer:FontDescriptionImporter', '/processor:XnaStyleFontProcessor')
$capitals = $sources | Where-Object { $allCaps -contains (FontOf $_.BaseName) }
$unhinted = $sources | Where-Object { $liberation -contains (FontOf $_.BaseName) }
$plain    = $sources | Where-Object { $allCaps -notcontains (FontOf $_.BaseName) -and $liberation -notcontains (FontOf $_.BaseName) }
$mgcbArgs += '/processorParam:Widen=0', '/processorParam:AllCaps=False', '/processorParam:GridFit=True'
$mgcbArgs += $plain | ForEach-Object { '/build:' + $_.Name }
$mgcbArgs += '/processorParam:AllCaps=True', '/processorParam:GridFit=False'
$mgcbArgs += $capitals | ForEach-Object { '/build:' + $_.Name }
$mgcbArgs += '/processorParam:AllCaps=False', '/processorParam:GridFit=False'
$mgcbArgs += $unhinted | ForEach-Object { '/build:' + $_.Name }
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
