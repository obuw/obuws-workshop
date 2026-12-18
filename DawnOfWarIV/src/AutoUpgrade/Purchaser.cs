using Il2CppInterop.Runtime.Attributes;
using KingArt.BattleLib;
using KingArt.BattleLib.Actors;
using KingArt.BattleLib.Data;
using KingArt.BattleLib.Conditions;
using KingArt.BattleLib.Entities;
using KingArt.BattleLib.Public.Actors;
using KingArt.BattleLib.Public.Upgrades;
using KingArt.BattleLib.Resources;
using KingArt.BattleLib.Upgrades;
using UnityEngine;

namespace AutoUpgrade;

public sealed class Purchaser : MonoBehaviour
{
	private readonly record struct Work(int Entity, int Slot);
	private sealed record Order(Work Work, UpgradeOptionId Option, string Identifier, Plugin.Receipt Receipt,
		Dictionary<ResourceType, float> Costs, float At);
	private readonly Dictionary<Work, Order> pending = new();
	private readonly HashSet<Work> warned = new();
	private readonly HashSet<Work> retryTail = new();
	private readonly PurchaseQueue<Work> queue = new();
	private IntPtr battlePointer, viewPointer;
	private int owner = int.MinValue, lastTick = -1;
	private float nextCheck;
	private bool faulted;
	public Purchaser(IntPtr pointer) : base(pointer) { }

	[HideFromIl2Cpp]
	internal static List<EntityUpgradeSlotActor> Group(EntityUpgradesActor upgrades, int slotId)
	{
		var result = new List<EntityUpgradeSlotActor>();
		if (!upgrades._upgradeSlotDictionary.TryGetValue(slotId, out var chosen)) return result;
		var native = chosen.UpgradeSlot;
		var identity = new SlotIdentity(chosen.Id, chosen.SlotType == UpgradeSlotType.Double || chosen.SlotType == UpgradeSlotType.Loadout,
			chosen.SlotTag, native.MultiSlotStartId, native.MultiSlotEndId);
		foreach (var other in upgrades.UpgradeSlots)
		{
			var candidate = new SlotIdentity(other.Id, other.SlotType == UpgradeSlotType.Double || other.SlotType == UpgradeSlotType.Loadout,
				other.SlotTag, other.UpgradeSlot.MultiSlotStartId, other.UpgradeSlot.MultiSlotEndId);
			bool grouped = Policy.SameChoiceGroup(identity, candidate);
			if (grouped) result.Add(other);
		}
		return result;
	}

	[HideFromIl2Cpp]
	internal static HashSet<string> AlternativeIdentifiers(BattleView view, int entity, int slot)
	{
		var result = new HashSet<string>(StringComparer.Ordinal);
		if (!view.UpgradeSystemActor.TryGetUpgradeOptionsActor(entity, out var upgrades)) return result;
		foreach (var grouped in Group(upgrades, slot))
			foreach (var id in grouped.UpgradeSlot.UpgradeOptions)
			{
				var model = Battle.UpgradeSystem.GetUpgradeOption(view.LocalPlayerBattleSlotId, id);
				result.Add(model.Identifier);
				if (model.InterchangeableIdentifiers != null)
					foreach (var alternative in model.InterchangeableIdentifiers)
						if (!string.IsNullOrWhiteSpace(alternative)) result.Add(alternative);
			}
		return result;
	}

	[HideFromIl2Cpp]
	private static bool FreeBuildingOption(BattleView view, int entity, UpgradeOptionModel option)
	{
		if (!Plugin.Instance.FreeBuildingDefault.Value || !view.EntitySystemActor.TryGetActor(entity, out var info)
			|| info.Type is not (EntityType.Structure or EntityType.ManableStructure)) return false;
		var costs = new ModifiedResourceCostSet();
		Battle.UpgradeSystem.GetUpgradeCost(view.LocalPlayerBattleSlotId, option.ModelId, costs);
		var amounts = new List<(float Amount, bool Subtractable)>();
		foreach (var cost in costs.ToArray()) amounts.Add((cost.Amount, ResourceTypeExtensions.IsSubtractable(cost.TypeOfResource)));
		return Policy.ZeroSpendingCost(amounts);
	}

	[HideFromIl2Cpp]
	internal static bool FreeDefault(BattleView view, int entity, int slotId, string identifier)
	{
		if (identifier.StartsWith(ResearchPurchaser.Prefix, StringComparison.Ordinal)) return ResearchPurchaser.FreeDefault(view, entity, identifier);
		if (!Plugin.Instance.FreeBuildingDefault.Value
			|| !view.UpgradeSystemActor.TryGetUpgradeOptionsActor(entity, out var upgrades)) return false;
		var alternatives = AlternativeIdentifiers(view, entity, slotId);
		if (alternatives.Count != 1 || !alternatives.Contains(identifier)
			|| !upgrades._upgradeSlotDictionary.TryGetValue(slotId, out var slot)
			|| slot.SlotType is not (UpgradeSlotType.Single or UpgradeSlotType.Double or UpgradeSlotType.Loadout)) return false;
		foreach (var optionId in slot.UpgradeSlot.UpgradeOptions)
		{
			var option = Battle.UpgradeSystem.GetUpgradeOption(view.LocalPlayerBattleSlotId, optionId);
			if (option.Identifier == identifier) return FreeBuildingOption(view, entity, option);
		}
		return false;
	}

