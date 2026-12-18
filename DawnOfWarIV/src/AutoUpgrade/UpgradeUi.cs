using HarmonyLib;
using Assets.Code.UI.com.kingart.dow.ui.DataBindingItems.InGameHud.Upgrades;
using Il2CppInterop.Runtime;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using KingArt.BattleLib;
using KingArt.UI.DataBindingItems.InGameHud;
using KingArt.UI.DataBindingItems.InGameHud.Research;
using KingArt.UI.ViewModels;
using KingArt.Ui.Public.MVVM;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace AutoUpgrade;

internal static class UpgradeUi
{
	private sealed class Card
	{
		internal RectTransform Surface = null!;
		internal string Identifier = "";
		internal int Entity, Slot;
		internal bool FreeDefault;
		internal float FreeCheckedAt = -1;
		internal int Frame;
		internal GameObject? Effect;
		internal IntPtr RectPointer;
	}
	private static readonly Dictionary<IntPtr, Card> cards = new();
	private static readonly Dictionary<IntPtr, AbstractBinding> bindings = new();
	private static int toggledFrame = -1;
	private static IntPtr toggledEvent;
	private static Material? nativeMaterial;
	private static float materialCheckAt;
	private static bool materialWarning;

	internal static void Install(Harmony harmony)
	{
		foreach (var type in new[] { typeof(ButtonBinding), typeof(ClickBinding) })
		{
			harmony.Patch(AccessTools.Method(type, "OnPointerDown"), prefix: new HarmonyMethod(typeof(UpgradeUi), nameof(PointerDown)));
			harmony.Patch(AccessTools.Method(type, "OnPointerUp"), prefix: new HarmonyMethod(typeof(UpgradeUi), nameof(PointerUp)));
			harmony.Patch(AccessTools.DeclaredMethod(type, "DoBinding"), postfix: new HarmonyMethod(typeof(UpgradeUi), nameof(Bound)));
			harmony.Patch(AccessTools.DeclaredMethod(type, "DoUnbinding"), prefix: new HarmonyMethod(typeof(UpgradeUi), nameof(Unbound)));
		}
	}

	private static bool Resolve(Il2CppSystem.Object? target, out BaseInteractableViewModel model, out string id, out int entity, out int slot)
	{
		model = null!;
		id = "";
		entity = slot = -1;
		if (target == null) return false;
		var research = target.TryCast<ResearchItemViewModel>();
		if (research != null)
		{
			model = research;
			id = ResearchPurchaser.Prefix + research.ResearchIdentifier;
			entity = research._entityId;
			slot = -2;
			return !string.IsNullOrWhiteSpace(research.ResearchIdentifier);
		}
		// Structure upgrades use a separate view-model hierarchy. Structure ability
		// buttons keep their native ability right-click, just like squad abilities.
		if (target.TryCast<StructureAbilityUpgradeSlotViewModel>() != null) return false;
		var structure = target.TryCast<StructureUpgradeSlotViewModel>();
		if (structure != null)
		{
			if (structure._upgradeSlotActor == null) return false;
			model = structure;
			id = structure.UpgradeIdentifier;
			entity = structure._entityId;
			slot = structure._upgradeSlotActor.Id;
			return !string.IsNullOrWhiteSpace(id);
		}
		var item = target.TryCast<UpgradeItemViewModel>();
		if (item != null)
		{
			model = item;
			id = item.UpgradeIdentifier;
			entity = item._entityId;
			var parent = item.SlotItemViewModel?._slotActor;
			if (parent == null) return false;
			slot = parent.Id;
		}
		else
		{
			var single = target.TryCast<SingleUpgradeSlotItemViewModel>();
			// Slotted abilities retain the game's native ability-autocast right-click.
			if (single != null && single.IsAbility) return false;
			var upgrade = target.TryCast<UpgradeSlotItemViewModel>();
			if (upgrade == null || upgrade._slotActor == null) return false;
			model = upgrade;
			entity = upgrade.EntityId;
			slot = upgrade._slotActor.Id;
			id = upgrade._slotActor.SlottedUpgrade;
			if (string.IsNullOrWhiteSpace(id))
			{
				var ids = new HashSet<string>(StringComparer.Ordinal);
				foreach (var option in upgrade._slotActor.UpgradeOptions) ids.Add(option.Identifier);
				if (ids.Count != 1) return false; // Open the choice list first.
				id = ids.Single();
			}
		}
		return !string.IsNullOrWhiteSpace(id);
	}

	private static bool Handle(AbstractBinding binding, PointerEventData data, bool press)
	{
		if (data.button != PointerEventData.InputButton.Right || !Plugin.Context(out _, out var view)) return false;
		if (!Resolve(binding.Target, out _, out string id, out int entity, out int slot) || !Plugin.Owns(view, entity)) return false;
		bindings[binding.Pointer] = binding;
		if (press && (toggledFrame != Time.frameCount || toggledEvent != data.Pointer))
		{
			toggledFrame = Time.frameCount;
			toggledEvent = data.Pointer;
			var alternatives = id.StartsWith(ResearchPurchaser.Prefix, StringComparison.Ordinal)
				? new HashSet<string>(StringComparer.Ordinal) { id } : Purchaser.AlternativeIdentifiers(view, entity, slot);
			Plugin.Toggle(id, alternatives, Purchaser.FreeDefault(view, entity, slot, id));
			UpdateEffects();
		}
		data.Use();
		return true;
	}

