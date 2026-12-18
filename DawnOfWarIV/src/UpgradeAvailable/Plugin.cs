using System.Security.Cryptography;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using KingArt.BattleLib;
using KingArt.BattleLib.Conditions;
using KingArt.BattleLib.Factions;
using KingArt.BattleLib.Public.Upgrades;
using KingArt.BattleLib.Resources;
using KingArt.BattleLib.Upgrades;
using KingArt.UI.DataBindingItems.InGameHud;
using UnityEngine;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace UpgradeAvailable;

[BepInPlugin(Id, "Upgrade Available", "0.1.2")]
[BepInProcess("DawnOfWar4.exe")]
public sealed class Plugin : BasePlugin
{
	public const string Id = "local.dow4.upgradeavailable";
	private const string SupportedAssembly = "0106D97FE3C7739F14E26BCB5D4703AD03FABD4F81A66C43904F6BF9B6C25CE8";
	private static Plugin instance = null!;
	private static BattleView? view;
	private static readonly Dictionary<IntPtr, Marker> markers = new();
	private static readonly Dictionary<int, Availability> cache = new();
	private static IntPtr battlePointer;
	private static int owner = int.MinValue;
	private ConfigEntry<bool> enabled = null!;
	private ConfigEntry<bool> logReasons = null!;
	private Harmony? harmony;
	private static bool faulted;

	private sealed class Marker
	{
		internal GameObject Root = null!;
		internal IntPtr Parent;
	}
	private sealed record Availability(bool Purchasable, float At, string? Reason);

	public override void Load()
	{
		instance = this;
		enabled = Config.Bind("General", "Enabled", true, "Show a yellow + on owned unit portraits when an upgrade is currently purchasable. Independent of automatic-upgrade preferences.");
		logReasons = Config.Bind("Debug", "LogAvailabilityChanges", true, "Log the specific upgrade causing a yellow + when a unit's indicator changes. No on-screen messages.");
		using (var stream = File.OpenRead(Path.Combine(Paths.GameRootPath, "GameAssembly.dll")))
		using (var sha = SHA256.Create())
			if (Convert.ToHexString(sha.ComputeHash(stream)) != SupportedAssembly)
			{
				Log.LogWarning("Upgrade Available inactive: game assembly differs from the supported build 6938.118397.");
				return;
			}
		harmony = new Harmony(Id);
		try
		{
			harmony.Patch(AccessTools.Method(typeof(BattleView), "NextTick"), postfix: new HarmonyMethod(typeof(Plugin), nameof(CaptureView)));
			harmony.Patch(AccessTools.Method(typeof(BattleView), "Dispose"), prefix: new HarmonyMethod(typeof(Plugin), nameof(DisposeView)));
			harmony.Patch(AccessTools.DeclaredMethod(typeof(UnitCardViewModel), "Update"), postfix: new HarmonyMethod(typeof(Plugin), nameof(RefreshPortrait)));
			harmony.Patch(AccessTools.DeclaredMethod(typeof(UnitCardViewModel), "Cleanup"), prefix: new HarmonyMethod(typeof(Plugin), nameof(CleanupPortrait)));
			Log.LogInfo("Upgrade Available 0.1.2 loaded: visible player upgrades only, with registered per-unit conditions validated; read-only.");
		}
		catch { harmony.UnpatchSelf(); throw; }
	}

	private static void CaptureView(BattleView __instance)
	{
		if (view?.Pointer != __instance.Pointer || battlePointer != Battle.Instance?.Pointer || owner != (int)__instance.LocalPlayerBattleSlotId)
		{
			Clear();
			faulted = false;
			battlePointer = Battle.Instance?.Pointer ?? IntPtr.Zero;
			owner = (int)__instance.LocalPlayerBattleSlotId;
		}
		view = __instance;
	}
	private static void DisposeView(BattleView __instance)
	{
		if (view?.Pointer != __instance.Pointer) return;
		view = null;
		Clear();
	}

	private static bool HasPurchasableUpgrade(int entity, out string? reason)
	{
		reason = null;
		if (view == null || !view.EntitySystemActor.TryGetActor(entity, out var info) || info.BattleSlotId != view.LocalPlayerBattleSlotId)
			return false;
		if (!Battle.UpgradeSystem.TryGetEntityUpgrades(entity, out var upgrades)) return false;
		foreach (var slot in upgrades.UpgradeSlots)
		{
			if (slot == null || !IndicatorRules.IsPlayerSlot((int)slot.SlotType)
				|| slot.SlotState != UpgradeSlotState.Free || slot.IsSlotted() || slot.IsImmutable() || slot.IsExecutionPending)
				continue;
			foreach (var optionId in slot.UpgradeOptions)
			{
				var option = Battle.UpgradeSystem.GetUpgradeOption(view.LocalPlayerBattleSlotId, optionId);
				bool known = upgrades.UpgradeOptionIdToConditionId.TryGetValue(optionId, out var conditionId);
				bool conditionsValid = known && (conditionId == ConditionsModelId.Invalid || Battle.ConditionSystem.IsConditionValid(conditionId));
				if (!IndicatorRules.CanAdvertise(option.Status == UpgradeOptionModel.UpgradeOptionStatus.Visible, known, conditionsValid))
					continue;
				if (!slot.IsValidForStartUpgrade(StartUpgradeType.Install, option.SlotTag)
					|| !upgrades.IsAvailableUpgradeOption(slot, option, out _) || !option.IsExecutable(entity, slot.Id))
					continue;
				var costs = new ModifiedResourceCostSet();
				Battle.UpgradeSystem.GetUpgradeCost(view.LocalPlayerBattleSlotId, optionId, costs);
				var list = new Il2CppSystem.Collections.Generic.List<ResourceCost>();
				foreach (var cost in costs.ToArray()) list.Add(cost);
				if (view.ResourceSystemActor.CanPayResources(view.LocalPlayerBattleSlotId,
					list.Cast<Il2CppSystem.Collections.Generic.IReadOnlyList<ResourceCost>>()))
				{
					reason = option.Identifier;
					return true;
				}
			}
		}
		return false;
	}

