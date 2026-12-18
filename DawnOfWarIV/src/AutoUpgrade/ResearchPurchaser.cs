using System.Collections.Concurrent;
using KingArt.BattleLib;
using KingArt.BattleLib.Actors;
using KingArt.BattleLib.Conditions;
using KingArt.BattleLib.Data.Conditions;
using KingArt.BattleLib.Research;
using KingArt.BattleLib.Research.Commands;
using KingArt.BattleLib.Resources;

namespace AutoUpgrade;

internal static class ResearchPurchaser
{
	internal const string Prefix = "research:";
	internal static readonly ConcurrentDictionary<string, Plugin.Receipt> Orders = new();
	private sealed record Order(int Entity, ResearchOptionId Option, Plugin.Receipt Receipt, Dictionary<ResourceType, float> Costs);
	private static readonly Dictionary<string, Order> pending = new(StringComparer.Ordinal);
	private static readonly PurchaseQueue<string> queue = new();
	private static readonly HashSet<string> reportedErrors = new(StringComparer.Ordinal);

	internal static void Clear() { pending.Clear(); Orders.Clear(); queue.Clear(); reportedErrors.Clear(); }
	internal static void Isolate(Action action)
	{
		try { action(); }
		catch (Exception error)
		{
			if (reportedErrors.Add(error.Message))
				Plugin.Instance.Log.LogWarning($"Research pass deferred after an API error; equipment upgrades continue and research retries next scan: {error}");
		}
	}
	internal static void ObserveRequest(int __0, KingArt.BattleLib.Factions.BattleSlotId __1, ResearchOptionId __2)
	{
		if (!Plugin.Ready || !Plugin.Context(out _, out var view) || __1 != view.LocalPlayerBattleSlotId || !Plugin.Owns(view, __0)) return;
		string id = Battle.ResearchSystem.GetResearchOption(__1, __2).Identifier;
		Orders.TryAdd(id, new Plugin.Receipt());
	}
	internal static void ObserveExecution(StartResearchCommand __0)
	{
		if (Plugin.View == null || __0.BattleSlotId != Plugin.View.LocalPlayerBattleSlotId) return;
		string id = Battle.ResearchSystem.GetResearchOption(__0.BattleSlotId, __0.ResearchOptionId).Identifier;
		if (Orders.TryGetValue(id, out var receipt)) System.Threading.Volatile.Write(ref receipt.AcknowledgedTick, Plugin.ViewTick);
	}

	internal static void Poll(BattleView view)
	{
		foreach (var pair in Orders)
		{
			int ack = System.Threading.Volatile.Read(ref pair.Value.AcknowledgedTick);
			if (ack < 0 || view.CurrentTick <= ack + 1) continue;
			Orders.TryRemove(pair.Key, out _);
			if (!pending.Remove(pair.Key)) continue;
			// A processed request not present in the native queue goes to the tail.
			if (!Battle.ResearchSystem.IsResearched(view.LocalPlayerBattleSlotId, pair.Key)
				&& !Battle.ResearchSystem.IsResearching(view.LocalPlayerBattleSlotId, pair.Key)) queue.Enqueue(pair.Key);
		}
	}
	internal static void Reserve(PurchaseBudget<ResourceType> budget)
	{
		foreach (var order in pending.Values) budget.Reserve(order.Costs);
	}

	private static bool Free(ResearchOptionActor actor)
	{
		if (!Plugin.Instance.FreeBuildingDefault.Value || actor.BuildCost == null) return false;
		var costs = new List<(float Amount, bool Subtractable)>();
		foreach (var cost in actor.BuildCost) costs.Add((cost.Amount, ResourceTypeExtensions.IsSubtractable(cost.TypeOfResource)));
		if (!Policy.ZeroSpendingCost(costs)) return false;
		// An inverse research prerequisite can represent a mutually exclusive choice.
		// Keep such cards opt-in, even when free; native requirements remain authoritative.
		var data = actor._model.Data;
		if (data?.Conditions != null)
			foreach (var condition in data.Conditions)
				if (ChoiceCondition(condition, actor.Identifier)) return false;
		if (!Battle.ResearchSystem.TryGetResearchOptionOnEntity(actor._entityId, actor.ModelId, out var local)) return false;
		if (local.ConditionsModelId != ConditionsModelId.Invalid)
		{
			if (!Battle.ConditionSystem._activeConditions.TryGetActive(local.ConditionsModelId, out var model)) return false;
			foreach (var condition in model.Conditions)
				if (ChoiceCondition(condition.Condition, actor.Identifier)) return false;
		}
		if (actor.ResearchEffects != null)
			foreach (var effect in actor.ResearchEffects)
				if (effect != null && effect.GetIl2CppType().Name.Contains("ResearchOptionStatus", StringComparison.Ordinal)) return false;
		return true;
	}
	private static bool ChoiceCondition(AbstractConditionData? condition, string identifier)
	{
		if (condition == null || !condition.Inverse) return false;
		var research = condition.TryCast<HasResearchSetConditionSimulationData>();
		if (research == null || research.ResearchIdentifiers == null) return true;
		foreach (string other in research.ResearchIdentifiers)
			if (other != identifier) return true;
		return false;
	}

