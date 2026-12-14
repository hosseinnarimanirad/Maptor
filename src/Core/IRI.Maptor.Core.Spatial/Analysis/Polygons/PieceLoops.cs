namespace IRI.Maptor.Core.Spatial.Analysis;

/// <summary>Chains boundary pieces end to start into closed loops (shared by <see cref="EnclosedGaps"/> and <see cref="PolygonBoolean"/>).</summary>
internal static class PieceLoops
{
    /// <summary>The closed loops, each in chain order; pieces that close no loop are dropped.</summary>
    /// <param name="items">The pieces, with whatever each carries.</param>
    /// <param name="pieceOf">The piece of an item.</param>
    /// <param name="tolerance">How close (metres) an end and the next start must be.</param>
    /// <param name="turnsRight">
    /// What to do where several pieces start at the end of one (rings that meet at a corner). False: the nearest
    /// start, the first found among equals. True: the piece that turns most to the right, and a loop closes only
    /// when that piece is the one it began with. With the pieces' own side on their left, this walks round the
    /// space on their right, so space that two rings close in between two corners they share is a loop of its own.
    /// </param>
    public static IEnumerable<List<TItem>> Chain<TItem>(IReadOnlyList<TItem> items, Func<TItem, RingPiece> pieceOf, double tolerance, bool turnsRight = false)
    {
        if (turnsRight)
            return ChainTurningRight(items, pieceOf, tolerance);

        return ChainNearest(items, pieceOf, tolerance);
    }

    private static IEnumerable<List<TItem>> ChainTurningRight<TItem>(IReadOnlyList<TItem> items, Func<TItem, RingPiece> pieceOf, double tolerance)
    {
        var used = new bool[items.Count];

        // the turn from one piece into the next: negative to the right, positive to the left, above -180 up to 180
        double Turn(RingPiece from, RingPiece to)
        {
            var (dx, dy) = (from.End.X - from.Start.X, from.End.Y - from.Start.Y);
            var (ox, oy) = (to.End.X - to.Start.X, to.End.Y - to.Start.Y);

            return Math.Atan2(dx * oy - dy * ox, dx * ox + dy * oy);
        }

        for (int first = 0; first < items.Count; first++)
        {
            if (used[first])
                continue;

            var loop = new List<int> { first };
            used[first] = true;

            var closed = false;

            while (true)
            {
                var last = pieceOf(items[loop[loop.Count - 1]]);

                var next = -1;
                var best = double.MaxValue;

                for (int k = 0; k < items.Count; k++)
                {
                    // the piece it began with may be come back to; no other used piece
                    if (used[k] && k != first)
                        continue;

                    var candidate = pieceOf(items[k]);

                    var dx = last.End.X - candidate.Start.X;
                    var dy = last.End.Y - candidate.Start.Y;

                    if (Math.Sqrt(dx * dx + dy * dy) > tolerance)
                        continue;

                    var turn = Turn(last, candidate);

                    if (turn < best)
                    {
                        best = turn;
                        next = k;
                    }
                }

                if (next < 0)
                    break;

                if (next == first)
                {
                    closed = true;
                    break;
                }

                used[next] = true;
                loop.Add(next);
            }

            if (closed)
                yield return loop.Select(k => items[k]).ToList();
        }
    }

    private static IEnumerable<List<TItem>> ChainNearest<TItem>(IReadOnlyList<TItem> items, Func<TItem, RingPiece> pieceOf, double tolerance)
    {
        var used = new bool[items.Count];

        double Gap((double X, double Y) p, (double X, double Y) q) => Math.Sqrt((p.X - q.X) * (p.X - q.X) + (p.Y - q.Y) * (p.Y - q.Y));

        for (int first = 0; first < items.Count; first++)
        {
            if (used[first])
                continue;

            var loop = new List<int> { first };
            used[first] = true;

            var closed = false;

            while (true)
            {
                var end = pieceOf(items[loop[loop.Count - 1]]).End;

                if (loop.Count > 2 && Gap(end, pieceOf(items[first]).Start) <= tolerance)
                {
                    closed = true;
                    break;
                }

                var next = -1;
                var best = double.MaxValue;

                for (int k = 0; k < items.Count; k++)
                {
                    if (used[k])
                        continue;

                    var gap = Gap(end, pieceOf(items[k]).Start);

                    if (gap <= tolerance && gap < best)
                    {
                        best = gap;
                        next = k;
                    }
                }

                if (next < 0)
                    break;

                used[next] = true;
                loop.Add(next);
            }

            if (closed)
                yield return loop.Select(k => items[k]).ToList();
        }
    }
}
