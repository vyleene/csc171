using System;
using System.Collections.Generic;
using System.Linq;

namespace Kinfield.People;

// Visits use ordinary leisure travel. Home and membership change together
// only after arrival and a fresh check of the destination's resources.
internal sealed class HumanExchange
{
    internal const int Range = 18;
    internal sealed record Visit(HumanVillage Source, HumanVillage Destination, HumanAgent Host, double Until);

    private double _nextInvitation;

    internal void Advance(HumanEnvironment world, HumanAgent[] people, double now)
    {
        foreach (var person in people)
        {
            if (person.GuestVisit is not { } visit) continue;
            if (now < visit.Until && person.Village == visit.Source && visit.Host.Village == visit.Destination
                && person.CanPairWith(visit.Host) && person.Life.Stage == HumanStage.Adult)
            {
                if (!TryMove(world, person, visit, people, now)) continue;
            }
            else
            {
                person.NextExchange = now + 30;
            }

            person.GuestVisit = null;
        }

        if (now < _nextInvitation) return;
        _nextInvitation = now + 30;
        // Visits above can move residents. Invitations below cannot, so resolve
        // each child's (potentially village-wide) guardian search just once.
        var caregivers = Caregivers(people);
        HashSet<HumanAgent> hosts = [];
        foreach (var person in people)
            if (person.GuestVisit is { } visit) hosts.Add(visit.Host);

        foreach (var visitor in people)
        {
            if (visitor.Village is not { } source || now < visitor.NextExchange || visitor.GuestVisit != null
                || !visitor.FreeToVisit || HasHousehold(visitor, people, caregivers) || hosts.Contains(visitor)
                || people.Any(p => p.Village == source
                    && p.Life.Stage == HumanStage.Adult && world.Families.Compatible(visitor, p)))
                continue;
            foreach (var host in people)
            {
                if (host.Village is not { } destination || destination == source || host.GuestVisit != null
                    || host.Life.Stage != HumanStage.Adult || host.HasThreat
                    || (destination.Stockpile - visitor.Motion.Tile).LengthSquared() > Range * Range
                    || !world.Families.Compatible(visitor, host) || HasHousehold(host, people, caregivers) || hosts.Contains(host)
                    || AvailableHome(visitor, destination, people) == null)
                    continue;
                visitor.GuestVisit = new(source, destination, host, now + 45);
                hosts.Add(host);
                break;
            }
        }
    }

    // Valid only until someone changes villages or a guardian's eligibility changes.
    internal static HashSet<HumanAgent> Caregivers(HumanAgent[] people)
    {
        HashSet<HumanAgent> caregivers = [];
        foreach (var child in people)
        {
            if (child.Life.Stage != HumanStage.Child) continue;
            foreach (var parent in child.Parents) caregivers.Add(parent);
            if (child.Guardian != null) caregivers.Add(child.Guardian);
            if (child.FindGuardian() is { } guardian) caregivers.Add(guardian);
        }
        return caregivers;
    }

    internal static bool HasHousehold(HumanAgent person, HumanAgent[] people, HashSet<HumanAgent> caregivers = null)
    {
        if (person.Partner != null) return true;
        if (person.Village is not { } village) return false;

        bool Partner((HumanAgent First, HumanAgent Second) pair) =>
            pair.First == person || pair.Second == person;
        if (village.FoundersAfterMerger.Contains(person)
            || village.IndependentFamily) return true;

        if (village.Homes.Any(h => h.Family is { } family && Partner(family))) return true;
        if (caregivers != null) return caregivers.Contains(person);
        foreach (var child in people)
            if (child.Life.Stage == HumanStage.Child && (child.Parents.Contains(person)
                || child.Guardian == person || child.FindGuardian() == person))
                return true;
        return false;
    }

    private static bool Vacant(HumanVillage.Shelter home, HumanVillage destination, HumanAgent[] people) =>
        home.Complete && home.Family == null
        && people.Count(p => p.Village == destination && p.Home == home) < home.Beds;

    private static HumanVillage.Shelter AvailableHome(HumanAgent visitor, HumanVillage destination, HumanAgent[] people)
    {
        int residents = people.Count(p => p.Village == destination);
        if (destination.Beds <= residents || destination.Shared.Food < residents + 1 + HumanVillage.FoodReserve)
            return null;
        var reachable = visitor.Motion.Search().Within(Range);
        if (!reachable.Contains(destination.Stockpile)) return null;
        foreach (var home in destination.Homes)
            if (reachable.Contains(home.Access) && Vacant(home, destination, people))
                return home;
        return null;
    }

    private static bool TryMove(HumanEnvironment world, HumanAgent visitor, Visit visit, HumanAgent[] people, double now)
    {
        var host = visit.Host;
        if ((visitor.Motion.Tile - visit.Destination.Stockpile).LengthSquared() > 4) return false;
        if (visitor.Motion.Position.DistanceSquaredTo(host.Motion.Position) > 16) return false;
        if (visitor.GreetingsWith(host) < 2) return false;
        if (!visitor.FreeToVisit) return false;
        if (!host.FreeToVisit) return false;
        if (!world.Families.Compatible(visitor, host)
            || HasHousehold(visitor, people)
            || HasHousehold(host, people))
            return false;

        if (AvailableHome(visitor, visit.Destination, people) is not { } home) return false;
        visitor.Village = visit.Destination;
        visitor.Home = home;
        visitor.NextExchange = now + 180;
        return true;
    }
}
