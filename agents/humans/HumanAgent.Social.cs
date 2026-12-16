using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Kind = Kinfield.People.HumanActionKind;
using T = Kinfield.People.HumanTrait;

namespace Kinfield.People;

internal sealed partial class HumanAgent
{
    private sealed class Relationship
    {
        [NonSerialized] internal Relationship Reciprocal;
        internal double Affinity;
        internal int Greetings;
        internal int ChildhoodGreetings;
        internal int FoodGiven;
        internal int FoodReceived;
        internal long EncounterScan;
        internal double EncounterStart;
        internal double LastGreeted = double.NegativeInfinity;
        internal Vector2I MeetingPlace;
    }

    private Dictionary<HumanAgent, Relationship> _relationships = [];
    private List<HumanAgent> _neighbors = [];
    private long _socialScan = 1;
    private double _nextScan;
    private double _nextVisit;
    internal HumanExchange.Visit GuestVisit { get; set; }

    internal double NextExchange { get; set; }

    internal bool FreeToVisit => Life.Stage == HumanStage.Adult && CanGreet
        && Needs.Hunger < GatherAt && Needs.Fatigue < HomeRestAt && !HasHungryDependent();

    internal bool CanDepart => Action is null or Kind.Idle or Kind.Roam;

    // Return to a remembered meeting place after separating. Only ScanSocial
    // can award a greeting, and the normal encounter and time checks still apply.
    private void AddPartnerVisit(List<Plan> options, HumanReachability search)
    {
        if (_world.StockpileSiteOpen == null)
            return;
        if (Memory.Now < _nextVisit || !FreeToVisit) return;

        _nextVisit = Memory.Now + (Traits.Has(T.Extroverted) ? 4 : Traits.Has(T.Introverted) ? 9 : 6);
        if (GuestVisit is { } visit)
        {
            var destination = visit.Destination.Stockpile;
            if (visit.Host.Village == visit.Destination && search.Within(HumanExchange.Range).Contains(destination))
                AddVisit(options, search, destination, visit.Host);
            return;
        }
        HumanAgent contact = null;
        Vector2I place = default;
        double best = double.PositiveInfinity;
        foreach (var (other, bond) in _relationships)
        {
            if (bond.Greetings != 1 || Memory.Now - bond.LastGreeted < 3
                || other.Life.Stage != HumanStage.Adult || other.Death != HumanDeath.None || other.HasThreat
                || other.Female == Female || (Village != null && other.Village != Village)
                || Motion.Position.DistanceSquaredTo(other.Motion.Position) <= 16)
                continue;
            var meeting = other.Village?.Stockpile ?? bond.MeetingPlace;
            if (Village != null && Village.Homes.Find(h => h.Complete) is { } home)
                meeting = home.Access;
            double distance = (meeting - Motion.Tile).LengthSquared();
            if (distance >= best || distance > 18 * 18 || !_world.Families.Compatible(this, other)
                || !search.Within(18).Contains(meeting))
                continue;
            best = distance;
            place = meeting;
            contact = other;
        }
        if (contact != null)
            AddVisit(options, search, place, contact);
    }

    private void AddVisit(List<Plan> options, HumanReachability search, Vector2I place, HumanAgent contact)
    {
        if ((Motion.Tile - place).LengthSquared() <= 2)
        {
            options.Add(new(Kind.Idle, Motion.Tile, 0.48, 1.5) { Visit = contact });
            return;
        }
        foreach (var cell in search.Within(18)[1..])
        {
            if ((cell - place).LengthSquared() > 2 || !RoamTargetOpen(cell) || _world.HasTraffic(cell, this))
                continue;
            options.Add(new(Kind.Roam, cell, 0.58) { Visit = contact });
            return;
        }
    }

    private bool CanPause => !IsIndoors && !HasThreat && Death == HumanDeath.None && Needs.Fatigue < Urgent;
    private bool CanGreet => !IsIndoors && !HasThreat && Death == HumanDeath.None && Needs.Hunger < Urgent
        && Action is not (Kind.Flee or Kind.Hunt or Kind.TameLivestock or Kind.OfferFood);
    private bool CanCare => Life.Stage == HumanStage.Adult && Death == HumanDeath.None && !HasThreat
        && Needs.Health >= 0.5 && Math.Max(Needs.Hunger, Needs.Fatigue) < Urgent;

