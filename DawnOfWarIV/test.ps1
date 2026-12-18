param([string]$GameDir = $env:DOW4_GAME_DIR, [string]$DotNetPath = 'dotnet', [string]$CecilPath)
$ErrorActionPreference = 'Stop'
foreach ($name in @('AutoUpgrade','SkirmishMemory','UpgradeAvailable')) {
	& $DotNetPath run --project (Join-Path $PSScriptRoot "src\$name\Tests\Tests.csproj") -c Release --verbosity quiet
	if ($LASTEXITCODE -ne 0) { throw "Offline checks failed: $name" }
}
if (!$CecilPath -and $GameDir) { $CecilPath = Join-Path $GameDir 'BepInEx\core\Mono.Cecil.dll' }
if ($CecilPath -and (Test-Path -LiteralPath $CecilPath)) {
	$dll = Join-Path $PSScriptRoot 'src\AutoUpgrade\bin\Release\net6.0\AutoUpgrade.dll'
	if (!(Test-Path -LiteralPath $dll)) { throw 'Build the plugins before running compiled contract checks.' }
	& (Join-Path $PSScriptRoot 'src\AutoUpgrade\Tests\VerifyResearchConditions.ps1') -Assembly $dll -CecilPath $CecilPath
	& (Join-Path $PSScriptRoot 'scripts\VerifySlotTag.ps1') -Assembly $dll -Type AutoUpgrade.Purchaser -Method Candidate -CecilPath $CecilPath
} else { Write-Output 'Compiled native contracts skipped: pass -CecilPath or a GameDir containing BepInEx/core/Mono.Cecil.dll.' }
Write-Output 'Offline checks completed. Game not launched.'
