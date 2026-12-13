using System;
using System.Linq;
using Godot;
using Kinfield.People;

namespace Kinfield.Tests;

internal static class HumanFamilyChecks
{
    internal static void Run()
    {
        CheckVisit();
        CheckKinship();
        CheckRelatedHousehold();
        CheckExchange(FamilyPolicy.Exchange);
        CheckExchange(FamilyPolicy.Meetings);
        CheckExchange(FamilyPolicy.Routes);
        CheckMeeting(nearby: true);
        CheckMeeting(nearby: true, policy: FamilyPolicy.Routes);
        CheckMeeting(nearby: false);
        CheckDeparture();
        CheckBusyDeparture();
        CheckInterruptedMeeting();
    }

    private static void CheckVisit()
    {
        bool open = false;
        var world = new HumanEnvironment(tile => tile == Vector2I.Zero
            || (open && tile.Y == 0 && Math.Abs(tile.X) <= 8), policy: FamilyPolicy.Visits)
        {
            StockpileSiteOpen = _ => false,
        };
        var a = new HumanAgent(world, Vector2I.Zero, 1, female: true, traits: HumanTrait.None);
        var b = new HumanAgent(world, Vector2I.Zero, 2, traits: HumanTrait.None);
        // A continuous encounter counts once. Put the adults on opposite sides of
        // their meeting point and let their normal leisure decisions reunite them.
        for (int i = 0; i < 50; i++) world.Advance(0.1);
        Require(a.GreetingsWith(b) == 1, "One encounter counted as two greetings.");
        open = true;
        foreach (var person in world.Humans)
        {
            var tile = new Vector2I(person.Female ? -8 : 8, 0);
            Require(person.Motion.Travel(tile, 1, person.Motion.Search()), "Could not separate visitors.");
            for (int step = 0; step < 8; step++) person.Motion.Advance(2);
            Require(person.Motion.Tile == tile, "Visitor did not reach the test position.");
        }
        a.LastBirth = world.Time;
        for (int i = 0; i < 240 && a.GreetingsWith(b) < 2; i++) world.Advance(0.1);
        Require(a.GreetingsWith(b) == 2 && b.GreetingsWith(a) == 2 && !HumanFamilies.Ready(a, 2, world.Time),
            "The second encounter required simultaneous readiness.");
        a.Needs.Hunger = 0.6;
        Require(!a.FreeToVisit, "Hunger lost priority to visiting.");
        a.Needs.Hunger = 0.1;
        a.Needs.Fatigue = 0.6;
        Require(!a.FreeToVisit, "Rest lost priority to visiting.");
        a.Needs.Fatigue = 0;
        var child = new HumanAgent(world, a.Motion.Tile, 3, 0) { Guardian = a };
        child.Needs.Hunger = 0.7;
        Require(!a.FreeToVisit, "Visiting took priority over dependent care.");
    }

