using KingArt.BattleLib;
using KingArt.BattleLib.Conditions;

namespace AutoUpgrade;

internal static class NativeConditions
{
	// Local and global IDs share a value type but belong to different native pools.
	// Missing/released entries must wait for a later scan rather than stop the mod.
	internal static bool Local(ConditionsModelId id)
		=> id == ConditionsModelId.Invalid || (Battle.ConditionSystem._activeConditions.IsActive(id)
			&& Battle.ConditionSystem.IsConditionValid(id));
	internal static bool Global(ConditionsModelId id)
		=> id == ConditionsModelId.Invalid || (Battle.ConditionSystem._activeGlobalConditions.IsActive(id)
			&& Battle.ConditionSystem.IsGlobalConditionValid(id));
}