	private static bool PointerDown(AbstractBinding __instance, PointerEventData __0)
	{
		try { return !Handle(__instance, __0, true); }
		catch (Exception error)
		{
			Plugin.Instance.Log.LogError($"Auto Upgrade right-click: {error}");
			// A handled upgrade right-click must never fall through to removal.
			return __0.button != PointerEventData.InputButton.Right || !IsUpgradeTarget(__instance.Target);
		}
	}
	private static bool PointerUp(AbstractBinding __instance, PointerEventData __0)
	{
		try { return !Handle(__instance, __0, false); }
		catch { return __0.button != PointerEventData.InputButton.Right || !IsUpgradeTarget(__instance.Target); }
	}
	private static bool IsUpgradeTarget(Il2CppSystem.Object? target)
		=> Resolve(target, out _, out _, out _, out _);

	private static void Bound(AbstractBinding __instance)
	{
		try
		{
			if (IsUpgradeTarget(__instance.Target)) bindings[__instance.Pointer] = __instance;
		}
		catch { bindings.Remove(__instance.Pointer); }
	}
	private static void Unbound(AbstractBinding __instance) => bindings.Remove(__instance.Pointer);

	// This is the exact material used by UnitSkill/AutoExecutionEffect and
	// UpgradeSlotItem_V3(ActiveAbility)/InnerGlow in the game's own UI bundle.
	// Reuse its shader animation, border parameters and colour; no IMGUI text.
	private static Material? GetNativeMaterial()
	{
		if (nativeMaterial != null) return nativeMaterial;
		if (Time.realtimeSinceStartup < materialCheckAt) return null;
		materialCheckAt = Time.realtimeSinceStartup + 1;
		foreach (var material in Resources.FindObjectsOfTypeAll<Material>())
			if (material != null && material.name == "UI_Autocast_Active_Variant")
				return nativeMaterial = material;
		if (!materialWarning)
		{
			materialWarning = true;
			Plugin.Instance.Log.LogWarning("Native autocast material is not loaded yet; indicator waits for the game's UI asset. No substitute overlay is drawn.");
		}
		return null;
	}

	internal static void UpdateEffects()
	{
		bool show = Plugin.Context(out _, out var view) && Plugin.Instance.Indicators.Value;
		// Track the actual bound button RectTransform, not a view-model's optional
		// RectTransform field or whether its Update happens to be invoked natively.
		if (show)
			foreach (var pair in bindings.ToArray())
			{
				var binding = pair.Value;
				if (binding == null || !binding.IsBond)
				{
					bindings.Remove(pair.Key);
					continue;
				}
				if (!binding.gameObject.activeInHierarchy || !Resolve(binding.Target, out _, out string id, out int entity, out int slot)
					|| !Plugin.Owns(view, entity)) continue;
				var surface = binding.GetComponent<RectTransform>();
				if (surface == null) continue;
				if (!cards.TryGetValue(surface.Pointer, out var card)) cards.Add(surface.Pointer, card = new Card());
				card.Surface = surface;
				if (card.Identifier != id || card.Entity != entity || card.Slot != slot) card.FreeCheckedAt = -1;
				card.Identifier = id;
				card.Entity = entity;
				card.Slot = slot;
				if (Time.realtimeSinceStartup >= card.FreeCheckedAt)
				{
					card.FreeDefault = Purchaser.FreeDefault(view, entity, slot, id);
					card.FreeCheckedAt = Time.realtimeSinceStartup + 0.5f;
				}
				card.Frame = Time.frameCount;
			}
		var rendered = new HashSet<IntPtr>();
		foreach (var pair in cards.ToArray())
		{
			var card = pair.Value;
			if (card.Frame != Time.frameCount || !show)
			{
				if (card.Effect != null) Object.Destroy(card.Effect);
				cards.Remove(pair.Key);
				continue;
			}
			var rect = card.Surface;
			bool active = show && rect != null && rect.gameObject.activeInHierarchy && Plugin.IsOn(card.Identifier, card.FreeDefault);
			if (active && rect != null) active = rendered.Add(rect.Pointer);
			if (!active)
			{
				if (card.Effect != null) card.Effect.SetActive(false);
				continue;
			}
			if (card.Effect != null && card.RectPointer != rect!.Pointer)
			{
				Object.Destroy(card.Effect);
				card.Effect = null;
			}
			if (card.Effect == null)
			{
				var material = GetNativeMaterial();
				if (material == null) continue;
				var effect = new GameObject("AutoUpgrade.NativeAutocast", new Il2CppReferenceArray<Il2CppSystem.Type>(new[]
				{
					Il2CppType.Of<RectTransform>(), Il2CppType.Of<CanvasRenderer>(), Il2CppType.Of<Image>(), Il2CppType.Of<LayoutElement>()
				}));
				effect.layer = rect!.gameObject.layer;
				var effectRect = effect.GetComponent<RectTransform>();
				effectRect.SetParent(rect, false);
				effectRect.anchorMin = Vector2.zero;
				effectRect.anchorMax = Vector2.one;
				effectRect.anchoredPosition = Vector2.zero;
				effectRect.sizeDelta = Vector2.zero;
				effectRect.localScale = Vector3.one;
				var image = effect.GetComponent<Image>();
				image.material = material;
				image.color = Color.white;
				image.raycastTarget = false;
				image.maskable = true;
				effect.GetComponent<LayoutElement>().ignoreLayout = true;
				card.RectPointer = rect.Pointer;
				card.Effect = effect;
			}
			card.Effect.SetActive(true);
		}
	}
	internal static void Clear(bool forgetBindings = false)
	{
		foreach (var card in cards.Values)
			if (card.Effect != null) Object.Destroy(card.Effect);
		cards.Clear();
		if (forgetBindings) bindings.Clear();
		toggledFrame = -1;
		toggledEvent = IntPtr.Zero;
	}
}
