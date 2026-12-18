using System.Text.Json;

namespace SkirmishMemory;

public sealed class Settings
{
	public int Version { get; set; } = 2;
	public string Scenario { get; set; } = "";
	public List<SlotSettings> Slots { get; set; } = new();

	public static Settings Read(string path)
	{
		var value = JsonSerializer.Deserialize<Settings>(File.ReadAllText(path))
			?? throw new FormatException("Expected skirmish settings.");
		if (value.Version is not (1 or 2) || value.Slots == null
			|| value.Slots.Count > 32 || value.Slots.Any(s => s == null || s.Heroes == null)
			|| value.Slots.Count(s => s.Local) != 1)
			throw new FormatException("Unsupported or invalid skirmish settings.");
		// Legacy match modifiers are deliberately ignored during deserialization.
		value.Version = 2;
		return value;
	}

	public static string Encode(Settings value) => JsonSerializer.Serialize(value, new JsonSerializerOptions { WriteIndented = true });

	public static void Write(string path, Settings value)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(path)!);
		string temporary = path + ".tmp";
		File.WriteAllText(temporary, Encode(value));
		if (File.Exists(path)) File.Replace(temporary, path, path + ".bak");
		else File.Move(temporary, path);
	}

	// The local player's row can change between maps. Match it by role,
	// then match CPU/empty rows by their ordinal among the remaining slots.
	public SlotSettings? ForSlot(bool local, int otherIndex)
		=> local ? Slots.FirstOrDefault(s => s.Local) : Slots.Where(s => !s.Local).ElementAtOrDefault(otherIndex);
}

public sealed class SlotSettings
{
	public bool Local { get; set; }
	public bool Cpu { get; set; }
	public int Faction { get; set; }
	public int Difficulty { get; set; }
	public int Team { get; set; }
	public List<string> Heroes { get; set; } = new();
}
