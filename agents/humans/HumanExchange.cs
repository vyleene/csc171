using System;
using System.Linq;
using Godot;

namespace Kinfield.People;

// Visits use ordinary leisure travel. Home and membership change together
// only after arrival and a fresh check of the destination's resources.
internal sealed class HumanExchange
{
    internal const int Range = 18;
    internal sealed record Visit(HumanVillage Source, HumanVillage Destination, HumanAgent Host, double Until,
        Vector2I? Site = null)
    {
        internal Vector2I MeetingSite => Site ?? Destination.Stockpile;
    }
    internal enum Barrier { Travel, HostAway, Greetings, VisitorBusy, HostBusy, Commitment, Housing, Moved }
    private double _nextInvitation;

    internal void Advance(HumanEnvironment world, HumanAgent[] people, double now)
    {
        bool coordinate = world.Families.CoordinateVisits;
        bool planRoutes = world.Families.Policy == FamilyPolicy.Routes;
        foreach (var person in people)
        {
            if (person.GuestVisit is not { } visit) continue;
            if (now < visit.Until && person.Village == visit.Source && visit.Host.Village == visit.Destination
                && visit.Host.Death == HumanDeath.None && person.Life.Stage == HumanStage.Adult)
            {
                var barrier = TryMove(world, person, visit, people, now);
                world.RecordVisit?.Invoke(person, visit, barrier);
                if (barrier != Barrier.Moved) continue;
            }
            else
            {
                world.RecordVisit?.Invoke(person, visit, null);
                person.NextExchange = now + 30;
            }
            visit.Host.ExpectedGuest = null;
            person.GuestVisit = null;
        }

        if (now < _nextInvitation) return;
        _nextInvitation = now + (planRoutes ? 3 : coordinate ? 10 : 30);
        bool Committed(HumanAgent adult) => HasHousehold(adult, people, coordinate);
        bool Hosting(HumanAgent adult) => coordinate ? adult.ExpectedGuest != null
            : people.Any(p => p.GuestVisit?.Host == adult);
        foreach (var visitor in people)
        {
            if (visitor.Village is not { } source || now < visitor.NextExchange || visitor.GuestVisit != null
                || (planRoutes && !visitor.CanDepart) || !visitor.FreeToVisit || Committed(visitor) || Hosting(visitor)
                || people.Any(p => p.Village == source
                    && p.Life.Stage == HumanStage.Adult && world.Families.Compatible(visitor, p)
                    && (!coordinate || !Committed(p))))
                continue;
            foreach (var host in people)
            {
                if (host.Village is not { } destination || destination == source || host.GuestVisit != null
                    || host.Life.Stage != HumanStage.Adult || host.HasThreat
                    || (planRoutes && !host.CanDepart)
                    || (destination.Stockpile - visitor.Motion.Tile).LengthSquared() > Range * Range
                    || !world.Families.Compatible(visitor, host) || Committed(host) || Hosting(host)
                    || (coordinate && (!host.FreeToVisit || host.NextExchange > now
                        || !host.Motion.Search().Within(Range).Contains(destination.Stockpile)))
                    || AvailableHome(visitor, destination, people) == null)
                    continue;
                Vector2I? site = null;
                if (planRoutes)
                {
                    site = ChooseSite(visitor, host, destination, people);
                    if (site == null) continue;
                }
                visitor.GuestVisit = new(source, destination, host, now + 45, site);
                if (coordinate) host.ExpectedGuest = visitor;
                world.RecordFamilyEvent?.Invoke("Visit", visitor, host);
                if (planRoutes)
                {
                    visitor.EndLeisure();
                    host.EndLeisure();
                }
                break;
            }
        }
    }

    internal static bool HasHousehold(HumanAgent person, HumanAgent[] people, bool specific = false)
    {
        if (person.Village is not { } village) return false;
        // Later residents of an independent settlement need not be its founding couple.
        bool Partner((HumanAgent First, HumanAgent Second) pair) =>
            pair.First == person || pair.Second == person;
        if (village.FoundersAfterMerger.Contains(person)
            || (village.IndependentFamily && (!specific || village.FoundingCouple is not { } pair || Partner(pair))))
            return true;
        if (village.Homes.Any(h => h.Family is { } family && Partner(family))) return true;
        foreach (var child in people)
            if (child.Life.Stage == HumanStage.Child && (child.Parents.Contains(person)
                || child.Guardian == person || child.FindGuardian() == person))
                return true;
        return false;
    }

    // Cancelling a roam still completes the current step. Measure actual route
    // distance, including diagonals, from that waypoint to the meeting area.
    private static double Walk(HumanAgent person, HumanReachability search, Vector2I site)
    {
        var previous = search.Origin;
        double distance = person.Motion.Position.DistanceTo(HumanMotion.Anchor(previous));
        if ((previous - site).LengthSquared() <= 2) return distance;
        var route = search.RouteTo(site, Range);
        if (route.Count == 0) return double.PositiveInfinity;
        foreach (var tile in route)
        {
            distance += (tile - previous).Length();
            if ((tile - site).LengthSquared() <= 2) break;
            previous = tile;
        }
        return distance;
    }

    private static Vector2I? ChooseSite(HumanAgent guest, HumanAgent host, HumanVillage destination, HumanAgent[] people)
    {
        var fromGuest = guest.Motion.SearchFrom(guest.Motion.StepTarget);
        var fromHost = host.Motion.SearchFrom(host.Motion.StepTarget);
        Vector2I? best = null;
        double shortest = double.PositiveInfinity;
        Consider(destination.Stockpile);
        foreach (var home in destination.Homes)
            if (Vacant(home, destination, people)) Consider(home.Access);
        return best;

        void Consider(Vector2I site)
        {
            double guestWalk = Walk(guest, fromGuest, site);
            double hostWalk = Walk(host, fromHost, site);
            double seconds = Math.Max(guestWalk / guest.Pace, hostWalk / host.Pace) / HumanMotion.BaseSpeed;
            // Both must have time to wait for the slower walker and a group scan.
            if (seconds >= shortest || seconds + 1 >= 45
                || !guest.CanSustainVisit(guestWalk, seconds + 1)
                || !host.CanSustainVisit(hostWalk, seconds + 1)) return;
            shortest = seconds;
            best = site;
        }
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

    private static Barrier TryMove(HumanEnvironment world, HumanAgent visitor, Visit visit, HumanAgent[] people, double now)
    {
        var host = visit.Host;
        if ((visitor.Motion.Tile - visit.MeetingSite).LengthSquared() > 4) return Barrier.Travel;
        if (visitor.Motion.Position.DistanceSquaredTo(host.Motion.Position) > 16) return Barrier.HostAway;
        if (visitor.GreetingsWith(host) < 2) return Barrier.Greetings;
        if (!visitor.FreeToVisit) return Barrier.VisitorBusy;
        if (!host.FreeToVisit) return Barrier.HostBusy;
        if (!world.Families.Compatible(visitor, host)
            || HasHousehold(visitor, people, world.Families.CoordinateVisits)
            || HasHousehold(host, people, world.Families.CoordinateVisits))
            return Barrier.Commitment;
        if (visit.MeetingSite != visit.Destination.Stockpile
            && !visit.Destination.Homes.Any(h => h.Complete && h.Access == visit.MeetingSite))
            return Barrier.Housing;
        if (AvailableHome(visitor, visit.Destination, people) is not { } home) return Barrier.Housing;
        visitor.Village = visit.Destination;
        visitor.Home = home;
        visitor.NextExchange = now + 180;
        world.RecordFamilyEvent?.Invoke("Move", visitor, host);
        return Barrier.Moved;
    }
}
