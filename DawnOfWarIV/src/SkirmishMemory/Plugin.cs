using System.Security.Cryptography;
using Assets.Code;
using Assets.Code.GameSetup;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Unity.IL2CPP;
using HarmonyLib;
using KingArt.BattleLib.Config;
using KingArt.BattleLib.Config.OperatorConfigs;
using KingArt.BattleLib.Factions;
using KingArt.UI.ViewModels;
using UnityEngine;

namespace SkirmishMemory;

[BepInPlugin(Id, "Skirmish Memory", "0.1.1")]
[BepInProcess("DawnOfWar4.exe")]
public sealed class Plugin : BasePlugin
{
	public const string Id = "local.dow4.skirmishmemory";
	private const string SupportedAssembly = "0106D97FE3C7739F14E26BCB5D4703AD03FABD4F81A66C43904F6BF9B6C25CE8";
	private static Plugin instance = null!;
	private static Settings? saved;
	private static bool applying, blocked;
	private static int initializing;
	private static string restored = "", lastWritten = "";
	private static float nextPoll;
	private static ConfigEntry<bool> enabled = null!, rememberMap = null!;
	private static string FilePath => Path.Combine(Paths.ConfigPath, "SkirmishMemory.settings.json");

	public override void Load()
	{
		instance = this;
		enabled = Config.Bind("General", "Enabled", true, "Remember solo skirmish choices between sessions.");
		rememberMap = Config.Bind("General", "RememberMap", true, "Select the last skirmish map when the skirmish map browser opens.");
		using var stream = File.OpenRead(Path.Combine(Paths.GameRootPath, "GameAssembly.dll"));
		using var sha = SHA256.Create();
		if (Convert.ToHexString(sha.ComputeHash(stream)) != SupportedAssembly)
		{
			Log.LogWarning("Inactive: Skirmish Memory targets installed build 6938.118397. Recheck APIs after updating the game.");
			return;
		}
		if (File.Exists(FilePath))
		{
			try { saved = Settings.Read(FilePath); lastWritten = Settings.Encode(saved); }
			catch (Exception error) { blocked = true; Log.LogError($"Settings preserved; Skirmish Memory disabled because the file could not be read: {error}"); return; }
		}
		var harmony = new Harmony(Id);
		try
		{
			Patch(harmony, typeof(GameSetupService), "SetupSingleplayerSlots", nameof(BeginInitialization), nameof(EndInitialization));
			Patch(harmony, typeof(GameSetupService), "SwitchScenario", nameof(BeforeSwitch), nameof(AfterSwitch));
			Patch(harmony, typeof(GameSetupService), "RequestGameStart", nameof(SaveService), null);
			Patch(harmony, typeof(GameSetupService), "DiscardCurrentGameSetup", nameof(SaveService), nameof(ClearSetup));
			Patch(harmony, typeof(PartyLobbyViewModel), "OnUpdate", null, nameof(Poll));
			Patch(harmony, typeof(ScenarioSetupViewModel), "OnUpdate", null, nameof(PollSetup));
			Patch(harmony, typeof(ScenarioSelectionViewModel), "Init", null, nameof(RestoreMap));
			foreach (string name in new[] { "SwitchFaction", "ChangeTeam", "ChangeFactionHero", "ChangeAIDifficulty", "AssignAIUser", "RemoveAIUser" })
				Patch(harmony, typeof(GameSetupSlot), name, null, nameof(SaveSlot));
			Log.LogInfo("Skirmish Memory 0.1.1 loaded. Lobby choices only: race, CPUs, difficulty, teams, heroes and map. Match-rule reading and writing removed.");
		}
		catch { harmony.UnpatchSelf(); throw; }
	}

	private static void Patch(Harmony harmony, Type type, string name, string? prefix, string? postfix)
	{
		var methods = AccessTools.GetDeclaredMethods(type).Where(m => m.Name == name).ToArray();
		if (methods.Length != 1) throw new MissingMethodException(type.FullName, name);
		harmony.Patch(methods[0], prefix == null ? null : new HarmonyMethod(typeof(Plugin), prefix),
			postfix == null ? null : new HarmonyMethod(typeof(Plugin), postfix));
	}

	private static bool Usable(GameSetupService? service)
		=> enabled.Value && !blocked && service?.CurrentSetup != null
			&& service.CurrentSetup.SetupType == GameSetupType.Skirmish && !service.CurrentSetup.IsMultiplayer
			&& string.IsNullOrEmpty(service.CurrentSetup.ContinuationId)
			&& service.CurrentSetup.SetupSlots != null && service.LocalSetupSlot != null;

	private static string Key(GameSetupConfig setup) => $"{setup.Pointer}:{setup.Scenario.Identifier}";
	private static void Guard(Action action)
	{
		try { action(); }
		catch (Exception error) { blocked = true; instance.Log.LogError($"Skirmish Memory stopped; stored settings preserved: {error}"); }
	}

