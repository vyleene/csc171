using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace Kinfield.People;

// Population-side family checks. The environment supplies settled members and
// unobstructed sites; newborns become ordinary agents on the following tick.
internal sealed class HumanFamilies(int seed)
{
    private const int SelectionSalt = 0x50414952;
    private const double FitterPairWinChance = 0.60;
#if DEBUG
    [NonSerialized] internal double? TestWinChance;
    [NonSerialized] internal int SinglePairs, Ties, Contests, FitterWins;
#endif

    private readonly SimulationRandom _selection = new(seed ^ SelectionSalt);

    private const double FamilyRadiusSquared = 16;
    internal const int MaxBirthSize = 3;
    private readonly SimulationRandom _random = new(seed);
    private readonly Dictionary<HumanAgent, Pedigree> _pedigrees = [];
    private bool[] _compatible = [];
    private double _nextCheck;

    internal void Advance(HumanEnvironment world, double now)
    {
        if (now < _nextCheck)
            return;
        _nextCheck = now + 3;
        var groups = world.Living.Where(human => human.Village != null)
            .GroupBy(human => human.Village).ToArray();

        foreach (var group in groups)
        {
            var village = group.Key;
            var members = group.ToArray();
            AssignHomes(village, members);
            var pair = PlanFamilies(world, members, village, now);

            if (pair is { } selected)
                GiveBirth(world, selected, members.Length, village, now);
        }
    }

    private static void AssignHomes(HumanVillage village, HumanAgent[] members)
    {
        Dictionary<HumanVillage.Shelter, int> available = new(village.Homes.Count);
        Dictionary<HumanAgent, List<HumanVillage.Shelter>> homesByParent = [];
        foreach (var home in village.Homes)
        {
            if (!home.Complete) continue;
            available.Add(home, home.Beds);
            if (home.Family is not { } family) continue;
            Index(family.First, home);
            Index(family.Second, home);
        }
        List<HumanAgent> unassigned = [];
        foreach (var member in members)
        {
            // Look up a child's family through one parent, then check both
            // parents. Lists retain home order even after remarriage or mergers.
            bool child = member.Life.Stage == HumanStage.Child;
            var key = child && member.Parents.Count > 0 ? member.Parents[0] : member;
            HumanVillage.Shelter familyHome = null;
            if (homesByParent.TryGetValue(key, out var homes))
                foreach (var home in homes)
                {
                    if (available[home] == 0) continue;
                    var family = home.Family.Value;
                    if (child && !(member.Parents.Contains(family.First) && member.Parents.Contains(family.Second)))
                        continue;
                    familyHome = home;
                    break;
                }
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

        void Index(HumanAgent parent, HumanVillage.Shelter home)
        {
            if (!homesByParent.TryGetValue(parent, out var homes))
                homesByParent.Add(parent, homes = []);
            homes.Add(home);
        }

        void Assign(HumanAgent member, HumanVillage.Shelter home)
        {
            member.Home = home;
            available[home]--;
        }
    }

    // One less three-second check per hundred residents, down to one check.
    internal static int BirthCooldown(int residents) => 12 - 3 * Math.Min(3, residents / 100);

    private sealed class ReadyAdult
    {
        internal HumanAgent Person { get; }
        private readonly HumanAgent _child;
        private readonly bool _atLimit;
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
        HumanVillage.Shelter Home, List<Vector2I> Tiles)
    {
        internal double Fitness => HumanGenetics.PairFitness(
            HumanGenetics.Fitness(Mother), HumanGenetics.Fitness(Partner));
    }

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

        int cooldown = BirthCooldown(members.Length);
        bool canBirth = beds > members.Length && now - village.LastBirth >= cooldown;

        BirthSites sites = null;
        List<Pair> candidates = [];
        // Resolve the mutable pedigree cache before splitting large family checks.
        // Keep pair selection, ties, birth sites and RNG on the simulation thread.
        int pairs = mothers.Count * partners.Count;
        bool parallel = pairs >= 4096 && System.Environment.ProcessorCount > 1;
        if (parallel)
        {
            if (_compatible.Length < pairs) Array.Resize(ref _compatible, pairs * 2);
            var left = mothers.ConvertAll(m => Lineage(m.Person));
            var right = partners.ConvertAll(p => Lineage(p.Person));
            Parallel.For(0, mothers.Count, i =>
            {
                for (int j = 0; j < partners.Count; j++)
                    _compatible[i * partners.Count + j] = Compatible(mothers[i].Person, partners[j].Person, left[i], right[j]);
            });
        }
        int pairIndex = 0;
        foreach (var mother in mothers)
        foreach (var partner in partners)
        {
            var a = mother.Person;
            var b = partner.Person;
            if (!(parallel ? _compatible[pairIndex++] : Compatible(a, b))) continue;

            bool bonded = Bonded(a, b);
            double distance = a.Motion.Position.DistanceSquaredTo(b.Motion.Position);
            double cost = distance * (bonded ? 0.5 : 1);
            bool capacity = mother.HasCapacityWith(partner);
            mother.Consider(b, cost, capacity);
            partner.Consider(a, cost, capacity);

            if (!canBirth || !bonded || distance > FamilyRadiusSquared || !capacity) continue;

            sites ??= new(world, village);
            if (!sites.TryFind(a, b, out var home, out var tiles)) continue;
            candidates.Add(new(a, b, home, tiles));
        }
        foreach (var adult in mothers) adult.PlanVisit(village);
        foreach (var adult in partners) adult.PlanVisit(village);
        return SelectPair(candidates);
    }

