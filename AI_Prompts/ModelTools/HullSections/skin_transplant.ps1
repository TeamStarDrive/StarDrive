# Gives a static cut of an animated model the original's bones, weights, material and animation, then checks the result
# moves exactly like the original. Usage: skin_transplant.ps1 -Original <animated.fbx> -Cut <blender cut.fbx> -Out <new.fbx>
# [-Repo <checkout>]. Needs a StarDrive BlackBox source checkout (-Repo, by default the one these tools sit in).
# Overwrites game\StarDrive.dll (test build): rebuild your own configuration before playing.
param([Parameter(Mandatory)][string]$Original, [Parameter(Mandatory)][string]$Cut, [Parameter(Mandatory)][string]$Out,
      [string]$Repo = "")
$Here = Split-Path -Parent $MyInvocation.MyCommand.Path
if (-not $Repo) { $Repo = Join-Path $Here '..\..\..' }
if (-not (Test-Path (Join-Path $Repo 'UnitTests\SDUnitTests.csproj'))) { Write-Host "No StarDrive BlackBox source checkout at '$Repo': give -Repo <checkout>."; exit 2 }
$Repo = (Resolve-Path $Repo).Path
if (Get-Process StarDrive -ErrorAction SilentlyContinue) { Write-Host 'StarDrive is running.'; exit 2 }
$Original = (Resolve-Path $Original).Path
$Cut = (Resolve-Path $Cut).Path
$Out = [IO.Path]::GetFullPath($Out)
if ($Out -ieq $Original -or $Out -ieq $Cut) { Write-Host '-Out must be a new file, not the original or the cut.'; exit 2 }
$names = 'ZzSkinTransplant', 'ZzSkinRoundTripProbe'
$csproj = "$Repo\UnitTests\SDUnitTests.csproj"
foreach ($n in $names) { if (Test-Path "$Repo\UnitTests\Graphics\$n.cs") { Write-Host "$n.cs already in UnitTests\Graphics."; exit 2 } }
$utf8 = New-Object System.Text.UTF8Encoding($false, $true)
$before = [IO.File]::ReadAllBytes($csproj)
$bom = $before.Length -ge 3 -and $before[0] -eq 0xEF -and $before[1] -eq 0xBB -and $before[2] -eq 0xBF
$start = 0
if ($bom) { $start = 3 }
$text = $utf8.GetString($before, $start, $before.Length - $start)
$nl = "`n"
if ($text.Contains("`r`n")) { $nl = "`r`n" }
$anchor = '    <Compile Include="Graphics\ShipPartsTests.cs" />'
$insert = ''
foreach ($n in $names) { $insert += $nl + "    <Compile Include=`"Graphics\$n.cs`" />" }
$at = $text.IndexOf($anchor)
if ($at -lt 0) { Write-Host 'anchor missing in SDUnitTests.csproj'; exit 2 }
function Write-Csproj([string]$content) {
    $body = $utf8.GetBytes($content)
    if ($bom) { $body = [byte[]](@(0xEF, 0xBB, 0xBF) + $body) }
    [IO.File]::WriteAllBytes($csproj, $body)
}
$work = Join-Path ([IO.Path]::GetTempPath()) 'skin_transplant'
New-Item -ItemType Directory -Force $work | Out-Null
# the native loader picks the format by extension
if ([IO.Path]::GetExtension($Original) -ne '.fbx') { Copy-Item $Original "$work\original.fbx" -Force; $Original = "$work\original.fbx" }
if ([IO.Path]::GetExtension($Cut) -ne '.fbx') { Copy-Item $Cut "$work\cut.fbx" -Force; $Cut = "$work\cut.fbx" }
$failed = $false
Push-Location $Repo
try {
    foreach ($n in $names) { Copy-Item "$Here\$n.cs" "$Repo\UnitTests\Graphics\$n.cs" }
    Write-Csproj $text.Insert($at + $anchor.Length, $insert)
    Write-Host 'Building the unit tests with the transplant...'
    $build = dotnet build UnitTests\SDUnitTests.csproj -c Debug --nologo -v q
    if ($LASTEXITCODE -ne 0) { $build | Select-String 'error' | Select-Object -First 15 | ForEach-Object { Write-Host $_.Line }; $failed = $true }
    else {
        $tmp = Join-Path $work ([IO.Path]::GetFileName($Out))
        foreach ($f in $tmp, "$work\transplant.txt", "$work\compare.txt") { if (Test-Path $f) { Remove-Item $f } }
        $env:SKIN_ORIG = $Original; $env:SKIN_CUT = $Cut; $env:SKIN_OUT = $tmp; $env:SKIN_LOG = "$work\transplant.txt"
        $test = dotnet test UnitTests/SDUnitTests.csproj --no-build --nologo --filter 'FullyQualifiedName~ZzSkinTransplant'
        $transplantExit = $LASTEXITCODE
        if (Test-Path "$work\transplant.txt") { Get-Content "$work\transplant.txt" | ForEach-Object { Write-Host $_ } }
        if ($transplantExit -ne 0 -or -not (Test-Path $tmp)) { $test | Select-String 'Assert|Failed|Exception' | Select-Object -First 8 | ForEach-Object { Write-Host $_.Line }; $failed = $true }
        else {
            $env:SKIN_A = $Original; $env:SKIN_B = $tmp; $env:SKIN_OUT = "$work\compare.txt"
            $test = dotnet test UnitTests/SDUnitTests.csproj --no-build --nologo --filter 'FullyQualifiedName~ZzSkinRoundTripProbe'
            $compareExit = $LASTEXITCODE
            if ($compareExit -ne 0 -or -not (Test-Path "$work\compare.txt")) { $test | Select-Object -Last 15 | ForEach-Object { Write-Host $_ }; $failed = $true }
            else {
                $c = Get-Content "$work\compare.txt"
                Write-Host 'Against the original:'
                $c | Select-String -CaseSensitive 'vertex match|not on A|triangles:|other diagonal|do not sum|MISSING|DIFFERS|  t=|B parts|part move' | ForEach-Object { Write-Host $_.Line }
                $bad = $c | Select-String -CaseSensitive 'MISSING|DIFFERS'
                $tri = $c | Select-String 'flipped (\d+), missing (\d+)'
                if ($bad -or -not $tri -or $tri.Matches[0].Groups[1].Value -ne '0' -or $tri.Matches[0].Groups[2].Value -ne '0') { $failed = $true }
                $samples = @($c | Select-String 'A vs B: max\s+(\S+)')
                if ($samples.Count -eq 0) { Write-Host 'The comparison holds no animation samples, so nothing shows the result moves like the original.'; $failed = $true }
                foreach ($line in $samples) {
                    $err = 0.0
                    $read = [double]::TryParse($line.Matches[0].Groups[1].Value, [Globalization.NumberStyles]::Float, [Globalization.CultureInfo]::InvariantCulture, [ref]$err)
                    if (-not $read -or [double]::IsNaN($err) -or $err -gt 0.01) { $failed = $true }
                }
                if ($failed) { Write-Host "NOT the same as the original: see above. Nothing copied to $Out; the result is $tmp." }
                else {
                    New-Item -ItemType Directory -Force ([IO.Path]::GetDirectoryName($Out)) | Out-Null
                    if ((Test-Path -LiteralPath $Out) -and -not (Test-Path -LiteralPath "$Out.bak")) {
                        Copy-Item -LiteralPath $Out -Destination "$Out.bak" -ErrorAction Stop
                        Write-Host "The earlier $Out is kept as $Out.bak"
                    }
                    Copy-Item -LiteralPath $tmp -Destination $Out -Force -ErrorAction Stop
                    Write-Host "Moves exactly like the original. Written to $Out"
                }
            }
        }
    }
}
finally {
    Pop-Location
    $now = [IO.File]::ReadAllBytes($csproj)
    $nowText = $utf8.GetString($now, $start, $now.Length - $start)
    $i = $nowText.IndexOf($insert)
    if ($i -ge 0) { Write-Csproj $nowText.Remove($i, $insert.Length) }
    foreach ($n in $names) { if (Test-Path "$Repo\UnitTests\Graphics\$n.cs") { Remove-Item "$Repo\UnitTests\Graphics\$n.cs" } }
    $after = [IO.File]::ReadAllBytes($csproj)
    if ([Convert]::ToBase64String($after) -ne [Convert]::ToBase64String($before)) { Write-Host 'NOTE: SDUnitTests.csproj differs from before the run: check git diff.' }
    dotnet build-server shutdown | Out-Null
    Write-Host 'The test build overwrote game\StarDrive.dll: rebuild your own configuration before playing.'
}
if ($failed) { exit 1 }
