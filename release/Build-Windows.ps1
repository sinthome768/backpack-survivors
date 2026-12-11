param(
    [Parameter(Mandatory)][string]$Godot,
    [Parameter(Mandatory)][string]$Output,
    [string]$Vpk = 'vpk',
    [string]$Tag,
    [switch]$UsePreviousRelease
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true

$repoRoot = Split-Path $PSScriptRoot -Parent
if (!(Test-Path -LiteralPath (Join-Path $repoRoot 'BackpackSurvivors.sln'))) {
    throw 'Godot .NET export requires BackpackSurvivors.sln.'
}
$versionLine = Select-String -LiteralPath (Join-Path $repoRoot 'project.godot') -Pattern '^config/version="(\d+\.\d+\.\d+)"$'
if (!$versionLine) {
    throw 'Set application/config/version in project.godot to a version such as 0.1.1.'
}
$version = $versionLine.Matches[0].Groups[1].Value
if ($Tag -and $Tag -cne "v$version") {
    throw "Tag $Tag does not match project.godot version $version."
}

$gameDir = Join-Path $Output game
$packageDir = Join-Path $Output packages
if ((Test-Path -LiteralPath $gameDir) -or (Test-Path -LiteralPath $packageDir)) {
    throw 'Use a fresh output directory for each build.'
}
New-Item -ItemType Directory -Path $gameDir, $packageDir -Force | Out-Null

& $Godot --headless --path $repoRoot --editor --import
if ($LASTEXITCODE -ne 0) { throw 'Godot import failed.' }
& $Godot --headless --path $repoRoot --export-release 'Windows Desktop' (Join-Path $gameDir 'BackpackSurvivorsGame.exe')
if ($LASTEXITCODE -ne 0) { throw 'Godot export failed.' }
if (!(Get-ChildItem -LiteralPath $gameDir -Recurse -Filter 'BackpackSurvivors.dll')) {
    throw 'The Windows export is missing the game assembly.'
}

& dotnet publish (Join-Path $PSScriptRoot 'launcher/BackpackSurvivorsLauncher.csproj') -c Release -o $gameDir
if ($LASTEXITCODE -ne 0) { throw 'Launcher build failed.' }

if ($UsePreviousRelease) {
    $previous = & gh release list --exclude-drafts --exclude-pre-releases --limit 1 --json tagName --jq '.[].tagName'
    if ($LASTEXITCODE -ne 0) { throw 'Could not read previous GitHub releases.' }
    if ($previous) {
        & $Vpk download github --repoUrl 'https://github.com/sinthome768/backpack-survivors' -o $packageDir
        if ($LASTEXITCODE -ne 0) { throw 'Could not download the previous update package.' }
    }
}

& $Vpk pack -u BackpackSurvivors -v $version -p $gameDir -o $packageDir `
    --icon (Join-Path $repoRoot 'assets/pack/Backpack.ico') `
    --runtime win-x64 --mainExe BackpackSurvivorsLauncher.exe --packTitle 'Backpack Survivors'
if ($LASTEXITCODE -ne 0) { throw 'Velopack packaging failed.' }
