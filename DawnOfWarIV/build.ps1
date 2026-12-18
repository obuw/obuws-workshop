param(
	[string]$GameDir = $env:DOW4_GAME_DIR,
	[ValidateSet('All','AutoUpgrade','SkirmishMemory','UpgradeAvailable')][string]$Mod = 'All',
	[string]$DotNetPath = 'dotnet'
)
$ErrorActionPreference = 'Stop'
if ([string]::IsNullOrWhiteSpace($GameDir)) { throw 'Pass -GameDir or set DOW4_GAME_DIR.' }
$GameDir = (Resolve-Path -LiteralPath $GameDir).Path
foreach ($relative in @('GameAssembly.dll','BepInEx\interop\KingArt.BattleLib.Public.dll','BepInEx\core\BepInEx.Core.dll')) {
	if (!(Test-Path -LiteralPath (Join-Path $GameDir $relative))) { throw "Missing game dependency: $relative" }
}
$mods = if ($Mod -eq 'All') { @('AutoUpgrade','SkirmishMemory','UpgradeAvailable') } else { @($Mod) }
foreach ($name in $mods) {
	$project = Join-Path $PSScriptRoot "src\$name\$name.csproj"
	& $DotNetPath build $project -c Release --nologo "-p:GameDir=$GameDir" -p:DebugType=none -p:DebugSymbols=false
	if ($LASTEXITCODE -ne 0) { throw "Compilation failed: $name" }
	$destination = Join-Path $PSScriptRoot "artifacts\BepInEx\plugins\$name"
	New-Item -ItemType Directory -Path $destination -Force | Out-Null
	Copy-Item -LiteralPath (Join-Path $PSScriptRoot "src\$name\bin\Release\net6.0\$name.dll") -Destination $destination -Force
}
Write-Output 'Custom DLLs built into artifacts. Game installation untouched; game not launched.'
