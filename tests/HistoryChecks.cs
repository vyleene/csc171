#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;
using Kinfield.Chunks;

namespace Kinfield.People;

// Sample outside the simulation; ranking reads only the most recent completed window.
public sealed partial class HistoryChecks : RefCounted
{
    private const int Steps = 10;
    private const int Samples = (int)HumanLife.SecondsPerYear * 30 / Steps;
    private static readonly double Alpha = 1 - Math.Pow(0.5, 1.0 / Samples);
    private static readonly string[] Conditions = ["instant", "lifetime", "rolling", "ewma", "hybrid"];
    private static readonly string[] Efficiencies = ["current", "adult", "rolling", "ewma"];

    private static double Condition(HumanAgent h, double hunger) =>
        Math.Cbrt(h.Needs.Health * (1 - hunger) * (1 - h.Needs.Fatigue));

    private static double Scale(double rate) => 0.5 + 0.5 * rate / (4 + Math.Abs(rate));

    private sealed class History
    {
        private readonly double[] _condition = new double[Samples], _net = new double[Samples];
        private int _count, _adultSamples;
        private double _sum, _window, _last, _adultNet, _recentNet, _rate, _smooth, _hunger;

        internal double Sample(HumanAgent h, double value)
        {
            int slot = _count % Samples;
            double change = h.NetValue - _last;
            _last = h.NetValue;
            _window += value - _condition[slot];
            _condition[slot] = value;
            _sum += value;
            _recentNet += change - _net[slot];
            _net[slot] = change;
            _rate += Alpha * (change * Samples - _rate);
            _smooth = _count == 0 ? value : _smooth + Alpha * (value - _smooth);
            _hunger = _count == 0 ? h.Needs.Hunger : _hunger + Alpha * (h.Needs.Hunger - _hunger);
            _count++;
            if (h.Life.Stage == HumanStage.Adult)
            {
                _adultNet += change;
                _adultSamples++;
            }
            return change;
        }

        internal double Score(HumanAgent h, string condition, string efficiency)
        {
            double instant = Condition(h, h.Needs.Hunger);
            double c = _count == 0 ? instant : condition switch
            {
                "lifetime" => _sum / _count,
                "rolling" => _window / Math.Min(_count, Samples),
                "ewma" => _smooth,
                "hybrid" => 0.8 * _smooth + 0.2 * instant,
                "hunger" => Condition(h, _hunger),
                _ => instant
            };
            double e = efficiency switch
            {
                "adult" => Scale(_adultNet / (1 + (double)_adultSamples / Samples)),
                "rolling" => Scale(_recentNet),
                "ewma" => Scale(_rate),
                _ => HumanGenetics.Efficiency(h)
            };
            return 0.4 * Math.Clamp(h.Life.Age / (90 * HumanLife.SecondsPerYear), 0, 1) + 0.4 * e + 0.2 * c;
        }
    }

    public bool Measure(WorldChunks world, string seed, string condition, string efficiency)
    {
        if (!Conditions.Contains(condition) || !Efficiencies.Contains(efficiency)) return false;
        world.Generate(seed, new Vector2I(128, 128), 22);
        var humans = world.GetHumans();
        var env = humans.Environment;
        var history = new List<History>();
        History Get(HumanAgent h)
        {
            while (history.Count <= h.Id) history.Add(new History());
            return history[h.Id];
        }
        double Score(HumanAgent h) => Get(h).Score(h, condition, efficiency);
        if (condition != "instant" || efficiency != "current") env.Families.Trial.Fitness = Score;
        int contests = 0;
        string[] methods = ["lifetime", "rolling", "ewma", "hybrid", "hunger", "active"];
        var reversed = new int[methods.Length];
        var switched = new int[methods.Length];
        env.Families.Trial.ObserveContest = (a, b, c, d, draw) =>
        {
            int Rank(Func<HumanAgent, double> f) => HumanGenetics.PairFitness(f(a), f(b))
                .CompareTo(HumanGenetics.PairFitness(f(c), f(d)));
            bool First(int rank) => draw < (rank > 0 ? 0.6 : rank < 0 ? 0.4 : 0.5);
            int original = Rank(HumanGenetics.Fitness);
            contests++;
            for (int i = 0; i < methods.Length; i++)
            {
                int rank = methods[i] == "active" ? Rank(Score) :
                    Rank(h => Get(h).Score(h, methods[i], "current"));
                if (rank != original) reversed[i]++;
                if (First(rank) != First(original)) switched[i]++;
            }
        };
        GD.Print("Founders ", JsonSerializer.Serialize(env.Humans.Select(h =>
            HumanAttributes.Genes.Select(g => (int)h.Attributes[g]))));
        double sumCondition = 0, sumNet = 0, sumEfficiency = 0, sumHunger = 0;
        int late = 0;
        for (int tick = 1; tick <= 250 * Samples; tick++)
        {
            world.AdvanceSteps(1.0 / 30, Steps);
            foreach (var h in env.Living)
            {
                if (h.Death != HumanDeath.None) continue;
                double value = Condition(h, h.Needs.Hunger);
                double change = Get(h).Sample(h, value);
                if (tick <= 150 * Samples || h.Life.Stage != HumanStage.Adult) continue;
                late++;
                sumCondition += value;
                sumHunger += h.Needs.Hunger;
                sumNet += change;
                sumEfficiency += HumanGenetics.Efficiency(h);
            }
            if (tick % (25 * Samples) != 0) continue;
            var living = env.Humans.Where(h => h.Death == HumanDeath.None).ToArray();
            var cohorts = humans.FamilyGenerations().Select(g => new {
                size = g["total"].AsInt32(), diversity = g["diversity"].AsDouble()
            });
            GD.Print("History ", JsonSerializer.Serialize(new {
                seed, condition, efficiency, year = tick / Samples,
                alive = living.Length, births = env.Humans.Count - 22,
                fitness = living.Average(h => (double?)HumanGenetics.Fitness(h)),
                cohorts, contests, methods, reversed, switched, late,
                healthIndex = late == 0 ? (double?)null : sumCondition / late,
                hunger = late == 0 ? (double?)null : sumHunger / late,
                netPerYear = late == 0 ? (double?)null : sumNet * Samples / late,
                efficiencyIndex = late == 0 ? (double?)null : sumEfficiency / late
            }));
        }
        return true;
    }
}
#endif