    private Pair? SelectPair(List<Pair> candidates)
    {
        if (candidates.Count == 0) return null;
        if (candidates.Count == 1)
        {
#if DEBUG
            SinglePairs++;
#endif
            return candidates[0];
        }

        // Draw uniformly without replacement by skipping the first index on the second draw.
        int first = _selection.Next(candidates.Count);
        int second = _selection.Next(candidates.Count - 1);
        if (second >= first) second++;

        // Only the two contestants need fitness scores. Rank matters, not the size of the gap.
        int rank = candidates[first].Fitness.CompareTo(candidates[second].Fitness);
        double chance = FitterPairWinChance;
#if DEBUG
        chance = TestWinChance ?? chance;
#endif
        double firstWinChance = rank switch
        {
            > 0 => chance,
            < 0 => 1 - chance,
            _ => 0.5,
        };
        bool firstWon = _selection.NextDouble() < firstWinChance;
#if DEBUG
        if (rank == 0) Ties++;
        else
        {
            Contests++;
            if (firstWon == (rank > 0)) FitterWins++;
        }
#endif
        return firstWon ? candidates[first] : candidates[second];
    }

    // Scoped to one village check. A birth or a move can invalidate every entry.
    private sealed class BirthSites
    {
        private readonly HumanEnvironment _world;
        private readonly HumanVillage _village;

        private readonly List<Vector2I>[] _shared;
        private List<Vector2I>[] _tiles;
        private HumanAgent _mother;
        private readonly List<int> _nearby = [];
        internal BirthSites(HumanEnvironment world, HumanVillage village)
        {
            _world = world;
            _village = village;

            _shared = new List<Vector2I>[village.Homes.Count];
        }

        internal bool TryFind(HumanAgent mother, HumanAgent partner,
            out HumanVillage.Shelter home, out List<Vector2I> tiles)
        {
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
            foreach (int index in _nearby)
            {
                var site = _village.Homes[index];
                if (Distance(partner, site) > FamilyRadiusSquared) continue;
                if (_tiles[index] is { Count: 0 }) continue;
                int priority = HomePriority(site, mother, partner, _village);
                if (priority <= best) continue;
                var available = OpenTiles(index);
                if (available.Count == 0) continue;
                home = site;

                tiles = available;
                best = priority;
                if (best == 2) break;
            }
            return home != null;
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

    private void GiveBirth(HumanEnvironment world, Pair pair, int members, HumanVillage group, double now)
    {
        var (mother, partner, home, birthTiles) = pair;
        int spare = group.Beds - members;
        if (!home.Complete || spare <= 0)
            return;
        int count = DrawLitter(_random, Math.Min(spare, birthTiles.Count));
        if (count == 0) return;
        mother.PairWith(partner);

        HumanAgent[] parents = [mother, partner];
        for (int index = 0; index < count; index++)
        {
            int profileSeed = world.CharacteristicSeeds.NextBirth();
            var record = new HumanGenetics.Inheritance();
            var attributes = HumanGenetics.InheritAttributes(profileSeed, mother.Attributes, partner.Attributes,
                record, world.UseSbx);
            int decisionSeed = _random.Next();
            bool female = _random.Next(2) == 0;
            _ = new HumanAgent(world, birthTiles[index], decisionSeed, 0, female, parents,
                attributes: attributes, characteristicSeed: profileSeed) { Village = group, Inheritance = record };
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
        return Compatible(first, second, Lineage(first), Lineage(second));
    }

    private static bool Compatible(HumanAgent first, HumanAgent second, Pedigree a, Pedigree b)
    {
        if (!first.CanPairWith(second)) return false;
        // Exclude direct relatives, siblings and first cousins.
        return !a.All.Contains(second) && !b.All.Contains(first) && !a.Close.Overlaps(b.Close);
    }

    // All includes the person, so this also covers direct ancestors and descendants.
    internal bool AreBloodRelatives(HumanAgent first, HumanAgent second) =>
        Lineage(first).All.Overlaps(Lineage(second).All);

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
        // A surviving parent can reuse the family home with a new partner.
        if ((family.First.Death != HumanDeath.None && (family.Second == first || family.Second == second))
            || (family.Second.Death != HumanDeath.None && (family.First == first || family.First == second)))
            return 1;
        return (family.First.Death == HumanDeath.None && family.First.Village == group)
            || (family.Second.Death == HumanDeath.None && family.Second.Village == group) ? 0 : 1;
    }
}
