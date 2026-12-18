using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text.Json;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using KingArt.BattleLib;
using KingArt.BattleLib.Actors;
using KingArt.BattleLib.Data.Actions;
using KingArt.BattleLib.Factions;
using KingArt.BattleLib.Upgrades;
using KingArt.BattleLib.Upgrades.Commands;
using KingArt.BattleLib.Upgrades.Executors;
using UnityEngine;

namespace AutoUpgrade;

[BepInPlugin(Id, "Auto Upgrade", "0.1.7")]
[BepInProcess("DawnOfWar4.exe")]
public sealed class Plugin : BasePlugin
{
	public const string Id = "local.dow4.autoupgrade";
	private const string SupportedAssembly = "0106D97FE3C7739F14E26BCB5D4703AD03FABD4F81A66C43904F6BF9B6C25CE8";
	internal static Plugin Instance = null!;
	internal static BattleView? View;
	internal static bool Ready;
	internal static int ViewTick;
	internal static readonly Dictionary<string, bool> Overrides = new(StringComparer.Ordinal);
	internal static readonly Dictionary<string, bool> SizeCache = new(StringComparer.Ordinal);
	internal static readonly ConcurrentDictionary<string, Receipt> Orders = new();
	internal ConfigEntry<bool> Enabled = null!, SquadSizeDefault = null!, FreeBuildingDefault = null!, Indicators = null!, Verbose = null!;
	internal ConfigEntry<float> Interval = null!;
	private ConfigEntry<string> preferences = null!;
	private Harmony? harmony;

	internal sealed class Receipt
	{
		internal int AcknowledgedTick = -1;
	}

	public override void Load()
	{
		Instance = this;
		Enabled = Config.Bind("General", "Enabled", true, "Automatically buy upgrades marked AUTO. Multiplayer is always disabled.");
		SquadSizeDefault = Config.Bind("General", "SquadSizeByDefault", true, "Enable unambiguous squad-member additions by default. Right-click to opt out per upgrade.");
		FreeBuildingDefault = Config.Bind("General", "FreeBuildingUpgradesByDefault", true, "Enable unambiguous building upgrades and research with no subtractable resource costs. Non-consuming thresholds such as Waaagh must still be met. Right-click to opt out per upgrade.");
		Interval = Config.Bind("General", "CheckIntervalSeconds", 0.5f, new ConfigDescription("How often to check owned units for purchases.", new AcceptableValueRange<float>(0.25f, 5f)));
		Indicators = Config.Bind("Interface", "ShowAutoIndicators", true, "Show the game's native autocast effect on enabled upgrade cards.");
		Verbose = Config.Bind("Debug", "VerboseLogging", false, "Log native purchase requests and observed outcomes.");
		preferences = Config.Bind("Preferences", "UpgradeOverrides", "{}", "JSON mapping of exact upgrade identifiers to true/false. Updated by right-click. Global across sessions.");
		if (!ReadPreferences())
			return;
		preferences.SettingChanged += (_, _) => ReadPreferences();
		using (var stream = File.OpenRead(Path.Combine(Paths.GameRootPath, "GameAssembly.dll")))
		using (var sha = SHA256.Create())
		{
			if (Convert.ToHexString(sha.ComputeHash(stream)) != SupportedAssembly)
			{
				Log.LogWarning("Auto Upgrade inactive: game assembly differs from build 6938.118397 used for compilation. Recheck APIs before updating this plugin.");
				return;
			}
		}
		try
		{
			harmony = new Harmony(Id);
			Patch(typeof(BattleView), "NextTick", null, nameof(CaptureView));
			Patch(typeof(BattleView), "Dispose", nameof(DisposeView), null);
			Patch(typeof(Battle), "RequestStartUpgrade", nameof(ObserveRequest), null);
			Patch(typeof(StartUpgradeCommandExecutor), "Execute", null, nameof(ObserveExecution));
			harmony.Patch(AccessTools.DeclaredMethod(typeof(Battle), "RequestStartResearch"), prefix: new HarmonyMethod(typeof(ResearchPurchaser), nameof(ResearchPurchaser.ObserveRequest)));
			harmony.Patch(AccessTools.DeclaredMethod(typeof(KingArt.BattleLib.Research.Executors.StartResearchCommandExecutor), "Execute"), postfix: new HarmonyMethod(typeof(ResearchPurchaser), nameof(ResearchPurchaser.ObserveExecution)));
			UpgradeUi.Install(harmony);
			AddComponent<Purchaser>();
			Ready = true;
			Log.LogInfo("Auto Upgrade 0.1.7 loaded. Separate global/local condition validation with active-entry guards; research errors no longer stop equipment purchases; all multiplayer blocked.");
		}
		catch
		{
			harmony?.UnpatchSelf();
			Ready = false;
			throw;
		}
	}

