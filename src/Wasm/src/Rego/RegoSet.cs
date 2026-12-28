namespace OpaDotNet.Wasm.Rego;

/// <summary>
/// Marks a sequence to be serialized as a Rego set.
/// Doesn't remove duplicates: OPA does that when it parses the value.
/// </summary>
internal sealed class RegoSet<T>(IEnumerable<T> items)
{
    public IReadOnlyCollection<T> Items { get; } = items as IReadOnlyCollection<T> ?? items.ToArray();
}