param([string]$Assembly,[string]$Type,[string]$Method,[Parameter(Mandatory=$true)][string]$CecilPath)
$ErrorActionPreference='Stop'
Add-Type -Path (Resolve-Path -LiteralPath $CecilPath)
$a=[Mono.Cecil.AssemblyDefinition]::ReadAssembly((Resolve-Path $Assembly))
$t=$a.MainModule.Types | Where-Object FullName -eq $Type
$m=$t.Methods | Where-Object Name -eq $Method
$instructions=$m.Body.Instructions
$checks=0
for($i=0;$i -lt $instructions.Count;$i++) {
	if($instructions[$i].Operand -and $instructions[$i].Operand.ToString().Contains('::IsValidForStartUpgrade(')) {
		$checks++
		if(!$instructions[$i-1].Operand -or !$instructions[$i-1].Operand.ToString().Contains('::get_SlotTag()')) {
			throw 'FAIL: native validSlotTag argument is not loaded from UpgradeOptionModel.SlotTag'
		}
	}
}
if($checks -ne 1) { throw 'Expected one native slot-validation call' }
'PASS: native validSlotTag argument is loaded from UpgradeOptionModel.SlotTag'