	private void Patch(Type type, string name, string? prefix, string? postfix)
		=> harmony!.Patch(AccessTools.Method(type, name) ?? throw new MissingMethodException(type.FullName, name),
			prefix == null ? null : new HarmonyMethod(typeof(Plugin), prefix),
			postfix == null ? null : new HarmonyMethod(typeof(Plugin), postfix));

	private bool ReadPreferences()
	{
		try
		{
			var parsed = JsonSerializer.Deserialize<Dictionary<string, bool>>(preferences.Value)
				?? throw new FormatException("Expected a JSON object.");
			if (parsed.Keys.Any(string.IsNullOrWhiteSpace)) throw new FormatException("Empty upgrade identifier.");
			Overrides.Clear();
			foreach (var pair in parsed) Overrides.Add(pair.Key, pair.Value);
			return true;
		}
		catch (Exception error)
		{
			Log.LogError($"Invalid UpgradeOverrides; purchases disabled until corrected: {error.Message}");
			Enabled.Value = false;
			return false;
		}
	}

	internal static void Toggle(string id, IEnumerable<string> alternatives, bool freeDefault = false)
	{
		var next = new Dictionary<string, bool>(Overrides, StringComparer.Ordinal);
		bool on = Policy.Toggle(id, IsSize(id), Instance.SquadSizeDefault.Value, next, alternatives, freeDefault);
		Instance.preferences.Value = JsonSerializer.Serialize(next);
		Instance.Config.Save();
		Show($"Auto Upgrade: {id} — AUTO {(on ? "ON" : "OFF")}");
	}

	internal static bool IsSize(string id)
	{
		if (SizeCache.TryGetValue(id, out bool cached)) return cached;
		bool adds = false, replaces = false;
		var view = View;
		if (view == null || !Battle.UpgradeSystem.TryGetUpgradeOption(view.LocalPlayerBattleSlotId, id, out var model)) return false;
		if (model.UpgradeEffects != null)
			foreach (var effect in model.UpgradeEffects)
			{
				if (effect == null) continue;
				var defaults = effect.TryCast<AddDefaultModelToUnitActionConfigSimulationData>();
				var specific = effect.TryCast<AddModelToUnitActionConfigSimulationData>();
				adds |= defaults != null && defaults.Amount > 0 || specific != null && specific.Amount > 0;
				replaces |= effect.TryCast<ReplaceModelInUnitActionConfigSimulationData>() != null
					|| effect.TryCast<ReplaceModelsInUnitActionConfigSimulationData>() != null
					|| effect.TryCast<ConvertUnitActionConfigSimulationData>() != null
					|| effect.TryCast<RemoveSubUnitsActionSimulationData>() != null;
			}
		return SizeCache[id] = adds && !replaces;
	}

	internal static bool IsOn(string id, bool freeDefault = false) => Policy.Enabled(id, IsSize(id), Instance.SquadSizeDefault.Value, Overrides, freeDefault);
	internal static bool Context(out Battle battle, out BattleView view)
	{
		battle = Battle.Instance;
		view = View!;
		return Ready && Instance.Enabled.Value && battle != null && view != null && !Battle.IsMultiplayerGame
			&& view.SystemActorsReady && !view.GameFinished && view.LocalPlayerBattleSlotId != BattleSlotId.Invalid;
	}
	internal static bool Owns(BattleView view, int entity)
		=> view.EntitySystemActor.TryGetActor(entity, out var info) && info.BattleSlotId == view.LocalPlayerBattleSlotId;
	internal static string OrderKey(int entity, int slot) => $"{entity}:{slot}";
	private static void CaptureView(BattleView __instance)
	{
		View = __instance;
		ViewTick = __instance.CurrentTick;
	}
	private static void DisposeView(BattleView __instance)
	{
		if (View?.Pointer == __instance.Pointer) View = null;
	}
	private static void ObserveRequest(int entityId, int upgradeSlotId)
	{
		if (Ready && !Battle.IsMultiplayerGame)
			Orders.TryAdd(OrderKey(entityId, upgradeSlotId), new Receipt());
	}
	private static void ObserveExecution(StartUpgradeCommand __0)
	{
		if (Orders.TryGetValue(OrderKey(__0.EntityId, __0.UpgradeSlotId), out var receipt))
			System.Threading.Volatile.Write(ref receipt.AcknowledgedTick, ViewTick);
	}
	internal static void Show(string message)
	{
		Instance.Log.LogInfo(message);
	}
	public override bool Unload()
	{
		Ready = false;
		harmony?.UnpatchSelf();
		View = null;
		Orders.Clear();
		ResearchPurchaser.Clear();
		UpgradeUi.Clear(true);
		return true;
	}
}
