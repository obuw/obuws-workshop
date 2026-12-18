using System.Text.Json;
using AutoUpgrade;

int cases = 0;
var preferences = new Dictionary<string, bool>(StringComparer.Ordinal);
Choice size = new("squad_size", true, true);
Choice plasma = new("plasma", false, true);
Choice melta = new("melta", false, true);

void Equal<T>(string name, T expected, T actual)
{
	if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"{name}: expected {expected}, got {actual}");
	Console.WriteLine("PASS " + name);
	cases++;
}
string? Select(Choice[] choices, bool occupied = false, bool pending = false, bool immutable = false)
	=> Policy.Select(choices, occupied, pending, immutable, true, preferences);

Equal("squad-size defaults on", "squad_size", Select(new[] { size }));
Equal<string?>("ordinary upgrade defaults off", null, Select(new[] { plasma }));
Equal("right-click default size opts out", false, Policy.Toggle(size.Identifier, true, true, preferences, new[] { size.Identifier }));
Equal<string?>("size opt-out honored", null, Select(new[] { size }));
Equal("second right-click restores size", true, Policy.Toggle(size.Identifier, true, true, preferences, new[] { size.Identifier }));
Equal("explicit weapon preference on", true, Policy.Toggle(plasma.Identifier, false, true, preferences, new[] { "plasma", "melta" }));
Equal("explicit choice selected", "plasma", Select(new[] { plasma, melta }));
Equal<string?>("technology-locked choice waits", null, Select(new[] { plasma with { Available = false }, melta }));
Equal("choose alternative", true, Policy.Toggle("melta", false, true, preferences, new[] { "plasma", "melta" }));
Equal("old alternative switched off", false, preferences["plasma"]);
Equal("new alternative selected", "melta", Select(new[] { plasma, melta }));
Equal<string?>("existing choice never overwritten", null, Select(new[] { plasma, melta }, occupied: true));
Equal<string?>("pending order never duplicated", null, Select(new[] { plasma, melta }, pending: true));
Equal<string?>("immutable slot never changed", null, Select(new[] { plasma, melta }, immutable: true));
preferences["plasma"] = true;
Equal<string?>("conflicting config blocks purchases", null, Select(new[] { plasma, melta }));
preferences.Clear();
Equal<string?>("defaults never choose among alternatives", null, Select(new[] { size, plasma }));
Equal<string?>("locked size upgrade waits", null, Select(new[] { size with { Available = false } }));
Equal("duplicate registration is one option", "squad_size", Select(new[] { size, size }));
Policy.Toggle("plasma", false, true, preferences, new[] { "plasma", "melta" });
var restored = JsonSerializer.Deserialize<Dictionary<string, bool>>(JsonSerializer.Serialize(preferences))!;
Equal("preferences survive serialization", "plasma", Policy.Select(new[] { plasma, melta }, false, false, false, true, restored));
Equal<string?>("empty slot stays idle", null, Select(Array.Empty<Choice>()));
var weaponSlot = new SlotIdentity(2, false, "weapon", 2, 3);
var sizeSlot = new SlotIdentity(3, false, "moremodels", 3, 4);
Equal("adjacent single slots are independent decisions", false, Policy.SameChoiceGroup(weaponSlot, sizeSlot));
Equal("single slot is grouped with itself", true, Policy.SameChoiceGroup(weaponSlot, weaponSlot));
var doubleA = new SlotIdentity(4, true, "weapon", 4, 6);
var doubleB = new SlotIdentity(5, true, "weapon", 4, 6);
Equal("double-slot alternatives share a decision", true, Policy.SameChoiceGroup(doubleA, doubleB));
Equal("neighbour at group end is excluded", false, Policy.SameChoiceGroup(doubleA, new SlotIdentity(6, false, "moremodels", 6, 7)));
Equal("distinct multi-slot tags do not conflict", false, Policy.SameChoiceGroup(doubleA, doubleB with { Tag = "nob" }));
var orkPreferences = new Dictionary<string, bool>
{
	["upg_ork_shootaboy_bigshoota"] = true,
	["upg_ork_shootaboy_moremodels"] = true,
	["upg_ork_boy_nob"] = true
};
// Big Shoota's asset has an empty UpgradeConditions list. A UI conditions
// object is not part of this decision; native game availability is authoritative.
Equal("unconditional Big Shoota remains selectable with independent size/Nob preferences", "upg_ork_shootaboy_bigshoota",
	Policy.Select(new[] { new Choice("upg_ork_shootaboy_bigshoota", false, true) }, false, false, false, true, orkPreferences));
Equal<string?>("native denial still blocks Big Shoota", null,
	Policy.Select(new[] { new Choice("upg_ork_shootaboy_bigshoota", false, false) }, false, false, false, true, orkPreferences));
