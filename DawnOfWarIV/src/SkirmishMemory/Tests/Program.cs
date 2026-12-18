using SkirmishMemory;

int checks = 0;
void Check(string name, bool condition)
{
	if (!condition) throw new Exception(name);
	checks++;
	Console.WriteLine("PASS " + name);
}
var directory = Path.Combine(Path.GetTempPath(), "SkirmishMemory-check-" + Guid.NewGuid());
string path = Path.Combine(directory, "settings.json");
var first = new Settings
{
	Scenario = "map_test",
	Slots = new()
	{
		new() { Cpu = true, Faction = 3, Difficulty = 4, Team = 2, Heroes = new() { "hero_cpu" } },
		new() { Local = true, Faction = 2, Team = 1, Heroes = new() { "hero_player" } },
		new() { Cpu = false, Faction = 4, Difficulty = 2, Team = 2 }
	}
};
Settings.Write(path, first);
var loaded = Settings.Read(path);
Check("race survives disk reload", loaded.ForSlot(true, -1)!.Faction == 2);
Check("CPU race survives disk reload", loaded.ForSlot(false, 0)!.Faction == 3);
Check("CPU difficulty survives disk reload", loaded.ForSlot(false, 0)!.Difficulty == 4);
Check("empty CPU slot survives disk reload", !loaded.ForSlot(false, 1)!.Cpu);
Check("local row matched by role when row order changes", loaded.ForSlot(true, 0)!.Local);
Check("smaller map can use a subset of stored CPU rows", loaded.ForSlot(false, 0)!.Cpu);
Check("larger map leaves additional rows at game defaults", loaded.ForSlot(false, 2) == null);
Check("teams survive disk reload", loaded.ForSlot(false, 0)!.Team == 2);
Check("hero choices survive disk reload", loaded.ForSlot(true, -1)!.Heroes.SequenceEqual(new[] { "hero_player" }));
Check("map survives disk reload", loaded.Scenario == "map_test");
loaded.Slots[0].Difficulty = 1;
Settings.Write(path, loaded);
Check("changed difficulty replaces stored choice", Settings.Read(path).Slots[0].Difficulty == 1);
Check("previous settings retained as backup", Settings.Read(path + ".bak").Slots[0].Difficulty == 4);
string valid = File.ReadAllText(path);
File.WriteAllText(path, valid.Replace("\"Version\": 2", "\"Version\": 999"));
bool rejected = false;
try { Settings.Read(path); } catch (FormatException) { rejected = true; }
Check("unsupported data version rejected", rejected);
File.WriteAllText(path, "{broken");
rejected = false;
try { Settings.Read(path); } catch (System.Text.Json.JsonException) { rejected = true; }
Check("corrupt settings rejected without writing", rejected && File.ReadAllText(path) == "{broken");
var affected = Settings.Read(Path.Combine(AppContext.BaseDirectory, "affected-settings.json"));
Check("legacy fixture preserves races and difficulty", affected.Slots[0].Faction == 2 && affected.Slots[1].Difficulty == 1);
Check("legacy match-rule fields discarded during migration", !Settings.Encode(affected).Contains("Modifiers") && !Settings.Encode(affected).Contains("Switches") && !Settings.Encode(affected).Contains("3.530644"));
Check("legacy file migrates to lobby-only schema", affected.Version == 2);
File.Delete(path);
File.Delete(path + ".bak");
Directory.Delete(directory);
Console.WriteLine($"{checks} offline persistence and row-mapping checks passed. Game not launched.");