    private static void CheckKinship()
    {
        var world = new HumanEnvironment(_ => true);
        HumanAgent Person(bool female, params HumanAgent[] parents) =>
            new(world, Vector2I.Zero, world.Humans.Count, female: female, parents: parents, traits: HumanTrait.None);
        var grandmother = Person(true);
        var grandfather = Person(false);
        var mother = Person(true, grandmother, grandfather);
        var uncle = Person(false, grandmother, grandfather);
        var father = Person(false);
        var sister = Person(true, mother, father);
        var brother = Person(false, mother, father);
        var half = Person(false, mother, Person(false));
        var cousin = Person(false, Person(true), uncle);
        var son = Person(false, sister, Person(false));
        var distant = Person(true, Person(true), cousin);
        var unrelated = Person(true);
        var pairs = new (HumanAgent A, HumanAgent B, bool Allowed)[]
        {
            (grandmother, son, false), (mother, son, false), (sister, father, false),
            (sister, brother, false), (sister, half, false), (sister, uncle, false),
            (sister, cousin, false), (distant, son, true), (unrelated, brother, true),
            (mother, unrelated, false),
        };
        foreach (var rules in new[] { world.Families, new HumanFamilies(171, FamilyPolicy.Kinship),
            new HumanFamilies(171, FamilyPolicy.Meetings), new HumanFamilies(171, FamilyPolicy.Routes) })
        {
            foreach (var (a, b, allowed) in pairs)
                Require(rules.Compatible(a, b) == allowed && rules.Compatible(b, a) == allowed,
                    $"Unexpected relationship between {a.Id} and {b.Id}.");
            if (mother.Death == HumanDeath.None)
            {
                mother.TryTakePredatorHit(1000);
                grandmother.TryTakePredatorHit(1000);
            }
        }
        var control = new HumanFamilies(171, FamilyPolicy.Control);
        GD.Print($"Pedigree cases={pairs.Length}, historical agreements={pairs.Count(p =>
            control.Compatible(p.A, p.B) == p.Allowed)}, explicit policy passed in both directions.");
    }

    private static void CheckRelatedHousehold()
    {
        bool open = false;
        var world = new HumanEnvironment(t => open || t == Vector2I.Zero);
        var parent = new HumanAgent(world, Vector2I.Left, 10, traits: HumanTrait.None);
        parent.TryTakePredatorHit(1000);
        var a = new HumanAgent(world, Vector2I.Zero, 1, HumanLife.AdultAge - 3.5, true, [parent]);
        var b = new HumanAgent(world, Vector2I.Zero, 2, HumanLife.AdultAge - 3.5, false, [parent]);
        for (int i = 0; i < 50; i++) world.Advance(0.1);
        Require(a.ChildhoodFriend(b) && a.Life.SeekingFamily && b.Life.SeekingFamily
            && !world.Families.CanStartFamily(a, b), "Related childhood friends formed an independent household.");
        open = true;
        var village = a.Village = b.Village = new HumanVillage(Vector2I.Left);
        village.Homes.Add(new(Vector2I.Zero) { Tier = 3 });
        world.Families.Advance(world, 10);
        Require(world.Humans.Count == 3 && double.IsNegativeInfinity(village.LastBirth),
            "A deceased parent's children were allowed to reproduce.");
    }

    private static void CheckExchange(FamilyPolicy policy)
    {
        bool open = false;
        var world = new HumanEnvironment(tile => open || tile == Vector2I.Zero, policy: policy);
        var source = new HumanVillage(Vector2I.Zero);
        var destination = new HumanVillage(Vector2I.Right);
        var visitor = new HumanAgent(world, Vector2I.Zero, 1, HumanLife.AdultAge - 3.5, true) { Village = source };
        var host = new HumanAgent(world, Vector2I.Zero, 2, HumanLife.AdultAge - 3.5) { Village = destination };
        var oldHome = new HumanVillage.Shelter(Vector2I.Zero) { Tier = 1 };
        var newHome = new HumanVillage.Shelter(Vector2I.Right) { Tier = 1 };
        source.Homes.Add(oldHome);
        destination.Homes.Add(newHome);
        for (int i = 0; i < 50; i++) world.Advance(0.1);
        var people = world.Humans.ToArray();
        var exchange = new HumanExchange();
        destination.Shared.StoreFood(3);
        exchange.Advance(world, people, 5);
        Require(visitor.GuestVisit == null, "An unreachable village issued an invitation.");
        open = true;
        exchange.Advance(world, people, 35);
        Require(visitor.GuestVisit?.Host == host && visitor.Village == source && visitor.Home == oldHome,
            "A visit moved a household before arrival.");
        newHome.Tier = 0;
        exchange.Advance(world, people, 36);
        Require(visitor.Village == source && visitor.Home == oldHome, "A missing bed lost the original home.");
        newHome.Tier = 1;
        destination.Shared.GiveFood(host.Inventory, 0);
        exchange.Advance(world, people, 37);
        Require(visitor.Village == source && visitor.Home == oldHome, "A food shortage displaced a visitor.");
        exchange.Advance(world, people, 81);
        Require(visitor.GuestVisit == null && host.ExpectedGuest == null && visitor.Village == source && visitor.Home == oldHome,
            "An expired visit changed membership.");
        destination.Shared.StoreFood(3 - destination.Shared.Food);
        exchange.Advance(world, people, 112);
        exchange.Advance(world, people, 113);
        Require(visitor.Village == destination && visitor.Home == newHome && visitor.NextExchange == 293
            && visitor.Guardian == null && visitor.GuestVisit == null && host.ExpectedGuest == null,
            "A valid move did not secure a bed and cooldown.");
        var child = new HumanAgent(world, Vector2I.Zero, 3, 0) { Guardian = visitor, Village = destination };
        Require(HumanExchange.HasHousehold(visitor, world.Humans.ToArray(), specific: true) && child.FindGuardian() == visitor,
            "A guardian was allowed to leave.");
        newHome.Family = (visitor, host);
        Require(HumanExchange.HasHousehold(host, people, specific: true), "An established household was allowed to split.");
    }

    private static void CheckMeeting(bool nearby, FamilyPolicy policy = FamilyPolicy.Meetings)
    {
        var world = new HumanEnvironment(t => Math.Abs(t.X) <= 12 && Math.Abs(t.Y) <= 4, policy: policy)
        {
            StockpileSiteOpen = _ => false,
        };
        var source = new HumanVillage(new(nearby ? -2 : -10, 0)) { IndependentFamily = true };
        var destination = new HumanVillage(new(policy == FamilyPolicy.Routes ? 10 : 3, 0));
        HumanAgent Resident(int x, int id, bool female, HumanVillage village) =>
            new(world, new(x, 0), id, female: female, traits: HumanTrait.None) { Village = village };
        var guest = Resident(source.Stockpile.X, 1, true, source);
        var host = Resident(nearby ? 8 : 11, 2, false, destination);
        var first = Resident(-9, 3, true, source);
        var second = Resident(-8, 4, false, source);
        source.FoundingCouple = (first, second);
        destination.Homes.Add(new(new(3, 0)) { Tier = 1 });
        destination.Shared.StoreFood(5);
        if (nearby) guest.Needs.Fatigue = guest.Needs.Hunger = 0;
        world.Advance(0.1);
        Require(guest.GuestVisit?.Host == host && host.ExpectedGuest == guest && guest.GreetingsWith(host) == 0
            && first.GuestVisit == null && second.GuestVisit == null, "A meeting displaced a couple or granted greetings.");
        if (policy == FamilyPolicy.Routes)
            Require(guest.GuestVisit.MeetingSite == destination.Homes[0].Access,
                "The nearer shelter was skipped for the more distant stockpile.");
        bool separated = false;
        for (int i = 0; i < 460 && guest.GuestVisit != null; i++)
        {
            world.Advance(0.1);
            if (guest.GreetingsWith(host) == 1 && guest.Motion.Position.DistanceSquaredTo(host.Motion.Position) > 16)
                separated = true;
        }
        if (!nearby)
        {
            Require(guest.Village == source && guest.GuestVisit == null && host.ExpectedGuest == null
                && guest.Needs.Hunger >= 0.4, "A hungry visitor moved after losing the opportunity.");
            return;
        }
        Require(separated && guest.GreetingsWith(host) >= 2 && guest.Village == destination
            && guest.Home == destination.Homes[0] && host.ExpectedGuest == null,
            "Two strangers did not meet twice and move into available housing.");
    }

    private static void CheckDeparture()
    {
        var world = new HumanEnvironment(t => t.Y == 0 && t.X >= 0 && t.X <= 16, policy: FamilyPolicy.Routes);
        var source = new HumanVillage(Vector2I.Zero);
        var destination = new HumanVillage(new(16, 0));
        var guest = new HumanAgent(world, Vector2I.Zero, 1, female: true, traits: HumanTrait.None) { Village = source };
        var host = new HumanAgent(world, new(8, 0), 2, traits: HumanTrait.None) { Village = destination };
        var home = new HumanVillage.Shelter(new(4, 0)) { Tier = 1 };
        destination.Homes.Add(home);
        destination.Shared.StoreFood(5);
        var people = world.Humans.ToArray();
        var exchange = new HumanExchange();
        host.Needs.Hunger = 0.38;
        exchange.Advance(world, people, 0);
        Require(guest.GuestVisit == null && host.FreeToVisit, "The host would become hungry en route.");
        host.Needs.Hunger = 0.1;
        guest.Needs.Fatigue = 0.44;
        exchange.Advance(world, people, 3);
        Require(guest.GuestVisit == null && guest.FreeToVisit, "The guest would need to rest en route.");
        guest.Needs.Fatigue = 0.1;
        exchange.Advance(world, people, 6);
        Require(guest.GuestVisit?.MeetingSite == home.Access && host.ExpectedGuest == guest
            && guest.Village == source && guest.Motion.Tile == Vector2I.Zero && guest.GreetingsWith(host) == 0,
            "The nearer reachable shelter was not chosen, or the invitation granted a move or greeting.");
        exchange.Advance(world, people, 51);
        Require(guest.GuestVisit == null && host.ExpectedGuest == null && guest.Village == source,
            "The route planner extended the deadline or moved an absent visitor.");
        home.Tier = 0;
        destination.Homes.Add(new(new(4, 2)) { Tier = 1 }); // Separated by impassable terrain.
        destination.Homes.Add(new(destination.Stockpile) { Tier = 1 });
        guest.Needs.Hunger = guest.Needs.Fatigue = 0;
        exchange.Advance(world, people, 81);
        Require(guest.GuestVisit?.MeetingSite == destination.Stockpile,
            "A closed or unreachable shortcut displaced the reachable stockpile.");
    }

    private static void CheckBusyDeparture()
    {
        var world = new HumanEnvironment(_ => true, policy: FamilyPolicy.Routes);
        var host = new HumanAgent(world, new(6, 0), 2, traits: HumanTrait.None);
        host.Needs.Fatigue = 0.65;
        world.Advance(0.1);
        host.Needs.Fatigue = 0.1;
        var guest = new HumanAgent(world, Vector2I.Zero, 1, female: true, traits: HumanTrait.None)
            { Village = new(Vector2I.Zero) };
        var destination = host.Village = new HumanVillage(new(6, 0));
        destination.Homes.Add(new(destination.Stockpile) { Tier = 1 });
        destination.Shared.StoreFood(5);
        Require(host.Action == HumanActionKind.Rest && host.FreeToVisit, "Expected an ongoing rest after recovery.");
        new HumanExchange().Advance(world, world.Humans.ToArray(), 0.1);
        Require(guest.GuestVisit == null && host.ExpectedGuest == null && host.Action == HumanActionKind.Rest,
            "A route interrupted a non-leisure activity.");
    }

    private static void CheckInterruptedMeeting()
    {
        var world = new HumanEnvironment(_ => true, policy: FamilyPolicy.Meetings)
        {
            StockpileSiteOpen = _ => false,
        };
        var guest = new HumanAgent(world, Vector2I.Zero, 1, female: true, traits: HumanTrait.None)
            { Village = new(Vector2I.Zero) };
        var destination = new HumanVillage(new(8, 0));
        var host = new HumanAgent(world, destination.Stockpile, 2, traits: HumanTrait.None) { Village = destination };
        destination.Homes.Add(new(destination.Stockpile) { Tier = 1 });
        destination.Shared.StoreFood(5);
        int cancellations = 0;
        world.RecordVisit = (_, _, barrier) => { if (barrier == null) cancellations++; };
        world.Advance(0.1);
        Require(host.ExpectedGuest == guest, "No pending visit to interrupt.");
        guest.TryTakePredatorHit(1000);
        world.Advance(1);
        Require(host.ExpectedGuest == null && guest.GuestVisit == null && cancellations == 1,
            "A visitor's death left an invitation active or closed it more than once.");
    }

    private static void Require(bool value, string message)
    {
        if (!value) throw new InvalidOperationException(message);
    }
}