	internal static bool FreeDefault(BattleView view, int entity, string key)
	{
		if (!key.StartsWith(Prefix, StringComparison.Ordinal) || !Plugin.Owns(view, entity)
			|| !view.ResearchSystemActor.TryGetResearchOptionsActor(entity, out var actor)) return false;
		foreach (var option in actor.ResearchOptions)
			if (Prefix + option.Identifier == key) return Free(option);
		return false;
	}

	internal static void Scan(Battle battle, BattleView view, PurchaseBudget<ResourceType> budget)
	{
		var choices = new Dictionary<string, (int Entity, ResearchOptionActor Actor)>(StringComparer.Ordinal);
		var entities = new List<int>();
		foreach (int entity in view.ResearchSystemActor._entityIdToResearchOptionsActorId.Keys)
			if (Plugin.Owns(view, entity)) entities.Add(entity);
		entities.Sort();
		foreach (int entity in entities)
		{
			if (!view.ResearchSystemActor.TryGetResearchOptionsActor(entity, out var provider)) continue;
			foreach (var option in provider.ResearchOptions)
			{
				if (choices.ContainsKey(option.Identifier) || !option.Initialized || option.IsResearched || option.IsOtherResearching
					|| Battle.ResearchSystem.IsResearched(view.LocalPlayerBattleSlotId, option.Identifier)
					|| Battle.ResearchSystem.IsResearching(view.LocalPlayerBattleSlotId, option.Identifier)
					|| option.Status != ResearchOptionModel.ResearchOptionStatus.Visible
					|| !option.IsAvailable || Orders.ContainsKey(option.Identifier)
					|| !Battle.ResearchSystem.CanBeResearched(entity, view.LocalPlayerBattleSlotId, option.ModelId)) continue;
				if (!Policy.Enabled(Prefix + option.Identifier, false, false, Plugin.Overrides, Free(option))) continue;
				if (!Battle.ResearchSystem.TryGetResearchOptionOnEntity(entity, option.ModelId, out var local)
					|| !NativeConditions.Local(local.ConditionsModelId)
					|| !NativeConditions.Global(option._model.ConditionsModelId)) continue;
				choices.Add(option.Identifier, (entity, option));
				queue.Enqueue(option.Identifier);
			}
		}
		int remaining = queue.Count;
		while (remaining-- > 0)
		{
			string id = queue.Dequeue();
			if (!choices.TryGetValue(id, out var choice) || Orders.ContainsKey(id) || !Plugin.Owns(view, choice.Entity)) continue;
			var totals = new Dictionary<ResourceType, float>();
			var costList = new Il2CppSystem.Collections.Generic.List<ResourceCost>();
			foreach (var cost in choice.Actor.BuildCost)
			{
				costList.Add(cost);
				if (ResourceTypeExtensions.IsSubtractable(cost.TypeOfResource))
					totals[cost.TypeOfResource] = totals.GetValueOrDefault(cost.TypeOfResource) + Math.Max(0, cost.Amount);
			}
			if (!view.ResourceSystemActor.CanPayResources(view.LocalPlayerBattleSlotId,
				costList.Cast<Il2CppSystem.Collections.Generic.IReadOnlyList<ResourceCost>>())
				|| !budget.CanReserve(totals, type => view.ResourceSystemActor.GetResource(view.LocalPlayerBattleSlotId, type)))
			{
				queue.Enqueue(id);
				continue;
			}
			var receipt = new Plugin.Receipt();
			if (!Orders.TryAdd(id, receipt)) continue;
			pending.Add(id, new Order(choice.Entity, choice.Actor.ModelId, receipt, totals));
			budget.Reserve(totals);
			battle.RequestStartResearch(choice.Entity, view.LocalPlayerBattleSlotId, choice.Actor.ModelId);
			Plugin.Instance.Log.LogInfo($"Requested automatic research: {choice.Entity} {id}");
		}
	}
}
