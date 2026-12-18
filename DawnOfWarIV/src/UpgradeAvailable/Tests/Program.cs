using UpgradeAvailable;

int count = 0;
void Check(string label, bool expected, bool actual)
{
	if (expected != actual) throw new Exception(label);
	Console.WriteLine("PASS " + label);
	count++;
}
Check("single slot is a player choice", true, IndicatorRules.IsPlayerSlot(0));
Check("double slot is a player choice", true, IndicatorRules.IsPlayerSlot(1));
Check("loadout slot is a player choice", true, IndicatorRules.IsPlayerSlot(2));
Check("immutable slot is not a purchase choice", false, IndicatorRules.IsPlayerSlot(3));
Check("internal buff slot is not a purchase choice", false, IndicatorRules.IsPlayerSlot(4));
Check("managed slot is not a purchase choice", false, IndicatorRules.IsPlayerSlot(5));
Check("unknown slot fails closed", false, IndicatorRules.IsPlayerSlot(99));
Check("hidden upgrade never advertises", false, IndicatorRules.CanAdvertise(false, true, true));
Check("unmet technology or unit conditions never advertise", false, IndicatorRules.CanAdvertise(true, true, false));
Check("missing condition registration fails closed", false, IndicatorRules.CanAdvertise(true, false, true));
Check("visible upgrade with satisfied known conditions can advertise", true, IndicatorRules.CanAdvertise(true, true, true));
Console.WriteLine($"{count} offline indicator checks passed; actual game flow untested.");
