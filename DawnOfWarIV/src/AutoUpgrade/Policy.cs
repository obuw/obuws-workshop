namespace AutoUpgrade;

public sealed record Choice(string Identifier, bool SquadSize, bool Available, bool Free = false);
public sealed record SlotIdentity(int Id, bool MultiSlot, string Tag, int Start, int End);

public static class Policy
{
	public static bool SameChoiceGroup(SlotIdentity a, SlotIdentity b)
		=> a.Id == b.Id || (a.MultiSlot && b.MultiSlot && a.Tag == b.Tag && a.Start == b.Start && a.End == b.End);

	public static bool Enabled(string id, bool squadSize, bool defaultSquadSize, IReadOnlyDictionary<string, bool> overrides, bool freeDefault = false)
		=> overrides.TryGetValue(id, out bool enabled) ? enabled : (defaultSquadSize && squadSize) || freeDefault;

	public static bool ZeroCost(IEnumerable<float> amounts) => amounts.All(amount => float.IsFinite(amount) && amount == 0);
	public static bool ZeroSpendingCost(IEnumerable<(float Amount, bool Subtractable)> costs)
		=> costs.All(cost => float.IsFinite(cost.Amount) && cost.Amount >= 0 && (!cost.Subtractable || cost.Amount == 0));

	public static string? Select(IReadOnlyList<Choice> options, bool occupied, bool pending, bool immutable,
		bool defaultSquadSize, IReadOnlyDictionary<string, bool> overrides, bool defaultFree = false)
	{
		if (occupied || pending || immutable || options.Count == 0)
			return null;
		var unique = options.GroupBy(x => x.Identifier, StringComparer.Ordinal).Select(x => x.First()).ToArray();
		if (unique.Any(x => string.IsNullOrWhiteSpace(x.Identifier)))
			return null;
		var explicitChoices = unique.Where(x => overrides.TryGetValue(x.Identifier, out bool on) && on).ToArray();
		if (explicitChoices.Length == 1)
			return explicitChoices[0].Available ? explicitChoices[0].Identifier : null;
		if (explicitChoices.Length > 1 || unique.Length != 1)
			return null;
		var only = unique[0];
		return only.Available && Enabled(only.Identifier, only.SquadSize, defaultSquadSize, overrides, defaultFree && only.Free) ? only.Identifier : null;
	}

	public static bool Toggle(string id, bool squadSize, bool defaultSquadSize,
		Dictionary<string, bool> overrides, IEnumerable<string> alternatives, bool freeDefault = false)
	{
		bool enabled = !Enabled(id, squadSize, defaultSquadSize, overrides, freeDefault);
		if (enabled)
			foreach (string alternative in alternatives)
				if (!string.IsNullOrWhiteSpace(alternative) && alternative != id)
					overrides[alternative] = false;
		overrides[id] = enabled;
		return enabled;
	}
}
