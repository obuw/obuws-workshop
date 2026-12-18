namespace AutoUpgrade;

// One entry per entity/slot; failed purchases return to the tail. Processing
// uses a bounded snapshot so a failure cannot spin repeatedly in one scan.
public sealed class PurchaseQueue<T> where T : notnull
{
	private readonly Queue<T> queue = new();
	private readonly HashSet<T> queued = new();
	public int Count => queue.Count;
	public void Enqueue(T item)
	{
		if (queued.Add(item)) queue.Enqueue(item);
	}
	public T Dequeue()
	{
		var item = queue.Dequeue();
		queued.Remove(item);
		return item;
	}
	public void Clear()
	{
		queue.Clear();
		queued.Clear();
	}
}

public sealed class PurchaseBudget<T> where T : notnull
{
	private readonly Dictionary<T, float> committed = new();
	public void Reserve(IEnumerable<KeyValuePair<T, float>> costs)
	{
		foreach (var cost in costs)
			committed[cost.Key] = committed.GetValueOrDefault(cost.Key) + Math.Max(0, cost.Value);
	}
	public bool CanReserve(IReadOnlyDictionary<T, float> costs, Func<T, float> available)
		=> costs.All(cost => Math.Max(0, cost.Value) + committed.GetValueOrDefault(cost.Key) <= available(cost.Key));
}