	[HideFromIl2Cpp]
	private static UpgradeOptionModel? Candidate(BattleView view, int entity, EntityUpgradesActor upgrades, EntityUpgradeSlotActor slot)
	{
		if (!Battle.UpgradeSystem.TryGetEntityUpgrades(entity, out var simulation)
			|| slot.SlotType is not (UpgradeSlotType.Single or UpgradeSlotType.Double or UpgradeSlotType.Loadout)) return null;
		bool occupied = false, pending = false;
		var group = Group(upgrades, slot.Id);
		foreach (var grouped in group)
		{
			occupied |= grouped.SlotState != UpgradeSlotState.Free || grouped.UpgradeSlot.IsSlotted();
			pending |= grouped.UpgradeSlot.IsExecutionPending || Plugin.Orders.ContainsKey(Plugin.OrderKey(entity, grouped.Id));
		}
		if (occupied || pending || slot.UpgradeSlot.IsImmutable()) return null;
		// ConditionsActor is an optional UI object. Unconditional upgrades such as
		// Big Shoota must not depend on its presence, or on UI actor initialization.
		var available = new Dictionary<string, UpgradeOptionModel>(StringComparer.Ordinal);
		foreach (var optionId in slot.UpgradeSlot.UpgradeOptions)
		{
			var option = Battle.UpgradeSystem.GetUpgradeOption(view.LocalPlayerBattleSlotId, optionId);
			if (option.Status != UpgradeOptionModel.UpgradeOptionStatus.Visible
				|| !simulation.UpgradeOptionIdToConditionId.TryGetValue(optionId, out var conditions)
				|| !NativeConditions.Local(conditions)) continue;
			if (simulation.IsAvailableUpgradeOption(slot.UpgradeSlot, option, out _) && option.IsExecutable(entity, slot.Id))
				available[option.Identifier] = option;
		}
		var choices = AlternativeIdentifiers(view, entity, slot.Id)
			.Select(id => new Choice(id, Plugin.IsSize(id), available.ContainsKey(id),
				available.TryGetValue(id, out var option) && FreeBuildingOption(view, entity, option))).ToArray();
		string? selected = Policy.Select(choices, occupied, pending, slot.UpgradeSlot.IsImmutable(),
			Plugin.Instance.SquadSizeDefault.Value, Plugin.Overrides, Plugin.Instance.FreeBuildingDefault.Value);
		if (selected == null || !available.TryGetValue(selected, out var chosen)
			|| !slot.UpgradeSlot.IsValidForStartUpgrade(StartUpgradeType.Install, chosen.SlotTag)) return null;
		return chosen;
	}

