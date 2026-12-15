using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Kinfield.People;

// Cumulative rules for replaying earlier population experiments.
internal enum FamilyPolicy { Control, Visits, Kinship, Exchange, Meetings, Routes }

// Population-side family checks. The environment supplies settled members and
// unobstructed sites; newborns become ordinary agents on the following tick.
internal sealed partial class HumanFamilies(int seed, FamilyPolicy policy = FamilyPolicy.Exchange,
    GeneticMode genetics = GeneticMode.NonGA)
{
    internal GeneticMode Mode => genetics;
    internal bool UsesLegacyGenetics => Mode is GeneticMode.LegacyGA or GeneticMode.LinearGA;
    private const int SelectionSalt = 0x50414952;
    internal int SelectionSeed => seed ^ SelectionSalt;
    private readonly Random _selection = new(seed ^ SelectionSalt);
    internal FamilyPolicy Policy => policy;
    internal bool ExchangeEnabled => policy == FamilyPolicy.Exchange || CoordinateVisits;
    internal bool CoordinateVisits => policy is FamilyPolicy.Meetings or FamilyPolicy.Routes;
    private const double FamilyRadiusSquared = 16;
    internal const int MaxBirthSize = 3;
    private readonly Random _random = new(seed);
    private readonly Dictionary<HumanAgent, Pedigree> _pedigrees = [];
    private double _nextCheck;

    internal void Advance(HumanEnvironment world, double now)
    {
        if (now < _nextCheck)
            return;
        _nextCheck = now + 3;
        var groups = world.Humans.Where(human => human.Death == HumanDeath.None && human.Village != null)
            .GroupBy(human => human.Village).ToArray();
        if (groups.Length == 0)
        {
            world.RecordFamilyCheck?.Invoke(this, null, [], now);
            world.RecordOpportunity?.Invoke(new(null, [], now, 0, false));
        }
        foreach (var group in groups)
        {
            var village = group.Key;
            var members = group.ToArray();
            AssignHomes(village, members);
            var pair = PlanFamilies(world, members, village, now);
            world.RecordFamilyCheck?.Invoke(this, village, members, now);
            if (pair is { } selected)
                GiveBirth(world, selected, members.Length, village, now);
        }
    }

    private static void AssignHomes(HumanVillage village, HumanAgent[] members)
    {
        var available = village.Homes.Where(home => home.Complete).ToDictionary(home => home, home => home.Beds);
        List<HumanAgent> unassigned = [];
        foreach (var member in members)
        {
            var familyHome = village.Homes.Find(home => available.GetValueOrDefault(home) > 0 && home.Family is { } family
                && (family.First == member || family.Second == member
                    || (member.Life.Stage == HumanStage.Child && member.Parents.Contains(family.First)
                        && member.Parents.Contains(family.Second))));
            if (familyHome == null)
                unassigned.Add(member);
            else
                Assign(member, familyHome);
        }
        // Preserve existing assignments before giving spare beds to newcomers.
        foreach (var member in unassigned)
        {
            if (member.Home is { } home && available.GetValueOrDefault(home) > 0)
                Assign(member, home);
            else
                member.Home = null;
        }
        foreach (var member in unassigned)
        {
            if (member.Home != null)
                continue;
            var home = village.Homes.Where(home => available.GetValueOrDefault(home) > 0).MinBy(home => Distance(member, home));
            if (home != null)
                Assign(member, home);
        }

        void Assign(HumanAgent member, HumanVillage.Shelter home)
        {
            member.Home = home;
            available[home]--;
        }
    }

    // One less three-second check per hundred residents, down to one check.
    internal static int BirthCooldown(int residents) => 12 - 3 * Math.Min(3, residents / 100);

    // Furthest restriction passed by any pair in this village check.
    internal enum PairStage { None, Ready, Ancestry, Bond, Proximity, Dependents, Home, Tiles }

    private sealed class ReadyAdult
    {
        internal HumanAgent Person { get; }
        private readonly HumanAgent _child;
        private readonly bool _atLimit;
        private double? _fitness;
        internal double Fitness => _fitness ??= HumanGenetics.Fitness(Person.Needs);
        private double _bestCost = double.PositiveInfinity;
        private bool _available;
        private HumanAgent _partner;

        internal ReadyAdult(HumanAgent person, Dictionary<HumanAgent, HumanAgent> dependents)
        {
            Person = person;
            _atLimit = dependents.TryGetValue(person, out _child) && _child == null;
        }

        // A shared child counts once, two distinct children reach the limit.
        internal bool HasCapacityWith(ReadyAdult other) => !_atLimit && !other._atLimit
            && (_child == null || other._child == null || _child == other._child);

        internal void Consider(HumanAgent other, double cost, bool available)
        {
            // Prefer a viable visit, then use the old bond-adjusted distance.
            if (_available && !available) return;
            if (_available == available && cost >= _bestCost) return;
            _available = available;
            _bestCost = cost;
            _partner = other;
        }

        internal void PlanVisit(HumanVillage village)
        {
            if (_partner != null)
                Person.FamilyHome = VisitHome(Person, _partner, village);
        }
    }

    private readonly record struct Pair(HumanAgent Mother, HumanAgent Partner,
        HumanVillage.Shelter Home, List<Vector2I> Tiles, double Fitness = 0, int Choices = 1, double Probability = 1);

    // Visit planning needs the nearest compatible partner even during cooldown.
    // One ordered pass supplies both directions and the birth candidate set.
    private Pair? PlanFamilies(HumanEnvironment world, HumanAgent[] members, HumanVillage village, double now)
    {
        int beds = village.Beds;
        // Missing = no child, null = at least two. Only resident children count.
        Dictionary<HumanAgent, HumanAgent> dependents = [];
        foreach (var child in members)
        {
            if (child.Life.Stage != HumanStage.Child) continue;
            foreach (var parent in child.Parents)
                if (!dependents.TryAdd(parent, child)) dependents[parent] = null;
        }
        List<ReadyAdult> mothers = [], partners = [];
        foreach (var person in members)
        {
            person.FamilyHome = null;
            if (beds > 0 && Ready(person, members.Length, now))
                (person.Female ? mothers : partners).Add(new(person, dependents));
        }

        int cooldown = world.PriorDistrictRules ? 12 : BirthCooldown(members.Length);
        bool canBirth = beds > members.Length && now - village.LastBirth >= cooldown;
        var observation = world.RecordOpportunity == null ? null
            : new FamilyObservation(village, members, now, cooldown, world.DetailedChecks);
        var stage = PairStage.None;
        BirthSites sites = null;
        List<(Pair Pair, double Weight)> candidates = [];
        double total = 0;
        foreach (var mother in mothers)
        foreach (var partner in partners)
        {
            var a = mother.Person;
            var b = partner.Person;
            if (stage < PairStage.Ready) stage = PairStage.Ready;
            bool related = !Compatible(a, b);
            observation?.Pair(a, b, related, mother.HasCapacityWith(partner), canBirth);
            if (related) continue;
            bool bonded = Bonded(a, b);
            double distance = a.Motion.Position.DistanceSquaredTo(b.Motion.Position);
            double cost = distance * (bonded ? 0.5 : 1);
            bool capacity = mother.HasCapacityWith(partner);
            bool available = world.PriorBirthRules || world.LegacyHousing || capacity;
            mother.Consider(b, cost, available);
            partner.Consider(a, cost, available);

            if (!canBirth || (Mode == GeneticMode.NonGA && candidates.Count > 0 && world.RecordSelection == null))
                continue;
            if (stage < PairStage.Ancestry) stage = PairStage.Ancestry;
            if (!bonded) continue;
            if (stage < PairStage.Bond) stage = PairStage.Bond;
            if (distance > FamilyRadiusSquared) continue;
            if (stage < PairStage.Proximity) stage = PairStage.Proximity;
            if (!capacity) continue;

            sites ??= new(world, village);
            var reached = sites.Evaluate(a, b, out var home, out var tiles);
            if (reached > stage) stage = reached;
            if (reached != PairStage.Tiles)
            {
                observation?.RejectSite(reached, sites.Blocked);
                continue;
            }

            double fitness = UsesLegacyGenetics
                ? HumanGenetics.LegacyPairFitness(a.Needs, b.Needs)
                : HumanGenetics.PairFitness(mother.Fitness, partner.Fitness);
            double weight = Mode switch
            {
                GeneticMode.GA or GeneticMode.LinearGA => fitness,
                GeneticMode.LegacyGA => HumanGenetics.LegacyWeight(fitness),
                GeneticMode.NonGA or GeneticMode.Inheritance or GeneticMode.RandomSelection => 1,
                _ => throw new InvalidOperationException("Unknown selection mode."),
            };
            observation?.Candidate(a, b, home, tiles, fitness, weight);
            total += weight;
            candidates.Add((new(a, b, home, tiles, fitness), weight));
        }
        foreach (var adult in mothers) adult.PlanVisit(village);
        foreach (var adult in partners) adult.PlanVisit(village);
        if (canBirth) world.RecordSelection?.Invoke(stage, candidates.Count);
        double? draw = candidates.Count > 1 && Mode != GeneticMode.NonGA ? _selection.NextDouble() : null;
        Pair? chosen = draw.HasValue ? SelectPair(candidates, total, draw.Value)
            : candidates.Count > 0 ? candidates[0].Pair : null;
        if (observation != null)
        {
            observation.Finish(total, draw, chosen?.Mother, chosen?.Partner, chosen?.Probability);
            world.RecordOpportunity(observation);
        }
        return chosen;
    }

    // Fitness-proportionate draw. Preserve the original summation and RNG order.
    private static Pair SelectPair(List<(Pair Pair, double Weight)> candidates, double total, double draw)
    {
        double roll = draw * total;
        double upper = 0;
        foreach (var (pair, weight) in candidates)
        {
            upper += weight;
            if (roll < upper)
                return pair with { Choices = candidates.Count, Probability = weight / total };
        }
        throw new InvalidOperationException("Parent draw outside candidate weights.");
    }

    // Scoped to one village check. A birth or a move can invalidate every entry.
    private sealed class BirthSites
    {
        private readonly HumanEnvironment _world;
        private readonly HumanVillage _village;
        private readonly bool _strict;
        private readonly List<Vector2I>[] _shared;
        private List<Vector2I>[] _tiles;
        private HumanAgent _mother;
        private readonly List<int> _nearby = [];
        internal BirthSites(HumanEnvironment world, HumanVillage village)
        {
            _world = world;
            _village = village;
            _strict = world.PriorBirthRules || world.LegacyHousing;
            _shared = new List<Vector2I>[village.Homes.Count];
        }

        internal bool Blocked { get; private set; }

        internal PairStage Evaluate(HumanAgent mother, HumanAgent partner,
            out HumanVillage.Shelter home, out List<Vector2I> tiles)
        {
            Blocked = false;
            home = null;
            tiles = null;
            // Mothers are visited in order. Reuse the nearby shelters for all
            // partners, but keep searches that include personal hazards private.
            if (_mother != mother)
            {
                _mother = mother;
                _tiles = mother.Motion.HasAvoidance ? new List<Vector2I>[_shared.Length] : _shared;
                _nearby.Clear();
                for (int i = 0; i < _shared.Length; i++)
                {
                    var site = _village.Homes[i];
                    if (site.Complete && Distance(mother, site) <= FamilyRadiusSquared) _nearby.Add(i);
                }
            }
            int best = -1;
            bool nearby = false;
            foreach (int index in _nearby)
            {
                var site = _village.Homes[index];
                if (Distance(partner, site) > FamilyRadiusSquared) continue;
                nearby = true;
                if (!_strict && _tiles[index] is { Count: 0 }) continue;
                int priority = HomePriority(site, mother, partner, _village);
                if (priority <= best) continue;
                // Old worlds chose a shelter before testing tiles. New worlds
                // can fall back to another nearby shelter if this one is blocked.
                var available = OpenTiles(index);
                if (!_strict && available.Count == 0) continue;
                if (!_world.MeetingAllowed("mother", mother, site.Access)
                    || !_world.MeetingAllowed("partner", partner, site.Access))
                {
                    Blocked = true;
                    continue;
                }
                home = site;
                tiles = available;
                best = priority;
                if (best == 2) break;
            }
            if (home == null) return nearby ? PairStage.Home : PairStage.Dependents;
            return _strict && tiles.Count < MaxBirthSize ? PairStage.Home : PairStage.Tiles;
        }

        private List<Vector2I> OpenTiles(int index)
        {
            if (_tiles[index] is { } cached) return cached;
            List<Vector2I> tiles = new(MaxBirthSize);
            var search = _mother.Motion.SearchFrom(_village.Homes[index].Access);
            foreach (var tile in search.Within(2)[1..])
            {
                if (_world.HasTraffic(tile) || !_world.BirthSiteOpen(tile)) continue;
                tiles.Add(tile);
                if (tiles.Count == MaxBirthSize) break;
            }
            return _tiles[index] = tiles;
        }
    }

    // One immutable selection shared by all siblings, including fresh-roll children.
    internal sealed record BirthSelection(int FirstChild, int Size, int Pairs, double Probability);

    private void GiveBirth(HumanEnvironment world, Pair pair, int members, HumanVillage group, double now)
    {
        var (mother, partner, home, birthTiles, fitness, choices, probability) = pair;
        int spare = group.Beds - members;
        if (!home.Complete || spare <= 0)
            return;
        int count = DrawLitter(world.Study?.Litter ?? _random, world.LegacyHousing ? MaxBirthSize : Math.Min(spare, birthTiles.Count));
        var selection = world.Study == null ? null
            : new BirthSelection(world.Humans.Count, count, choices, probability);
        world.RecordBirth?.Invoke(mother, partner, choices, probability, count);
        var mutation = UsesLegacyGenetics ? HumanGenetics.Legacy :
            world.PriorBirthRules ? HumanGenetics.Version3 : HumanGenetics.Current;
        HumanAgent[] parents = [mother, partner];
        for (int index = 0; index < count; index++)
        {
            int profileSeed = world.CharacteristicSeeds.NextBirth();
            HumanAttributes? attributes = null;
            HumanTrait? traits = null;
            HumanGenetics.Inheritance record = null;
            if (Mode is GeneticMode.Inheritance or GeneticMode.GA || UsesLegacyGenetics)
            {
                record = new(fitness, probability, choices);
                attributes = HumanGenetics.InheritAttributes(profileSeed, mother.Attributes, partner.Attributes,
                    record, mutation);
                traits = HumanGenetics.InheritTraits(profileSeed, attributes.Value, mother.Traits, partner.Traits,
                    record, mutation);
            }
            int decisionSeed = (world.Study?.Decisions ?? _random).Next();
            bool female = (world.Study?.Sex ?? _random).Next(2) == 0;
            _ = new HumanAgent(world, birthTiles[index], decisionSeed, 0, female, parents,
                attributes: attributes, traits: traits, characteristicSeed: profileSeed) { Village = group, Inheritance = record, Selection = selection };
        }
        if (HomePriority(home, mother, partner, group) == 1
            && !group.Homes.Any(other => HomePriority(other, mother, partner, group) == 2))
            home.Family = (mother, partner);
        mother.LastBirth = partner.LastBirth = group.LastBirth = now;
    }

    internal static int DrawLitter(Random random, int spareBeds)
    {
        if (spareBeds <= 0)
            return 0;
        int roll = random.Next(spareBeds switch { 1 => 50, 2 => 90, _ => 100 });
        return roll < 50 ? 1 : roll < 90 ? 2 : MaxBirthSize;
    }

    private static Vector2I? VisitHome(HumanAgent member, HumanAgent partner, HumanVillage group)
    {
        Vector2I? best = null;
        int priority = -1;
        double cost = double.PositiveInfinity;
        foreach (var home in group.Homes)
        {
            if (!home.Complete) continue;
            int rank = HomePriority(home, member, partner, group);
            if (rank < priority) continue;
            double distance = Distance(member, home) + Distance(partner, home);
            if (rank == priority && distance >= cost) continue;
            best = home.Access;
            priority = rank;
            cost = distance;
        }
        return best;
    }

    internal static bool Ready(HumanAgent human, int members, double now) =>
        MeetsNeeds(human, members) && now - human.LastBirth >= (members <= 4 ? 45 : 85);

    internal static bool MeetsNeeds(HumanAgent human, int members) =>
        human.Life.Stage == HumanStage.Adult && !human.HasThreat && human.Needs.Health >= 0.75
        && human.Needs.Hunger < (members <= 4 ? 0.68 : 0.60) && human.Needs.Fatigue < 0.60;

    private static bool Bonded(HumanAgent first, HumanAgent second) =>
        first.GreetingsWith(second) >= 2 || second.GreetingsWith(first) >= 2;

    internal bool CanStartFamily(HumanAgent first, HumanAgent second) =>
        first.Life.SeekingFamily && second.Life.SeekingFamily && first.ChildhoodFriend(second)
        && double.IsNegativeInfinity(first.LastBirth) && double.IsNegativeInfinity(second.LastBirth)
        && Compatible(first, second);

    internal bool Compatible(HumanAgent first, HumanAgent second)
    {
        if (first.Female == second.Female)
            return false;
        var a = Lineage(first);
        var b = Lineage(second);
        if (policy == FamilyPolicy.Kinship || ExchangeEnabled)
        {
            // No direct relatives at any depth. Sharing a parent or grandparent
            // on both sides also covers half siblings, aunts/uncles and first cousins.
            return !a.All.Contains(second) && !b.All.Contains(first) && !a.Close.Overlaps(b.Close);
        }
        return HistoricalCompatibility(first, second, a, b);
    }

    // Only the pre-kinship replay configurations retain the original hash exception.
    private bool HistoricalCompatibility(HumanAgent first, HumanAgent second, Pedigree a, Pedigree b)
    {
        if (!a.All.Overlaps(b.All)) return true;
        using Godot.Collections.Array key = [seed, first.Female ? first.Id : second.Id, first.Female ? second.Id : first.Id];
        return unchecked((uint)GD.Hash(key)) % 100 < 10;
    }

    private sealed record Pedigree(HashSet<HumanAgent> All, HashSet<HumanAgent> Close);

    // Parent links are fixed at birth. Keep the cache scoped to one simulation.
    private Pedigree Lineage(HumanAgent human)
    {
        if (_pedigrees.TryGetValue(human, out var known))
            return known;
        HashSet<HumanAgent> ancestors = [];
        Stack<HumanAgent> pending = new();
        pending.Push(human);
        while (pending.TryPop(out var member))
            if (ancestors.Add(member))
                foreach (var parent in member.Parents)
                    pending.Push(parent);
        HashSet<HumanAgent> close = [];
        foreach (var parent in human.Parents)
        {
            close.Add(parent);
            close.UnionWith(parent.Parents);
        }
        return _pedigrees[human] = new(ancestors, close);
    }

    private static double Distance(HumanAgent human, HumanVillage.Shelter home) =>
        human.Motion.Position.DistanceSquaredTo(HumanMotion.Anchor(home.Access));

    private static int HomePriority(HumanVillage.Shelter home, HumanAgent first, HumanAgent second, HumanVillage group)
    {
        if (home.Family is not { } family)
            return 1;
        if ((family.First == first && family.Second == second) || (family.First == second && family.Second == first))
            return 2;
        return (family.First.Death == HumanDeath.None && family.First.Village == group)
            || (family.Second.Death == HumanDeath.None && family.Second.Village == group) ? 0 : 1;
    }
}
