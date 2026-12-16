#if DEBUG
using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Kinfield.AI.Utility;
using Kinfield.Simulation;
using static Kinfield.People.Gene;
using Kind = Kinfield.People.HumanActionKind;
using Rule = Kinfield.People.HumanTraits.Requirement;

namespace Kinfield.People;

// Experimental only: no new trait bits, save fields or changes to live agents.
internal enum Candidate { Resilient, Clumsy, Strategic, Distracted, Cautious, Reckless, Independent, Dependable }

public sealed partial class GeneticsChecks
{
    private static readonly (Candidate Name, Rule First, Rule Second)[] Candidates =
    [
        (Candidate.Resilient, new(Vitality, 70, true), new(Discipline, 60, true)),
        (Candidate.Clumsy, new(Agility, 30, false), new(Perception, 45, false)),
        (Candidate.Strategic, new(Intelligence, 70, true), new(Memory, 65, true)),
        (Candidate.Distracted, new(Curiosity, 70, true), new(Discipline, 35, false)),
        (Candidate.Cautious, new(Perception, 65, true), new(Courage, 40, false)),
        (Candidate.Reckless, new(Courage, 70, true), new(Perception, 35, false)),
        (Candidate.Independent, new(Intelligence, 65, true), new(Sociability, 35, false)),
        (Candidate.Dependable, new(Discipline, 70, true), new(Empathy, 60, true)),
    ];

    private static void CheckCandidates()
    {
        const int samples = 100_000;
        var catalog = HumanTraits.Catalog;
        var hits = new int[Candidates.Length];
        var overlap = new int[Candidates.Length, catalog.Count];
        for (int seed = 0; seed < samples; seed++)
        {
            var genes = HumanAttributes.Generate(seed);
            var traits = HumanTraits.Express(genes);
            foreach (var (name, first, second) in Candidates)
            {
                if (!first.Met(genes) || !second.Met(genes)) continue;
                hits[(int)name]++;
                foreach (var entry in catalog)
                    if (traits.Has(entry.Trait)) overlap[(int)name, entry.Index]++;
            }
        }
        foreach (var (name, first, second) in Candidates)
        {
            int i = (int)name;
            Require(hits[i] > 0 && hits[i] < samples, $"Candidate frequency: {name}");
            foreach (var (rule, other) in new[] { (first, second), (second, first) })
                for (int offset = -1; offset <= 1; offset++)
                {
                    var genes = Genome((rule.Gene, rule.Threshold + offset), (other.Gene, other.Threshold));
                    Require((first.Met(genes) && second.Met(genes)) == (rule.Minimum ? offset >= 0 : offset <= 0),
                        $"Candidate boundary: {name} / {rule}");
                }

            int Joint(HumanTraits.Definition entry) => overlap[i, entry.Index];
            foreach (var entry in catalog)
            {
                if (entry.Opposite != HumanTrait.None)
                    Require(Joint(entry) + Joint(catalog.Single(t => t.Trait == entry.Opposite)) <= hits[i],
                        $"Opposite overlap: {name} / {entry.Name}");
                // Check logical exclusion and implication as well as observed frequencies.
                var rules = new[] { first, second };
                bool excludes = entry.Requirements.Any(r => rules.Any(c => c.Gene == r.Gene
                    && c.Minimum != r.Minimum && (c.Minimum ? c.Threshold > r.Threshold : c.Threshold < r.Threshold)));
                bool implies = entry.Requirements.All(r => rules.Any(c => c.Gene == r.Gene
                    && c.Minimum == r.Minimum && (c.Minimum ? c.Threshold >= r.Threshold : c.Threshold <= r.Threshold)));
                if (excludes) Require(Joint(entry) == 0, $"Incompatible: {name} / {entry.Name}");
                if (implies) Require(Joint(entry) == hits[i], $"Missing overlap: {name} / {entry.Name}");
            }
            var profile = Genome((first.Gene, first.Threshold), (second.Gene, second.Threshold));
            string Probe(bool enabled)
            {
                var agent = new HumanAgent(new(_ => true), default, 1, attributes: profile);
                return agent.ProbeCandidate(name, enabled && first.Met(profile) && second.Met(profile));
            }
            string baseline = Probe(false), trial = Probe(true);
            Require(baseline != trial, $"No behavioral contrast: {name}");
            var top = catalog.OrderByDescending(Joint).FirstOrDefault();
            GD.Print($"{name}: {hits[i]}/{samples}; highest overlap {top?.Name ?? "none"} {(top == null ? 0 : Joint(top))}/{hits[i]}; {baseline} -> {trial}");
        }
    }
}

