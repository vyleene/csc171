#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;

namespace Kinfield.People;

// Overrides belong to one benchmark world, never to a child's saved inheritance.
internal sealed record InheritanceTrial(double? Rate = null, int MaxStep = HumanGenetics.MaxStep,
    int Eta = HumanGenetics.SbxEta, bool Uniform = false)
{
    internal int AdjustStep(int seed, double draw, int step, ref Random extra)
    {
        if (Rate is not double rate) return step;
        if (draw >= rate) return 0;
        // Extra hits must not advance the anchor or budget-repair stream.
        return step != 0 ? step : HumanGenetics.DrawStep(extra ??= new Random(seed ^ 0x4D555441), MaxStep);
    }
}

internal sealed partial class HumanFamilies
{
    [NonSerialized] internal InheritanceTrial InheritanceTrial;
    [NonSerialized] private SelectionTrial _selectionTrial;
    internal SelectionTrial Trial => _selectionTrial ??= new();

    internal sealed class SelectionTrial
    {
        internal double WinChance = FitterPairWinChance;
        internal bool ThreeWay;
        internal Func<HumanAgent, double> Fitness;
        internal Action<HumanAgent, HumanAgent, HumanAgent, HumanAgent, double> ObserveContest;
        internal int SinglePairs, Ties, Contests, FitterWins;
        internal int FirstRank, SecondRank, ThirdRank, ThreeWayTies;
    }

    private Pair SelectTrialPair(List<Pair> candidates, SelectionTrial trial)
    {
        if (candidates.Count == 1)
        {
            trial.SinglePairs++;
            return candidates[0];
        }
        var (first, second) = DrawContestants(candidates.Count);
        var a = candidates[first];
        var b = candidates[second];
        double Score(Pair pair) => trial.Fitness == null ? pair.Fitness :
            HumanGenetics.PairFitness(trial.Fitness(pair.Mother), trial.Fitness(pair.Partner));

        if (trial.ThreeWay && candidates.Count >= 3)
        {
            int third = _selection.Next(candidates.Count - 2);
            if (third >= Math.Min(first, second)) third++;
            if (third >= Math.Max(first, second)) third++;
            // Stable sorting preserves randomized draw order on ties.
            var ranked = new[] { a, b, candidates[third] }.Select(p => (Pair: p, Value: Score(p)))
                .OrderByDescending(x => x.Value).ToArray();
            if (ranked[0].Value == ranked[1].Value || ranked[1].Value == ranked[2].Value)
                trial.ThreeWayTies++;
            double p = trial.WinChance, roll = _selection.NextDouble();
            int winner = roll < p ? 0 : roll < p + (1 - p) * p ? 1 : 2;
            if (winner == 0) trial.FirstRank++;
            else if (winner == 1) trial.SecondRank++;
            else trial.ThirdRank++;
            return ranked[winner].Pair;
        }

        int rank = Score(a).CompareTo(Score(b));
        double draw = _selection.NextDouble();
        bool firstWon = FirstWins(rank, trial.WinChance, draw);
        trial.ObserveContest?.Invoke(a.Mother, a.Partner, b.Mother, b.Partner, draw);
        if (rank == 0) trial.Ties++;
        else
        {
            trial.Contests++;
            if (firstWon == (rank > 0)) trial.FitterWins++;
        }
        return firstWon ? a : b;
    }
}
#endif
