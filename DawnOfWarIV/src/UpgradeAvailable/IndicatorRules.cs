namespace UpgradeAvailable;

public static class IndicatorRules
{
	// Slot kinds match the game's enum: Single=0, Double=1, Loadout=2,
	// Immutable=3, AttachBuff=4 and Managed=5. Only the first three are choices.
	public static bool IsPlayerSlot(int kind) => kind is 0 or 1 or 2;
	public static bool CanAdvertise(bool visible, bool conditionsKnown, bool conditionsValid)
		=> visible && conditionsKnown && conditionsValid;
}