    internal HumanAgent FindGuardian()
    {
        if (Life.Stage != HumanStage.Child)
            return null;
        if (Guardian is { CanCare: true })
            return Guardian;
        if (Village == null)
            return Parents.Where(other => other.CanCare)
                .MinBy(other => Motion.Position.DistanceSquaredTo(other.Motion.Position));
        HumanAgent nearest = null;
        float best = float.PositiveInfinity;
        foreach (var other in Village.Residents)
        {
            if (!other.CanCare) continue;
            float distance = Motion.Position.DistanceSquaredTo(other.Motion.Position);
            if (distance >= best) continue;
            nearest = other;
            best = distance;
        }
        return nearest;
    }

    private bool IsDependent(HumanAgent other) => other.Life.Stage == HumanStage.Child
        && (other.Parents.Contains(this) || other.FindGuardian() == this);
    private bool HasHungryDependent()
    {
        if (!CanCare)
            return false;
        _world.FindNearby(Motion.Position, 6, _neighbors, ordered: false);
        foreach (var other in _neighbors)
            if (!other.HasThreat && other.Inventory.Food == 0 && other.Needs.Hunger >= GatherAt
                && other.FindGuardian() == this)
                return true;
        return false;
    }

    private bool CanReceiveFood => CanPause || (Death == HumanDeath.None
        && !IsIndoors && !HasThreat && Inventory.Food == 0 && Needs.Hunger >= GatherAt);

    private bool NeedsDelivery(HumanAgent other) => Village != null
        && other.Village == Village && other.Life.Stage != HumanStage.Adult
        && other.Inventory.Food == 0 && other.Needs.Hunger >= GatherAt;

    private int HandoffReserve(HumanAgent recipient) =>
        recipient.Inventory.Food == 0 && Needs.Hunger < 0.5 * GatherAt
        && (recipient.FindGuardian() == this || NeedsDelivery(recipient))
        ? 0 : HumanVillage.FoodReserve;

    private bool CanOffer(HumanAgent other, bool starting, bool approach = false)
    {
        if (other == this || Life.Stage != HumanStage.Adult || !CanPause || Needs.Hunger >= 0.45
            || !other.CanReceiveFood || !other.Motion.AtAnchor || !other.Inventory.HasFoodSpace
            || Inventory.Food <= HandoffReserve(other)) return false;
        bool delivery = NeedsDelivery(other);
        if (!delivery && other.Needs.Hunger < (IsDependent(other)
            ? 0.60 - 0.12 * Traits.Bias(T.Nurturing, T.Neglectful) : Attributes.NeighborHunger)) return false;
        if (starting && other.Action is not (null or Kind.Idle or Kind.Roam or Kind.FollowGuardian)
            && !(delivery && other.Action == Kind.Rest)) return false;
        if (approach) return delivery;
        return Motion.CanContact(Motion.Position, other.Motion.Position, 1.5);
    }

    private bool AddFoodOffers(List<Plan> options, HumanReachability search)
    {
        if (Life.Stage != HumanStage.Adult || !CanPause || Needs.Hunger >= 0.45 || Inventory.Food == 0)
            return false;
        int firstOffer = options.Count;
        bool feeding = false;
        bool emergency = false;
        _world.FindNearby(Motion.Position, 4, _neighbors);
        foreach (var recipient in _neighbors)
        {
            bool delivery = NeedsDelivery(recipient);
            if (!CanOffer(recipient, starting: true, approach: delivery)) continue;
            var stand = Motion.Tile;
            if (delivery && !Motion.CanContact(Motion.Position, recipient.Motion.Position, 1.5))
            {
                // The recipient pauses only for a short, safe walk to an adjacent tile.
                foreach (var tile in search.Within(3))
                {
                    if (tile == recipient.Motion.Tile || _world.HasTraffic(tile, this)
                        || !Motion.CanContact(HumanMotion.Anchor(tile), recipient.Motion.Position, 1.5)) continue;
                    stand = tile;
                    break;
                }
                if (stand == Motion.Tile) continue;
            }
            double affinity = AffinityWith(recipient);
            bool dependent = IsDependent(recipient);
            bool unfed = recipient.Inventory.Food == 0;
            // Once a hungry dependent without food is in reach, reserve this
            // handoff for care regardless of the order neighbors were scanned.
            if (!feeding && dependent && unfed)
            {
                options.RemoveRange(firstOffer, options.Count - firstOffer);
                feeding = true;
            }
            if (feeding && !(dependent && unfed))
                continue;
            double surplus = Inventory.Food - HumanVillage.FoodReserve;
            double score = dependent && recipient.Needs.Hunger >= Urgent && Needs.Fatigue < RestAt ? 0.95
                : dependent && unfed ? 0.80
                : 0.75 * recipient.Needs.Hunger * (0.65 + 0.35 * (dependent ? 1 : affinity)) * Math.Min(1, 0.7 + 0.15 * surplus);
            if (!dependent)
                score *= Attributes.Sharing * (1 + 0.25 * Traits.Bias(T.Generous, T.Greedy)
                    + 0.15 * Traits.Bias(T.Compassionate, T.Indifferent)
                    + 0.15 * (2 * affinity - 1) * Traits.Bias(T.Loyal, T.Fickle));
            else if (recipient.Needs.Hunger < Urgent)
                score *= 1 + 0.15 * Traits.Bias(T.Nurturing, T.Neglectful);
            if (unfed && recipient.Needs.Hunger >= Urgent && Village is { UseLocalPantries: true }
                && recipient.Village == Village)
            {
                emergency = true;
                score = Math.Max(score, 0.96);
            }
            if (delivery)
            {
                emergency = true;
                score = Math.Max(score, 0.81 + 0.18 * recipient.Needs.Hunger);
            }
            options.Add(new(Kind.OfferFood, stand, score)
                { Recipient = recipient });
        }
        return feeding || emergency;
    }