internal sealed partial class HumanAgent
{
    // Paired decision fixtures. Keep the chromosome, expressed traits and scene
    // fixed; toggle only the proposed intervention. Not a survival experiment.
    internal string ProbeCandidate(Candidate candidate, bool enabled)
    {
        string Choose(Plan a, Plan b) => UtilitySelector.SelectBest(new[] { a, b },
            p => Math.Clamp(p.Score, 0, 1), a, Compare).Kind.ToString();
        switch (candidate)
        {
            case Candidate.Resilient:
                Needs.Fatigue = 0.65;
                var rest = new Plan(Kind.Rest, default, Needs.Fatigue);
                var task = new Plan(Kind.GatherWood, default, 0.75 * Attributes.Preference(Kind.GatherWood));
                return Needs.Fatigue < (enabled ? 0.70 : RestAt) ? Choose(rest, task) : rest.Kind.ToString();
            case Candidate.Clumsy:
                var craft = new ActionState(new(Kind.CraftAxe, default, 1, 1), Motion.Position);
                Inventory.Wood = 2;
                Inventory.Stone = 3;
                BeginWork(craft);
                if (enabled) craft.WorkRate *= 0.8;
                int ticks = 0;
                HumanActionStatus? result;
                do { ticks++; result = TickAction(craft, 1.0 / 30); } while (result == null && ticks < 100);
                if (result != HumanActionStatus.Success) throw new InvalidOperationException("Craft probe failed");
                return $"{ticks} crafting ticks";
            case Candidate.Strategic:
                Needs.Hunger = 0.35;
                double projected = Needs.Hunger + Needs.HungerGain(enabled ? 10 : 0, _world.Food);
                var food = new Plan(Kind.Gather, default, projected >= GatherAt ? 0.85 * projected : 0);
                return Choose(food, new(Kind.Roam, default, 0.25));
            case Candidate.Distracted:
                var optional = new ActionState(new(Kind.GatherWood, default, 0.4), Motion.Position) { Elapsed = 5 };
                var alternative = new Plan(Kind.Roam, default, 0.46);
                return ShouldInterrupt(optional) || (enabled && optional.Elapsed > 4 && alternative.Score > optional.Plan.Score)
                    ? alternative.Kind.ToString() : optional.Plan.Kind.ToString();
            case Candidate.Cautious:
            case Candidate.Reckless:
                var danger = HumanMotion.Anchor(new(9, 0));
                Memory.ObserveThreat(1, danger);
                Memory.UpdateActiveThreats(_avoidance);
                Motion.Avoid(_avoidance);
                var search = Motion.Search();
                if (enabled)
                {
                    double radius = candidate == Candidate.Cautious ? 6 : 2;
                    var nav = new GroundAnimalNavigation(tile => _world.Walkable(tile) &&
                        _avoidance.All(p => p.DistanceTo(HumanMotion.Anchor(tile)) > radius), _ => true);
                    search = new HumanReachability(Motion.Tile, nav);
                }
                var path = search.RouteTo(new(18, 0), 32);
                return $"closest approach {path.Min(t => danger.DistanceTo(HumanMotion.Anchor(t))):F2} tiles";
            case Candidate.Independent:
                Needs.Hunger = 0.5;
                return Choose(new(Kind.StockpileWithdraw, default, 0.5),
                    new(Kind.Gather, default, 0.85 * Needs.Hunger * (enabled ? 1.3 : 1)));
            case Candidate.Dependable:
                var unfinished = new Plan(Kind.BuildStructure, default, 0.5 * Attributes.Preference(Kind.BuildStructure));
                if (enabled) unfinished.Score *= 1.25;
                return Choose(unfinished, new(Kind.Gather, default, 0.56 * Attributes.Preference(Kind.Gather)));
            default:
                throw new ArgumentOutOfRangeException(nameof(candidate));
        }
    }
}
#endif