	private static void RefreshPortrait(UnitCardViewModel __instance)
	{
		try
		{
			var parent = __instance.RectTransform;
			bool active = !faulted && instance.enabled.Value && view != null && Battle.Instance != null
				&& !Battle.IsMultiplayerGame && view.SystemActorsReady && !view.GameFinished
				&& view.LocalPlayerBattleSlotId != BattleSlotId.Invalid && __instance.IsVisible
				&& parent != null && parent.gameObject.activeInHierarchy;
			if (active)
			{
				float now = Time.realtimeSinceStartup;
				if (!cache.TryGetValue(__instance.EntityId, out var entry) || now - entry.At >= 0.25f)
				{
					bool purchasable = HasPurchasableUpgrade(__instance.EntityId, out var reason);
					if (instance.logReasons.Value && (entry == null || entry.Purchasable != purchasable || entry.Reason != reason)
						&& (purchasable || entry?.Purchasable == true))
						instance.Log.LogInfo($"Unit {__instance.EntityId} yellow + {(purchasable ? "ON: " + reason : "OFF: no qualifying purchase")}");
					cache[__instance.EntityId] = entry = new Availability(purchasable, now, reason);
				}
				active = entry.Purchasable;
			}
			if (!markers.TryGetValue(__instance.Pointer, out var marker))
			{
				if (!active) return;
				markers.Add(__instance.Pointer, marker = new Marker());
			}
			if (marker.Root != null && (parent == null || marker.Parent != parent.Pointer))
			{
				Object.Destroy(marker.Root);
				marker.Root = null!;
			}
			if (active && marker.Root == null)
			{
				marker.Root = MakePlus(parent!);
				marker.Parent = parent!.Pointer;
			}
			if (marker.Root != null) marker.Root.SetActive(active);
		}
		catch (Exception error)
		{
			faulted = true;
			Clear();
			instance.Log.LogError($"Upgrade Available indicator stopped: {error}");
		}
	}

	private static GameObject MakePlus(RectTransform parent)
	{
		var root = new GameObject("UpgradeAvailable.YellowPlus", new Il2CppReferenceArray<Il2CppSystem.Type>(new[]
		{
			Il2CppType.Of<RectTransform>(), Il2CppType.Of<LayoutElement>()
		}));
		root.layer = parent.gameObject.layer;
		var rect = root.GetComponent<RectTransform>();
		rect.SetParent(parent, false);
		rect.anchorMin = rect.anchorMax = Vector2.one;
		rect.pivot = new Vector2(0.5f, 0.5f);
		rect.anchoredPosition = new Vector2(-9, -9);
		rect.sizeDelta = new Vector2(14, 14);
		rect.localScale = Vector3.one;
		root.GetComponent<LayoutElement>().ignoreLayout = true;
		var dark = new Color(0.08f, 0.06f, 0, 0.95f);
		var yellow = new Color(1, 0.85f, 0.05f, 1);
		Bar(rect, "OutlineHorizontal", 14, 6, dark);
		Bar(rect, "OutlineVertical", 6, 14, dark);
		Bar(rect, "YellowHorizontal", 12, 3, yellow);
		Bar(rect, "YellowVertical", 3, 12, yellow);
		return root;
	}
	private static void Bar(RectTransform parent, string name, float width, float height, Color color)
	{
		var bar = new GameObject(name, new Il2CppReferenceArray<Il2CppSystem.Type>(new[]
		{
			Il2CppType.Of<RectTransform>(), Il2CppType.Of<CanvasRenderer>(), Il2CppType.Of<Image>()
		}));
		bar.layer = parent.gameObject.layer;
		var rect = bar.GetComponent<RectTransform>();
		rect.SetParent(parent, false);
		rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
		rect.anchoredPosition = Vector2.zero;
		rect.sizeDelta = new Vector2(width, height);
		var image = bar.GetComponent<Image>();
		image.color = color;
		image.raycastTarget = false;
	}
	private static void CleanupPortrait(UnitCardViewModel __instance)
	{
		if (markers.Remove(__instance.Pointer, out var marker) && marker.Root != null) Object.Destroy(marker.Root);
		cache.Remove(__instance.EntityId);
	}
	private static void Clear()
	{
		foreach (var marker in markers.Values) if (marker.Root != null) Object.Destroy(marker.Root);
		markers.Clear();
		cache.Clear();
	}
	public override bool Unload()
	{
		harmony?.UnpatchSelf();
		Clear();
		view = null;
		return true;
	}
}