    private void GainAffinity(HumanAgent other, Relationship bond, double amount)
    {
        if (bond.Affinity >= 1) return;
        bond.Affinity = Math.Min(1, bond.Affinity + amount);
        if (Village == other.Village) Village?.InvalidateTrust(other);
    }

    internal double AffinityWith(HumanAgent other) => _relationships.GetValueOrDefault(other)?.Affinity ?? 0;
    internal int GreetingsWith(HumanAgent other) => _relationships.GetValueOrDefault(other)?.Greetings ?? 0;
    internal bool ChildhoodFriend(HumanAgent other) => _relationships.GetValueOrDefault(other)?.ChildhoodGreetings >= 2;

    private Relationship RelationshipWith(HumanAgent other, Relationship reverse = null)
    {
        var bond = reverse?.Reciprocal;
        if (bond == null)
        {
            if (!_relationships.TryGetValue(other, out bond))
                _relationships.Add(other, bond = new Relationship());
            // Reconnect lazily after loading. Both sides still update their
            // own encounter clocks, even when neither can greet yet.
            if (reverse != null)
            {
                reverse.Reciprocal = bond;
                bond.Reciprocal = reverse;
            }
        }
        if (bond.EncounterScan != _socialScan)
        {
            bond.EncounterScan = _socialScan;
            bond.EncounterStart = Memory.Now;
        }
        return bond;
    }

    private void ScanSocial()
    {
        if (Memory.Now < _nextScan)
            return;
        _nextScan = Memory.Now + 0.5;
        // The scan uses the local spatial index. Utility choices request ID order.
        _world.FindNearby(Motion.Position, 4, _neighbors, ordered: false);
        bool canGreet = CanGreet;
        var stage = Life.Stage;
        long nextScan = _socialScan + 1;
        foreach (var other in _neighbors)
        {
            if (other == this)
                continue;
            var bond = RelationshipWith(other);
            // Directly visible neighbors stay in the encounter for the next
            // scan. Reciprocal contacts between scans only mark the current one.
            bond.EncounterScan = nextScan;
            if (!canGreet || !other.CanGreet)
                continue;
            bool childhood = stage == HumanStage.Child && other.Life.Stage == HumanStage.Child;
            var reciprocal = other.RelationshipWith(this, bond);
            if (!GreetingDue(bond, Memory.Now, childhood) || !GreetingDue(reciprocal, other.Memory.Now, childhood))
                continue;

            Greet(other, bond, childhood);
            other.Greet(this, reciprocal, childhood);
            if (Village != null && other.Village != null && Village != other.Village
                && stage != HumanStage.Child && other.Life.Stage != HumanStage.Child)
                _world.MeetVillage(this, other);
        }
        _socialScan = nextScan;
    }

    private static bool GreetingDue(Relationship bond, double now, bool childhood) =>
        ((childhood && bond.ChildhoodGreetings < 2) || bond.LastGreeted < bond.EncounterStart)
        && now - bond.LastGreeted >= 3;

    private void Greet(HumanAgent listener, Relationship bond, bool childhood)
    {
        bond.LastGreeted = Memory.Now;
        bond.MeetingPlace = Id < listener.Id ? Motion.Tile : listener.Motion.Tile;
        bond.Greetings++;
        if (childhood)
            bond.ChildhoodGreetings++;
        double rapport = bond.Greetings == 1 ? 0.25 * Traits.Bias(T.Charismatic, T.Awkward)
            : 0.20 * Traits.Bias(T.Loyal, T.Fickle);
        GainAffinity(listener, bond, Attributes.GreetingGain * (1 + rapport));
    }
}
