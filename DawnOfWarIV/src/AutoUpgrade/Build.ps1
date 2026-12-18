param([string]$GameDir = $env:DOW4_GAME_DIR, [string]$DotNetPath = 'dotnet')
& (Join-Path $PSScriptRoot '..\..\build.ps1') -GameDir $GameDir -Mod AutoUpgrade -DotNetPath $DotNetPath
