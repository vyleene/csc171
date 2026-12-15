#nullable enable

using System;
using System.Collections.Generic;
using System.Threading;
using Godot;

namespace Kinfield.Simulation;

// Tile queries are supplied by the caller; ordinary roaming favors preferred habitat.
public sealed class GroundAnimalNavigation(
    Func<Vector2I, bool> isWalkable,
    Func<Vector2I, bool> isPreferredHabitat,
    Func<Vector2I, Vector2I, bool>? allowsStep = null)
{
    private const int Left = 1 << 0;
    private const int Right = 1 << 1;
    private const int Up = 1 << 2;
    private const int Down = 1 << 3;
    private static readonly Vector2I[] Cardinal = [Vector2I.Left, Vector2I.Right, Vector2I.Up, Vector2I.Down];
    private static readonly (Vector2I Offset, int Sides)[] Diagonal =
    [
        (new(-1, -1), Left | Up), (new(1, -1), Right | Up),
        (new(-1, 1), Left | Down), (new(1, 1), Right | Down),
    ];
    [NonSerialized] private SearchScratch? _scratch;

    internal void Bind(Func<Vector2I, bool> walkable, Func<Vector2I, bool> preferred)
    {
        isWalkable = walkable;
        isPreferredHabitat = preferred;
    }

    internal void BindExclusion(GroundAnimalNavigation filtered, Func<Vector2I, bool> excluded) =>
        filtered.Bind(tile => isWalkable(tile) && !excluded(tile), isPreferredHabitat);

    // Share terrain rules without changing the navigator used by other species.
    internal GroundAnimalNavigation Excluding(Func<Vector2I, bool> excluded) =>
        new(tile => isWalkable(tile) && !excluded(tile), isPreferredHabitat, allowsStep);

    internal bool IsInHabitat(Vector2I tile) => isWalkable(tile) && isPreferredHabitat(tile);

    internal int Neighbors(Vector2I tile, Span<Vector2I> neighbors, bool preferredOnly = false)
    {
        int count = 0;
        int openSides = 0;
        for (int direction = 0; direction < Cardinal.Length; direction++)
        {
            var next = tile + Cardinal[direction];
            if (!CanEnterFrom(tile, next, preferredOnly))
                continue;
            neighbors[count++] = next;
            openSides |= 1 << direction;
        }

        // Diagonals must be reachable from both side tiles; do not cut blocked corners.
        foreach (var (offset, sides) in Diagonal)
        {
            if ((openSides & sides) != sides)
                continue;
            var next = tile + offset;
            var horizontal = tile + new Vector2I(offset.X, 0);
            var vertical = tile + new Vector2I(0, offset.Y);
            if (CanEnterDiagonal(horizontal, vertical, next, preferredOnly))
                neighbors[count++] = next;
        }
        return count;
    }

    internal bool CanMove(Vector2I from, Vector2I to)
    {
        var offset = to - from;
        if (offset == Vector2I.Zero || offset.X is < -1 or > 1 || offset.Y is < -1 or > 1)
            return false;
        if (offset.X == 0 || offset.Y == 0)
            return CanEnterFrom(from, to, preferredOnly: false);

        var horizontal = from + new Vector2I(offset.X, 0);
        var vertical = from + new Vector2I(0, offset.Y);
        return CanEnterFrom(from, horizontal, preferredOnly: false)
            && CanEnterFrom(from, vertical, preferredOnly: false)
            && CanEnterDiagonal(horizontal, vertical, to, preferredOnly: false);
    }

    private bool CanEnter(Vector2I tile, bool preferredOnly) =>
        isWalkable(tile) && (!preferredOnly || isPreferredHabitat(tile));

    private bool CanEnterFrom(Vector2I from, Vector2I to, bool preferredOnly) =>
        CanEnter(to, preferredOnly) && CanStep(from, to);

    private bool CanEnterDiagonal(Vector2I horizontal, Vector2I vertical, Vector2I to, bool preferredOnly) =>
        CanEnter(to, preferredOnly) && CanStep(horizontal, to) && CanStep(vertical, to);

    // Swap adjacent step directions only if the resulting route is equally long, safe,
    // and leaves habitat costs unchanged. Forced crossings and the destination stay fixed.
    internal void VaryRoute(Vector2I start, List<Vector2I> route, Random random, bool preserveHabitat = false)
    {
        for (int index = route.Count - 2; index >= 0; index--)
            TrySwap(index);
        for (int index = 0; index < route.Count - 1; index++)
            TrySwap(index);

        void TrySwap(int index)
        {
            var before = index == 0 ? start : route[index - 1];
            var middle = route[index];
            var after = route[index + 1];
            var alternate = before + (after - middle);
            if (alternate != middle && random.Next(2) == 0
                && CanMove(before, alternate) && CanMove(alternate, after)
                && (!preserveHabitat || isPreferredHabitat(middle) == isPreferredHabitat(alternate)))
                route[index] = alternate;
        }
    }

    // The legacy route search uses FIFO discovery and revisits a tile if it finds a cheaper path.
    internal List<Vector2I>? FindRoute(Vector2I start, Func<Vector2I, bool> isGoal, int maxSteps,
        double outsidePenalty = 0, Func<Vector2I, int>? goalPenalty = null)
    {
        var scratch = RentScratch();
        try
        {
            var steps = scratch.RouteSteps;
            var cheapest = scratch.Cheapest;
            steps.Clear();
            cheapest.Clear();
            steps.Add(new(start, 0, 0, -1));
            cheapest.Add(start, 0);
            int best = -1;
            double bestCost = double.PositiveInfinity;
            Span<Vector2I> neighbors = stackalloc Vector2I[8];

            // The append-only frontier doubles as the parent chain for route reconstruction.
            for (int index = 0; index < steps.Count; index++)
            {
                var step = steps[index];
                if (best >= 0 && step.Cost >= bestCost)
                    continue;
                if (isGoal(step.Tile))
                {
                    int surcharge = goalPenalty?.Invoke(step.Tile) ?? 0;
                    if (step.Cost + surcharge < bestCost)
                    {
                        best = index;
                        bestCost = step.Cost + surcharge;
                    }
                    if (surcharge == 0)
                    {
                        if (outsidePenalty == 0)
                            break;
                        continue;
                    }
                }
                if (step.Depth >= maxSteps || step.Cost + 1 >= bestCost)
                    continue;

                foreach (var next in neighbors[..Neighbors(step.Tile, neighbors)])
                {
                    // Neighbors already established walkability; only habitat adds a penalty.
                    double cost = step.Cost + 1 + (outsidePenalty > 0 && !isPreferredHabitat(next) ? outsidePenalty : 0);
                    if (!cheapest.TryAdd(next, cost))
                    {
                        if (outsidePenalty <= 0 || cost >= cheapest[next])
                            continue;
                        cheapest[next] = cost;
                    }
                    steps.Add(new(next, step.Depth + 1, cost, index));
                }
            }

            if (best < 0)
                return null;
            List<Vector2I> route = new(steps[best].Depth);
            for (int index = best; index > 0; index = steps[index].Parent)
                route.Add(steps[index].Tile);
            route.Reverse();
            return route;
        }
        finally
        {
            ReturnScratch(scratch);
        }
    }

    internal List<Vector2I>? FindRoamRoute(Vector2I start, Vector2 heading, List<Vector2I> recentTiles, Random random)
    {
        const int radius = 14;
        var scratch = RentScratch();
        try
        {
            var steps = scratch.RoamSteps;
            var visited = scratch.Visited;
            var recent = scratch.Recent;
            steps.Clear();
            visited.Clear();
            recent.Clear();
            recent.UnionWith(recentTiles);
            steps.Add(new(start, 0, Vector2.Zero, 0, -1, IsInHabitat(start), double.NegativeInfinity));
            visited.Add(start);
            double bestRank = double.NegativeInfinity;
            Span<Vector2I> neighbors = stackalloc Vector2I[8];

            for (int index = 0; index < steps.Count; index++)
            {
                var step = steps[index];
                if (step.Depth == radius)
                    continue;

                foreach (var next in neighbors[..Neighbors(step.Tile, neighbors)])
                {
                    if (visited.Contains(next))
                        continue;
                    bool preferred = isPreferredHabitat(next);
                    // Ordinary roaming can leave an exclusion, but cannot enter one from preferred habitat.
                    if (step.Preferred && !preferred)
                        continue;
                    visited.Add(next);
                    var offset = (Vector2)(next - start);
                    var firstHeading = step.Depth == 0 ? offset.Normalized() : step.Heading;
                    int revisits = step.Revisits + (recent.Contains(next) ? 1 : 0);
                    int depth = step.Depth + 1;
                    double rank = offset.Length() - 3.0 * revisits / depth
                        + 1.5 * firstHeading.Dot(heading) + (preferred ? 0.65 + radius : -0.65);
                    bestRank = Math.Max(bestRank, rank);
                    steps.Add(new(next, depth, firstHeading, revisits, index, preferred, rank));
                }
            }

            double cutoff = bestRank - 0.85;
            var choices = scratch.RoamChoices;
            choices.Clear();
            for (int index = 1; index < steps.Count; index++)
                if (steps[index].Rank >= cutoff)
                    choices.Add(index);
            if (choices.Count == 0)
                return null;

            int chosen = choices[random.Next(choices.Count)];
            List<Vector2I> route = new(steps[chosen].Depth);
            for (int index = chosen; index > 0; index = steps[index].Parent)
                route.Add(steps[index].Tile);
            route.Reverse();
            return route;
        }
        finally
        {
            ReturnScratch(scratch);
        }
    }

    private bool CanStep(Vector2I from, Vector2I to) => allowsStep?.Invoke(from, to) ?? true;

    private SearchScratch RentScratch() => Interlocked.Exchange(ref _scratch, null) ?? new();

    private void ReturnScratch(SearchScratch scratch)
    {
        // Don't retain an unusually large unbounded return-home search for the life of the world.
        if (scratch.RouteSteps.Capacity <= 8192)
            Interlocked.CompareExchange(ref _scratch, scratch, null);
    }

    private sealed class SearchScratch
    {
        internal readonly List<RouteStep> RouteSteps = [];
        internal readonly Dictionary<Vector2I, double> Cheapest = [];
        internal readonly List<RoamStep> RoamSteps = [];
        internal readonly HashSet<Vector2I> Visited = [];
        internal readonly HashSet<Vector2I> Recent = [];
        internal readonly List<int> RoamChoices = [];
    }

    private readonly record struct RouteStep(Vector2I Tile, int Depth, double Cost, int Parent);
    private readonly record struct RoamStep(Vector2I Tile, int Depth, Vector2 Heading, int Revisits,
        int Parent, bool Preferred, double Rank);
}
