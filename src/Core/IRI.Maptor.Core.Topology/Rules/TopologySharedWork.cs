namespace IRI.Maptor.Core.Topology.Rules;

/// <summary>
/// Work that several rules of one check share (a layer's prepared lines, one line index used by five rules), kept
/// with what it is for, so that the check can drop it as soon as no later rule can use it instead of holding every
/// piece until the check ends.
/// </summary>
public sealed class TopologySharedWork
{
    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    /// <summary>The number of pieces held now.</summary>
    public int Count => _entries.Count;

    /// <summary>
    /// The piece stored under <paramref name="key"/>, or the one <paramref name="create"/> makes now.
    /// </summary>
    /// <param name="layers">The layers the piece is made from; null to keep it until the check ends.</param>
    /// <param name="ruleTypeIds">The rule types that use it; null for any rule type that reads all of <paramref name="layers"/>.</param>
    public TValue Get<TValue>(string key, Func<TValue> create, IReadOnlyCollection<string>? layers = null, IReadOnlyCollection<string>? ruleTypeIds = null)
        where TValue : class
    {
        if (_entries.TryGetValue(key, out var existing))
            return (TValue)existing.Value;

        var created = create();

        _entries[key] = new Entry(created, layers, ruleTypeIds);

        return created;
    }

    /// <summary>
    /// Drops every piece that none of <paramref name="laterRules"/> can use: a rule can use a piece when it reads all of
    /// the piece's layers and, when the piece names rule types, is of one of them.
    /// </summary>
    /// <param name="laterRules">The rules still to run, each with the layers it reads.</param>
    public void Release(IReadOnlyList<(string RuleTypeId, IReadOnlyCollection<string> Layers)> laterRules)
    {
        if (laterRules is null)
            throw new ArgumentNullException(nameof(laterRules));

        var unused = _entries
            .Where(e => e.Value.Layers is not null && !laterRules.Any(r => e.Value.CanBeUsedBy(r.RuleTypeId, r.Layers)))
            .Select(e => e.Key)
            .ToList();

        foreach (var key in unused)
            _entries.Remove(key);
    }

    private sealed class Entry
    {
        public Entry(object value, IReadOnlyCollection<string>? layers, IReadOnlyCollection<string>? ruleTypeIds)
        {
            Value = value;
            Layers = layers?.ToList();
            RuleTypeIds = ruleTypeIds?.ToList();
        }

        public object Value { get; }

        public IReadOnlyList<string>? Layers { get; }

        public IReadOnlyList<string>? RuleTypeIds { get; }

        public bool CanBeUsedBy(string ruleTypeId, IReadOnlyCollection<string> layers)
            => (RuleTypeIds is null || RuleTypeIds.Contains(ruleTypeId)) && Layers!.All(layers.Contains);
    }
}
