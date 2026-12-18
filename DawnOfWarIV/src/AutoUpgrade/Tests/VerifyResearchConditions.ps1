param([string]$Assembly, [Parameter(Mandatory=$true)][string]$CecilPath)
$ErrorActionPreference = 'Stop'
Add-Type -Path (Resolve-Path -LiteralPath $CecilPath)
$a = [Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path $Assembly))
function Calls($type,$method) {
	$m = ($a.MainModule.Types | Where-Object FullName -eq $type).Methods | Where-Object Name -eq $method
	if (!$m -or !$m.HasBody) { return @() }
	@($m.Body.Instructions | Where-Object { $_.Operand -is [Mono.Cecil.MethodReference] } | ForEach-Object { $_.Operand.FullName })
}
$local = Calls 'AutoUpgrade.NativeConditions' 'Local'
$global = Calls 'AutoUpgrade.NativeConditions' 'Global'
$scan = Calls 'AutoUpgrade.ResearchPurchaser' 'Scan'
$update = Calls 'AutoUpgrade.Purchaser' 'Update'
if (!($local -match '::_activeConditions') -and !($local -match '::get__activeConditions')) { throw 'FAIL: no local active-pool guard' }
if (!($global -match '::get__activeGlobalConditions') -or !($global -match '::IsGlobalConditionValid\(') -or $global -match '::IsConditionValid\(') { throw 'FAIL: global research condition is not validated in its own pool' }
if (!($local -match '::IsActive\(') -or !($global -match '::IsActive\(')) { throw 'FAIL: missing active-entry guards' }
if (!($scan -match 'AutoUpgrade.NativeConditions::Local\(') -or !($scan -match 'AutoUpgrade.NativeConditions::Global\(') -or $scan -match 'ConditionSystem::IsConditionValid\(') { throw 'FAIL: research does not separate local and global conditions' }
if (@($update | Where-Object { $_ -match 'ResearchPurchaser::Isolate\(' }).Count -ne 2) { throw 'FAIL: research poll and scan are not isolated from equipment scheduler' }
'PASS: research separates local/global pools, guards inactive entries, and isolates research failures from equipment upgrades.'