	public void Update()
	{
		if (!Plugin.Ready) return;
		try
		{
			var battle = Battle.Instance;
			var view = Plugin.View;
			if ((battle?.Pointer ?? IntPtr.Zero) != battlePointer || (view?.Pointer ?? IntPtr.Zero) != viewPointer
				|| (view != null && (int)view.LocalPlayerBattleSlotId != owner))
			{
				battlePointer = battle?.Pointer ?? IntPtr.Zero;
				viewPointer = view?.Pointer ?? IntPtr.Zero;
				owner = view == null ? int.MinValue : (int)view.LocalPlayerBattleSlotId;
				pending.Clear();
				ResearchPurchaser.Clear();
				warned.Clear();
				retryTail.Clear();
				queue.Clear();
				faulted = false;
				lastTick = -1;
				Plugin.Orders.Clear();
				Plugin.SizeCache.Clear();
				UpgradeUi.Clear();
			}
			try { UpgradeUi.UpdateEffects(); }
			catch (Exception visualError)
			{
				Plugin.Instance.Indicators.Value = false;
				UpgradeUi.Clear();
				Plugin.Instance.Log.LogError($"Native autocast indicator disabled: {visualError}");
			}
			if (faulted || !Plugin.Context(out battle, out view) || view.CurrentTick == lastTick) return;
			lastTick = view.CurrentTick;
			foreach (var pair in pending.ToArray())
			{
				var current = pair.Value;
				int ack = System.Threading.Volatile.Read(ref current.Receipt.AcknowledgedTick);
				if (ack < 0)
				{
					if (Time.realtimeSinceStartup - current.At > 20 && warned.Add(pair.Key))
						Plugin.Instance.Log.LogWarning($"No native acknowledgement for {pair.Key.Entity}/{pair.Key.Slot}; keeping only that slot protected. Other purchases continue.");
					continue;
				}
				if (view.CurrentTick <= ack + 1) continue;
				bool accepted = view.UpgradeSystemActor.TryGetUpgradeOptionsActor(pair.Key.Entity, out var actor)
					&& actor._upgradeSlotDictionary.TryGetValue(pair.Key.Slot, out var slot)
					&& slot.SlotState != UpgradeSlotState.Free && slot.UpgradeSlot.SlottedUpgrade == current.Option;
				if (Plugin.Instance.Verbose.Value)
					Plugin.Instance.Log.LogInfo($"Auto purchase {(accepted ? "started/installed" : "returned to queue tail")}: {pair.Key.Entity}/{pair.Key.Slot} {current.Identifier}");
				pending.Remove(pair.Key);
				warned.Remove(pair.Key);
				Plugin.Orders.TryRemove(Plugin.OrderKey(pair.Key.Entity, pair.Key.Slot), out _);
				if (!accepted) retryTail.Add(pair.Key);
			}
			foreach (var pair in Plugin.Orders)
			{
				int ack = System.Threading.Volatile.Read(ref pair.Value.AcknowledgedTick);
				if (ack >= 0 && view.CurrentTick > ack + 1) Plugin.Orders.TryRemove(pair.Key, out _);
			}
			ResearchPurchaser.Isolate(() => ResearchPurchaser.Poll(view));
			if (Time.realtimeSinceStartup < nextCheck) return;
			nextCheck = Time.realtimeSinceStartup + Plugin.Instance.Interval.Value;
			// Include structures/resource points as well as squads. Only entities with
			// registered native upgrade slots are candidates; ownership is checked below.
			var units = view.UpgradeSystemActor._entityIdToUpgradeActorId.Keys;
			var ids = new List<int>();
			foreach (int id in units) if (Plugin.Owns(view, id)) ids.Add(id);
			ids.Sort();
			foreach (int entity in ids)
			{
				if (!view.UpgradeSystemActor.TryGetUpgradeOptionsActor(entity, out var upgrades)) continue;
				foreach (var slot in upgrades.UpgradeSlots)
				{
					var work = new Work(entity, slot.Id);
					if (!pending.ContainsKey(work) && !retryTail.Contains(work)) queue.Enqueue(work);
				}
			}
			foreach (var work in retryTail) queue.Enqueue(work);
			retryTail.Clear();
			var budget = new PurchaseBudget<ResourceType>();
			foreach (var order in pending.Values) budget.Reserve(order.Costs);
			ResearchPurchaser.Reserve(budget);
			// Each queued slot is considered once per scan. Rejections never delay
			// unrelated entries, and resource commitments cover unacknowledged orders.
			int remaining = queue.Count;
			while (remaining-- > 0)
			{
				var work = queue.Dequeue();
				if (pending.ContainsKey(work) || !Plugin.Owns(view, work.Entity)
					|| !view.UpgradeSystemActor.TryGetUpgradeOptionsActor(work.Entity, out var upgrades)
					|| !upgrades._upgradeSlotDictionary.TryGetValue(work.Slot, out var slot)) continue;
				var option = Candidate(view, work.Entity, upgrades, slot);
				if (option == null) continue;
				var costs = new ModifiedResourceCostSet();
				Battle.UpgradeSystem.GetUpgradeCost(view.LocalPlayerBattleSlotId, option.ModelId, costs);
				var costList = new Il2CppSystem.Collections.Generic.List<ResourceCost>();
				var totals = new Dictionary<ResourceType, float>();
				foreach (var cost in costs.ToArray())
				{
					costList.Add(cost);
					if (ResourceTypeExtensions.IsSubtractable(cost.TypeOfResource))
						totals[cost.TypeOfResource] = totals.GetValueOrDefault(cost.TypeOfResource) + Math.Max(0, cost.Amount);
				}
				if (!view.ResourceSystemActor.CanPayResources(view.LocalPlayerBattleSlotId,
					costList.Cast<Il2CppSystem.Collections.Generic.IReadOnlyList<ResourceCost>>())
					|| !budget.CanReserve(totals, type => view.ResourceSystemActor.GetResource(view.LocalPlayerBattleSlotId, type)))
				{
					queue.Enqueue(work);
					continue;
				}
				var receipt = new Plugin.Receipt();
				if (!Plugin.Orders.TryAdd(Plugin.OrderKey(work.Entity, work.Slot), receipt)) continue;
				pending.Add(work, new Order(work, option.ModelId, option.Identifier, receipt, totals, Time.realtimeSinceStartup));
				budget.Reserve(totals);
				// This is the normal game request, not an executor call or instant upgrade.
				battle.RequestStartUpgrade(work.Entity, view.LocalPlayerBattleSlotId, option.ModelId, work.Slot);
				Plugin.Instance.Log.LogInfo($"Requested automatic upgrade: {work.Entity}/{work.Slot} {option.Identifier}");
			}
			ResearchPurchaser.Isolate(() => ResearchPurchaser.Scan(battle, view, budget));
		}
		catch (Exception error)
		{
			faulted = true;
			Plugin.Instance.Log.LogError(error);
			Plugin.Show("Auto Upgrade stopped after an API error. See BepInEx/LogOutput.log.");
		}
	}

}