var workQueue = new PurchaseQueue<string>();
workQueue.Enqueue("failed squad upgrade");
workQueue.Enqueue("captured point");
workQueue.Enqueue("other squad");
var failed = workQueue.Dequeue();
workQueue.Enqueue(failed);
Equal("unconfirmed purchase goes behind captured point", "captured point", workQueue.Dequeue());
Equal("unrelated squad proceeds without retry cooldown", "other squad", workQueue.Dequeue());
Equal("failed purchase remains at queue tail", "failed squad upgrade", workQueue.Dequeue());
workQueue.Enqueue("same slot");
workQueue.Enqueue("same slot");
Equal("queue prevents duplicate slots", 1, workQueue.Count);
var budget = new PurchaseBudget<string>();
var thirtyReq = new Dictionary<string, float> { ["req"] = 30 };
Equal("first request can reserve resources", true, budget.CanReserve(thirtyReq, _ => 50));
budget.Reserve(thirtyReq);
Equal("pending request cannot overspend stale resource snapshot", false, budget.CanReserve(thirtyReq, _ => 50));
Equal("remaining resources can fund unrelated cheaper request", true,
	budget.CanReserve(new Dictionary<string, float> { ["req"] = 20 }, _ => 50));
Equal("each currency must remain affordable", false,
	budget.CanReserve(new Dictionary<string, float> { ["req"] = 10, ["power"] = 6 }, resource => resource == "req" ? 50 : 5));
var freePreferences = new Dictionary<string, bool>();
var freeBuilding = new Choice("free_building_upgrade", false, true, true);
string? FreeSelect(params Choice[] choices) => Policy.Select(choices, false, false, false, true, freePreferences, true);
Equal("free building upgrade defaults on without a right click", freeBuilding.Identifier, FreeSelect(freeBuilding));
Equal("newly available free upgrade is selected", freeBuilding.Identifier, FreeSelect(freeBuilding with { Available = true }));
Equal<string?>("locked free upgrade waits for native requirements", null, FreeSelect(freeBuilding with { Available = false }));
Equal<string?>("upgrade with a nonzero cost does not get free default", null, FreeSelect(freeBuilding with { Free = false }));
Equal<string?>("free alternatives require a player choice", null,
	FreeSelect(freeBuilding, new Choice("alternative", false, true, true)));
Equal("right click turns default free autocast off", false,
	Policy.Toggle(freeBuilding.Identifier, false, true, freePreferences, new[] { freeBuilding.Identifier }, true));
Equal<string?>("free upgrade opt-out prevents automatic purchase", null, FreeSelect(freeBuilding));
var reloaded = JsonSerializer.Deserialize<Dictionary<string, bool>>(JsonSerializer.Serialize(freePreferences))!;
Equal("free upgrade opt-out survives session serialization", false,
	Policy.Enabled(freeBuilding.Identifier, false, true, reloaded, true));
Equal("second right click restores free autocast", true,
	Policy.Toggle(freeBuilding.Identifier, false, true, freePreferences, new[] { freeBuilding.Identifier }, true));
Equal("restored free preference selected", freeBuilding.Identifier, FreeSelect(freeBuilding));
Equal("empty native cost list is free", true, Policy.ZeroCost(Array.Empty<float>()));
Equal("all currencies must be exactly zero", true, Policy.ZeroCost(new[] { 0f, 0f, 0f }));
Equal("power cost prevents free classification", false, Policy.ZeroCost(new[] { 0f, 5f }));
Equal("negative cost is not classified as free", false, Policy.ZeroCost(new[] { -1f }));
Equal("NaN cost is not classified as free", false, Policy.ZeroCost(new[] { float.NaN }));
Equal("infinite cost is not classified as free", false, Policy.ZeroCost(new[] { float.PositiveInfinity }));
Equal<string?>("occupied free slot cannot be replaced", null,
	Policy.Select(new[] { freeBuilding }, true, false, false, true, freePreferences, true));
Equal<string?>("pending free order cannot be duplicated", null,
	Policy.Select(new[] { freeBuilding }, false, true, false, true, freePreferences, true));
Equal("regression: later Ork research with a Waaagh-only threshold has no spending cost", true,
	Policy.ZeroSpendingCost(new[] { (28f, false) }));
Equal("Waaagh threshold plus zero requisition remains free", true,
	Policy.ZeroSpendingCost(new[] { (28f, false), (0f, true) }));
Equal("Waaagh threshold does not make a paid upgrade free", false,
	Policy.ZeroSpendingCost(new[] { (28f, false), (5f, true) }));
Equal("negative threshold does not qualify", false, Policy.ZeroSpendingCost(new[] { (-1f, false) }));
Equal("invalid threshold does not qualify", false, Policy.ZeroSpendingCost(new[] { (float.NaN, false) }));
var unlockedResearch = new Choice("research:res_ork_basicboys_damage_2", false, false,
	Policy.ZeroSpendingCost(new[] { (28f, false) }));
var noResearchOverrides = new Dictionary<string, bool>();
Equal<string?>("later research waits while native requirements are unmet", null,
	Policy.Select(new[] { unlockedResearch }, false, false, false, false, noResearchOverrides, true));
Equal("later research becomes automatic when native requirements change", unlockedResearch.Identifier,
	Policy.Select(new[] { unlockedResearch with { Available = true } }, false, false, false, false, noResearchOverrides, true));
noResearchOverrides[unlockedResearch.Identifier] = false;
Equal<string?>("threshold-only research still honors persistent opt-out", null,
	Policy.Select(new[] { unlockedResearch with { Available = true } }, false, false, false, false, noResearchOverrides, true));
Console.WriteLine($"{cases} offline policy/scheduler checks passed. No game process launched.");
