namespace IRI.Maptor.Infrastructure.WebApi;

/// <summary>
/// Remembers why a Live layer still holds each fetched feature: the fetched tiles that brought it, and its use
/// as a row (a table page, a read by id). Its one job is to say which tiles and which feature ids may go when
/// the layer holds more than it should. It holds no feature, fetches nothing and decides nothing about pending
/// changes. Not thread safe: the layer calls it under its own lock.
/// </summary>
internal sealed class LiveFeatureHolds<TTile> where TTile : notnull
{
    private sealed class TileHold
    {
        public int[] Ids = Array.Empty<int>();

        public long Used;
    }

    private readonly Dictionary<TTile, TileHold> _tiles = new();

    /// <summary>Per feature id, how many held tiles brought it.</summary>
    private readonly Dictionary<int, int> _tileCount = new();

    /// <summary>Per feature id, when it was last used as a row.</summary>
    private readonly Dictionary<int, long> _rows = new();

    private long _clock;

    public int RowCount => _rows.Count;

    public void Clear()
    {
        _tiles.Clear();
        _tileCount.Clear();
        _rows.Clear();
    }

    /// <summary>A tile was fetched with these features. Fetched again, it holds the new list; a feature only the old list had is held as a row.</summary>
    public void HoldTile(TTile tile, IEnumerable<int> ids)
    {
        var held = ids.Distinct().ToArray();

        foreach (var id in held)
            _tileCount[id] = _tileCount.TryGetValue(id, out var count) ? count + 1 : 1;

        var orphans = new List<int>();

        ReleaseTile(tile, orphans);

        _tiles[tile] = new TileHold { Ids = held, Used = ++_clock };

        HoldRows(orphans);
    }

    /// <summary>The tile was used by a read just now.</summary>
    public void TouchTile(TTile tile)
    {
        if (_tiles.TryGetValue(tile, out var hold))
            hold.Used = ++_clock;
    }

    /// <summary>These features were used as rows just now.</summary>
    public void HoldRows(IEnumerable<int> ids)
    {
        var now = ++_clock;

        foreach (var id in ids)
            _rows[id] = now;
    }

    /// <summary>
    /// Lets go: first the rows beyond the <paramref name="maxRows"/> most recent; then, while more than
    /// <paramref name="target"/> of the <paramref name="held"/> features would stay, the tiles used longest ago,
    /// never the <paramref name="keepTiles"/> most recent. Returns the tiles let go and the ids nothing holds now.
    /// </summary>
    public (List<TTile> Tiles, List<int> Ids) Release(int held, int target, int maxRows, int keepTiles)
    {
        var tiles = new List<TTile>();
        var freed = new List<int>();

        if (_rows.Count > maxRows)
        {
            foreach (var id in _rows.OrderBy(r => r.Value).Take(_rows.Count - maxRows).Select(r => r.Key).ToList())
            {
                _rows.Remove(id);

                if (!_tileCount.ContainsKey(id))
                    freed.Add(id);
            }
        }

        if (held - freed.Count > target && _tiles.Count > keepTiles)
        {
            foreach (var tile in _tiles.OrderBy(t => t.Value.Used).Take(_tiles.Count - keepTiles).Select(t => t.Key).ToList())
            {
                if (held - freed.Count <= target)
                    break;

                tiles.Add(tile);

                ReleaseTile(tile, freed);
            }
        }

        return (tiles, freed);
    }

    private void ReleaseTile(TTile tile, List<int> freed)
    {
        if (!_tiles.Remove(tile, out var hold))
            return;

        foreach (var id in hold.Ids)
        {
            var count = _tileCount[id] - 1;

            if (count > 0)
            {
                _tileCount[id] = count;
                continue;
            }

            _tileCount.Remove(id);

            if (!_rows.ContainsKey(id))
                freed.Add(id);
        }
    }
}
