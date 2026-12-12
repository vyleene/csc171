using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Kinfield.People;

// Population-side family checks. The environment supplies settled members and
// unobstructed sites; newborns become ordinary agents on the following tick.
internal sealed class HumanFamilies(int seed)
{
    private const double FamilyRadiusSquared = 16;
    private const int MaxBirthSize = 3;
    private readonly Random _random = new(seed);
    private double _nextCheck;

    internal void Advance(HumanEnvironment world, double now)
    {
        if (now < _nextCheck)
            return;
        _nextCheck = now + 3;
        foreach (var group in world.Humans.Where(human => human.Death == HumanDeath.None && human.Village != null)
            .GroupBy(human => human.Village).ToArray())
        {
            var village = group.Key;
            var members = group.ToArray();
            AssignHomes(village, members);
            foreach (var member in members)
                member.FamilyHome = VisitHome(member, members, village, now);
            if (village.Beds <= members.Length || now - village.LastBirth < 12)
                continue;
            foreach (var mother in members.Where(member => member.Female && Ready(member, members.Length, now)))
            {
                if (TryBirth(world, mother, members, village, now))
                    break;
            }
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

    private bool TryBirth(HumanEnvironment world, HumanAgent mother, HumanAgent[] members, HumanVillage group, double now)
    {
        foreach (var partner in members)
        {
            if (!Ready(partner, members.Length, now) || !Compatible(mother, partner) || !Bonded(mother, partner)
                || mother.Motion.Position.DistanceSquaredTo(partner.Motion.Position) > FamilyRadiusSquared)
                continue;
            int dependents = members.Count(child => child.Life.Stage == HumanStage.Child
                && (child.Parents.Contains(mother) || child.Parents.Contains(partner)));
            if (dependents >= 2)
                continue;
            var home = group.Homes.Where(home => home.Complete && Distance(mother, home) <= FamilyRadiusSquared
                && Distance(partner, home) <= FamilyRadiusSquared)
                .OrderByDescending(home => HomePriority(home, mother, partner, group)).FirstOrDefault();
            if (home == null)
                continue;

            var search = mother.Motion.SearchFrom(home.Access);
            List<Vector2I> birthTiles = [];
            foreach (var tile in search.Within(2)[1..])
                if (!world.HasTraffic(tile) && world.BirthSiteOpen(tile))
                    birthTiles.Add(tile);
            if (birthTiles.Count < MaxBirthSize)
                continue;

            int roll = _random.Next(100);
            int count = roll < 50 ? 1 : roll < 90 ? 2 : MaxBirthSize;
            HumanAgent[] parents = [mother, partner];
            for (int index = 0; index < count; index++)
                _ = new HumanAgent(world, birthTiles[index], _random.Next(), 0, _random.Next(2) == 0, parents)
                {
                    Village = group,
                };
            if (HomePriority(home, mother, partner, group) == 1
                && !group.Homes.Any(other => HomePriority(other, mother, partner, group) == 2))
                home.Family = (mother, partner);
            mother.LastBirth = partner.LastBirth = group.LastBirth = now;
            return true;
        }
        return false;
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

    private static bool Ready(HumanAgent human, int members, double now) =>
        human.Life.Stage == HumanStage.Adult && !human.HasThreat && human.Needs.Health >= 0.75
        && human.Needs.Hunger < (members <= 4 ? 0.68 : 0.60) && human.Needs.Fatigue < 0.60
        && now - human.LastBirth >= (members <= 4 ? 45 : 85);

    private static bool Bonded(HumanAgent first, HumanAgent second) =>
        first.GreetingsWith(second) >= 2 || second.GreetingsWith(first) >= 2;

    internal bool CanStartFamily(HumanAgent first, HumanAgent second) =>
        first.Life.SeekingFamily && second.Life.SeekingFamily && first.ChildhoodFriend(second)
        && double.IsNegativeInfinity(first.LastBirth) && double.IsNegativeInfinity(second.LastBirth)
        && Compatible(first, second);

    private bool Compatible(HumanAgent first, HumanAgent second)
    {
        if (first.Female == second.Female)
            return false;
        if (!Ancestors(first).Overlaps(Ancestors(second)))
            return true;
        using Godot.Collections.Array key = [seed, first.Female ? first.Id : second.Id, first.Female ? second.Id : first.Id];
        return unchecked((uint)GD.Hash(key)) % 100 < 10;
    }

    private static HashSet<HumanAgent> Ancestors(HumanAgent human)
    {
        HashSet<HumanAgent> ancestors = [];
        Stack<HumanAgent> pending = new();
        pending.Push(human);
        while (pending.TryPop(out var member))
            if (ancestors.Add(member))
                foreach (var parent in member.Parents)
                    pending.Push(parent);
        return ancestors;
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
