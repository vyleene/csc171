using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Kinfield.People;

// Cumulative rules for replaying earlier population experiments.
internal enum FamilyPolicy { Control, Visits, Kinship, Exchange, Meetings, Routes }

// Population-side family checks. The environment supplies settled members and
// unobstructed sites; newborns become ordinary agents on the following tick.
internal sealed class HumanFamilies(int seed, FamilyPolicy policy = FamilyPolicy.Exchange,
    GeneticMode genetics = GeneticMode.NonGA)
{
    internal GeneticMode Mode => genetics;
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
            world.RecordFamilyCheck?.Invoke(this, null, [], now);
        foreach (var group in groups)
        {
            var village = group.Key;
            var members = group.ToArray();
            AssignHomes(village, members);
            foreach (var member in members)
                member.FamilyHome = VisitHome(member, members, village, now);
            world.RecordFamilyCheck?.Invoke(this, village, members, now);
            if (!HasRoom(village, members.Length) || !VillageCooldownPassed(village, now))
                continue;
            if (SelectPair(world, members, village, now) is { } pair)
                GiveBirth(world, pair, members.Length, village, now);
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

    internal static bool HasRoom(HumanVillage village, int members) => village.Beds > members;
    internal static bool VillageCooldownPassed(HumanVillage village, double now) => now - village.LastBirth >= 12;

    // Last restriction passed by a ready female/male pair. Only GiveBirth commits a litter.
    internal enum PairStage { Ready, Ancestry, Bond, Proximity, Dependents, Home, Tiles }

    internal PairStage EvaluatePair(HumanEnvironment world, HumanAgent mother, HumanAgent partner,
        HumanAgent[] members, HumanVillage group, out HumanVillage.Shelter home, out List<Vector2I> birthTiles)
    {
        home = null;
        birthTiles = null;
        if (!Compatible(mother, partner))
            return PairStage.Ready;
        if (!Bonded(mother, partner))
            return PairStage.Ancestry;
        if (mother.Motion.Position.DistanceSquaredTo(partner.Motion.Position) > FamilyRadiusSquared)
            return PairStage.Bond;
        int dependents = members.Count(child => child.Life.Stage == HumanStage.Child
            && (child.Parents.Contains(mother) || child.Parents.Contains(partner)));
        if (dependents >= 2)
            return PairStage.Proximity;
        home = group.Homes.Where(site => site.Complete && Distance(mother, site) <= FamilyRadiusSquared
            && Distance(partner, site) <= FamilyRadiusSquared)
            .OrderByDescending(site => HomePriority(site, mother, partner, group)).FirstOrDefault();
        if (home == null)
            return PairStage.Dependents;

        var search = mother.Motion.SearchFrom(home.Access);
        birthTiles = [];
        foreach (var tile in search.Within(2)[1..])
            if (!world.HasTraffic(tile) && world.BirthSiteOpen(tile))
                birthTiles.Add(tile);
        return birthTiles.Count < MaxBirthSize ? PairStage.Home : PairStage.Tiles;
    }

    private readonly record struct Pair(HumanAgent Mother, HumanAgent Partner,
        HumanVillage.Shelter Home, List<Vector2I> Tiles, int Choices = 1, double Probability = 1);

    private Pair? SelectPair(HumanEnvironment world, HumanAgent[] members, HumanVillage group, double now)
    {
        List<(Pair Pair, double Upper)> candidates = [];
        double total = 0;
        foreach (var mother in members.Where(member => member.Female && Ready(member, members.Length, now)))
        foreach (var partner in members)
        {
            if (partner.Female || !Ready(partner, members.Length, now)
                || EvaluatePair(world, mother, partner, members, group, out var home, out var birthTiles) != PairStage.Tiles)
                continue;

            Pair pair = new(mother, partner, home, birthTiles);
            if (Mode == GeneticMode.NonGA)
                return pair;
            total += Mode switch
            {
                GeneticMode.GA => HumanGenetics.SelectionWeight(HumanGenetics.PairFitness(mother, partner)),
                GeneticMode.LinearGA => HumanGenetics.PairFitness(mother, partner),
                _ => 1,
            };
            candidates.Add((pair, total));
        }
        if (candidates.Count == 0)
            return null;
        if (candidates.Count == 1)
            return candidates[0].Pair;
        double roll = _selection.NextDouble() * total;
        double lower = 0;
        foreach (var candidate in candidates)
        {
            if (roll < candidate.Upper)
                return candidate.Pair with { Choices = candidates.Count, Probability = (candidate.Upper - lower) / total };
            lower = candidate.Upper;
        }
        throw new InvalidOperationException("Parent draw outside candidate weights.");
    }

    private void GiveBirth(HumanEnvironment world, Pair pair, int members, HumanVillage group, double now)
    {
        var (mother, partner, home, birthTiles, choices, probability) = pair;
        int spare = group.Beds - members;
        if (!home.Complete || spare <= 0)
            return;
        int count = DrawLitter(_random, world.LegacyHousing ? MaxBirthSize : spare);
        HumanAgent[] parents = [mother, partner];
        for (int index = 0; index < count; index++)
        {
            int profileSeed = world.CharacteristicSeeds.NextBirth();
            HumanAttributes? attributes = null;
            HumanTrait? traits = null;
            HumanGenetics.Inheritance record = null;
            if (Mode is GeneticMode.Inheritance or GeneticMode.LinearGA or GeneticMode.GA)
            {
                record = new(HumanGenetics.PairFitness(mother, partner), probability, choices);
                attributes = HumanGenetics.InheritAttributes(profileSeed, mother.Attributes, partner.Attributes, record);
                traits = HumanGenetics.InheritTraits(profileSeed, attributes.Value, mother.Traits, partner.Traits, record);
            }
            _ = new HumanAgent(world, birthTiles[index], _random.Next(), 0, _random.Next(2) == 0, parents,
                attributes: attributes, traits: traits, characteristicSeed: profileSeed) { Village = group, Inheritance = record };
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

    private Vector2I? VisitHome(HumanAgent member, HumanAgent[] members, HumanVillage group, double now)
    {
        if (!Ready(member, members.Length, now) || group.Beds == 0)
            return null;
        var partner = members.Where(other => Ready(other, members.Length, now) && Compatible(member, other))
            .MinBy(other => member.Motion.Position.DistanceSquaredTo(other.Motion.Position) * (Bonded(member, other) ? 0.5 : 1));
        if (partner == null)
            return null;
        return group.Homes.Where(home => home.Complete)
            .OrderByDescending(home => HomePriority(home, member, partner, group))
            .ThenBy(home => Distance(member, home) + Distance(partner, home)).FirstOrDefault()?.Access;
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
