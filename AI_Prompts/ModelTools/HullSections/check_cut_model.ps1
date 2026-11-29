# Checks a hull model cut into parts.
#
#   .\check_cut_model.ps1 -Fbx <cut.fbx> [-Original <uncut.fbx>] [-TexturesFrom <its game folder>]
#                                                                      the file itself, as the game reads it (no build)
#   .\check_cut_model.ps1 -Hull <hull name or model path part> [-Mod "<mod folder name>"] [-Repo <checkout>]
#                                                                      the installed model in game: part map, thrusters,
#                                                                      designs, burnt insides (builds the unit tests)
# Both can be given at once. The in-game half needs a StarDrive BlackBox source checkout (-Repo, by default the one
# these tools sit in) with the model installed in its game folder. It copies ZzCutModelProbe.cs into the unit tests,
# adds it to the test project, builds, runs it and takes both out again; StarDrive must be closed. The build
# overwrites game\StarDrive.dll, so rebuild your own configuration before playing. Exit code 1 when any ERROR is found.
param(
    [string]$Fbx,
    [string]$Original,
    [string]$TexturesFrom,
    [string]$Hull,
    [string]$Mod = "",
    [string]$Repo = ""
)

$Here = $PSScriptRoot
$failed = $false

if (-not $Fbx -and -not $Hull) {
    Get-Content "$Here\check_cut_model.ps1" -TotalCount 11
    exit 2
}

if ($Fbx) {
    $pyArgs = @('-I', "$Here\..\Shared\check_cut_fbx.py", $Fbx)
    if ($Original) { $pyArgs += $Original }
    if ($TexturesFrom) { $pyArgs += @('--textures-from', $TexturesFrom) }
    $python = 'python'
    if (Get-Command py -ErrorAction SilentlyContinue) { $python = 'py' }
    & $python @pyArgs
    if ($LASTEXITCODE -ne 0) { $failed = $true }
}

if ($Hull) {
    if (-not $Repo) { $Repo = Join-Path $Here '..\..\..' }
    if (-not (Test-Path (Join-Path $Repo 'UnitTests\SDUnitTests.csproj'))) {
        Write-Host "No StarDrive BlackBox source checkout at '$Repo': give -Repo <checkout> for the in-game check."
        exit 2
    }
    $Repo = (Resolve-Path $Repo).Path
    if (Get-Process StarDrive -ErrorAction SilentlyContinue) {
        Write-Host 'StarDrive is running, and the build needs the game files it holds. Close it and run this again.'
        exit 2
    }
    $probe = "$Repo\UnitTests\Graphics\ZzCutModelProbe.cs"
    $csproj = "$Repo\UnitTests\SDUnitTests.csproj"
    $out = Join-Path ([IO.Path]::GetTempPath()) 'cut_check_report.txt'
    if (Test-Path $probe) {
        Write-Host "$probe is already there: an earlier run did not clean up. Delete it and its line in SDUnitTests.csproj."
        exit 2
    }
    $utf8 = New-Object System.Text.UTF8Encoding($false, $true)
    $before = [IO.File]::ReadAllBytes($csproj)
    $bom = $before.Length -ge 3 -and $before[0] -eq 0xEF -and $before[1] -eq 0xBB -and $before[2] -eq 0xBF
    $start = 0
    if ($bom) { $start = 3 }
    $text = $utf8.GetString($before, $start, $before.Length - $start)
    $nl = "`n"
    if ($text.Contains("`r`n")) { $nl = "`r`n" }
    $anchor = '    <Compile Include="Graphics\ShipPartsTests.cs" />'
    $line = '    <Compile Include="Graphics\ZzCutModelProbe.cs" />'
    $at = $text.IndexOf($anchor)
    if ($at -lt 0) {
        Write-Host "SDUnitTests.csproj has no line '$anchor' to put the probe after."
        exit 2
    }
    $insert = $nl + $line
    $text = $text.Insert($at + $anchor.Length, $insert)
    function Write-Csproj([string]$content) {
        $body = $utf8.GetBytes($content)
        if ($bom) { $body = [byte[]](@(0xEF, 0xBB, 0xBF) + $body) }
        [IO.File]::WriteAllBytes($csproj, $body)
    }
    Push-Location $Repo
    try {
        Copy-Item "$Here\ZzCutModelProbe.cs" $probe
        (Get-Item $probe).LastWriteTime = Get-Date
        Write-Csproj $text
        Write-Host "Building the unit tests with the probe..."
        $build = dotnet build UnitTests\SDUnitTests.csproj -c Debug --nologo -v q
        if ($LASTEXITCODE -ne 0) {
            $build | Select-String 'error' | Select-Object -First 10 | ForEach-Object { Write-Host $_.Line }
            $failed = $true
        }
        else {
            if (Test-Path $out) { Remove-Item $out }
            $env:CUT_HULL = $Hull
            $env:CUT_MOD = $Mod
            $env:CUT_OUT = $out
            $test = dotnet test UnitTests/SDUnitTests.csproj --no-build --nologo --filter "FullyQualifiedName~ZzCutModelProbe"
            if (Test-Path $out) {
                $report = Get-Content $out
                $report | ForEach-Object { Write-Host $_ }
                if ($report | Select-String '^  ERROR') { $failed = $true }
            }
            else {
                $test | ForEach-Object { Write-Host $_ }
                $failed = $true
            }
        }
    }
    finally {
        Pop-Location
        $now = $utf8.GetString([IO.File]::ReadAllBytes($csproj), $start, [IO.File]::ReadAllBytes($csproj).Length - $start)
        $i = $now.IndexOf($insert)
        if ($i -ge 0) { Write-Csproj $now.Remove($i, $insert.Length) }
        if (Test-Path $probe) { Remove-Item $probe }
        $after = [IO.File]::ReadAllBytes($csproj)
        if ([Convert]::ToBase64String($after) -ne [Convert]::ToBase64String($before)) {
            Write-Host "NOTE: SDUnitTests.csproj differs from before the run (changed meanwhile?): check git diff."
        }
        (Get-Item $csproj).LastWriteTime = Get-Date
        dotnet build-server shutdown | Out-Null
        Write-Host "The test build overwrote game\StarDrive.dll: rebuild your own configuration before playing."
    }
}

if ($failed) { exit 1 }
exit 0