	private static void BeginInitialization() => initializing++;
	private static void EndInitialization(GameSetupService __instance)
	{
		initializing = Math.Max(0, initializing - 1);
		// Restore from the lobby update after native setup/UI initialization finishes.
		restored = "";
	}
	private static void BeforeSwitch(GameSetupService __instance)
	{
		Guard(() => Save(__instance));
		initializing++;
	}
	private static void AfterSwitch(GameSetupService __instance)
	{
		initializing = Math.Max(0, initializing - 1);
		restored = "";
	}
	private static void ClearSetup() => restored = "";
	private static void SaveService(GameSetupService __instance) => Guard(() => Save(__instance));
	private static void SaveSlot(GameSetupSlot __instance) => Guard(() => Save(__instance.GameSetupService));
	private static void PollSetup(ScenarioSetupViewModel __instance)
		=> Tick(__instance._gameSetupService, () => __instance.RefreshStartingPositions());
	private static void Poll(PartyLobbyViewModel __instance)
		=> Tick(__instance._gameSetupService, () => __instance.RefreshPlayerSlots());
	private static void Tick(GameSetupService service, Action refresh)
	{
		if (Time.realtimeSinceStartup < nextPoll) return;
		nextPoll = Time.realtimeSinceStartup + 0.5f;
		Guard(() =>
		{
			if (!Usable(service) || initializing != 0 || applying || service.CurrentState != GameSetupState.Created) return;
			if (restored != Key(service.CurrentSetup))
			{
				Restore(service);
				refresh();
			}
			else Save(service);
		});
	}

	private static void RestoreMap(ScenarioSelectionViewModel __instance) => Guard(() =>
	{
		if (!enabled.Value || blocked || !rememberMap.Value || saved == null || __instance.Scenarios == null
			|| (__instance._validModesFilter & ScenarioModes.Skirmish) == 0) return;
		if (__instance._gameSetupService.CurrentSetup != null
			&& __instance._gameSetupService.CurrentSetup.SetupType != GameSetupType.Skirmish) return;
		for (int i = 0; i < __instance.Scenarios.Count; i++)
		{
			var item = __instance.Scenarios[i];
			if (item.ScenarioConfig.Identifier == saved.Scenario)
			{
				__instance.SetSelectScenario(item);
				break;
			}
		}
	});

	private static void Restore(GameSetupService service)
	{
		if (!Usable(service) || applying || initializing != 0) return;
		var setup = service.CurrentSetup;
		if (restored == Key(setup)) return;
		restored = Key(setup);
		if (saved == null) return;
		applying = true;
		try
		{
			int otherIndex = 0;
			foreach (var slot in setup.SetupSlots)
			{
				bool local = slot.IsOccupiedByLocalPlayer;
				var entry = saved.ForSlot(local, local ? -1 : otherIndex++);
				if (entry == null || !slot.DefaultConfig.IsPlayable) continue;
				if (!local)
				{
					if (entry.Cpu && slot.IsFree && Enum.IsDefined(typeof(AIDifficulty), entry.Difficulty))
						slot.AssignAIUser(AIType.Skirmish, (AIDifficulty)entry.Difficulty);
					else if (!entry.Cpu && slot.IsOccupiedByAI) slot.RemoveAIUser();
				}
				if (!local && !slot.IsOccupiedByAI) continue;
				var faction = (Faction)entry.Faction;
				if (slot.DefaultConfig.GetAvailableFactionsAsList().Contains(faction)) slot.SwitchFaction(faction);
				if (slot.IsOccupiedByAI && Enum.IsDefined(typeof(AIDifficulty), entry.Difficulty)) slot.ChangeAIDifficulty((AIDifficulty)entry.Difficulty);
				var team = (TeamId)entry.Team;
				if (slot.GetAvailableTeams().Contains(team)) slot.ChangeTeam(team);
				if (setup.Scenario.FactionsAvailableHeroes.TryGetValue(slot.BattleSetup.ChosenFaction, out var heroes))
					foreach (string hero in entry.Heroes)
						if (heroes.Contains(hero)) slot.ChangeFactionHero(hero);
			}
			instance.Log.LogInfo("Restored remembered solo skirmish settings using native setup methods.");
		}
		finally { applying = false; }
	}

	private static void Save(GameSetupService service)
	{
		if (!Usable(service) || applying || initializing != 0 || restored != Key(service.CurrentSetup)) return;
		var setup = service.CurrentSetup;
		var value = new Settings { Scenario = setup.Scenario.Identifier };
		foreach (var slot in setup.SetupSlots)
		{
			var native = slot.BattleSetup;
			var entry = new SlotSettings { Local = slot.IsOccupiedByLocalPlayer, Cpu = slot.IsOccupiedByAI,
				Faction = (int)native.ChosenFaction, Team = (int)native.ChosenTeam, Difficulty = (int)native.AIDifficulty };
			if (native.ChosenHeroIdentifiers != null)
				foreach (string hero in native.ChosenHeroIdentifiers) entry.Heroes.Add(hero);
			value.Slots.Add(entry);
		}
		if (value.Slots.Count(s => s.Local) != 1) return;
		string encoded = Settings.Encode(value);
		if (encoded == lastWritten) return;
		Settings.Write(FilePath, value);
		saved = value;
		lastWritten = encoded;
	}
}
