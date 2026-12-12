using System;
using System.Collections.Generic;
using System.Linq;
using Kind = Kinfield.People.HumanActionKind;

namespace Kinfield.People;

internal sealed partial class HumanAgent
{
    private sealed class Relationship
    {
        internal double Affinity;
        internal int Greetings;
        internal int ChildhoodGreetings;
        internal int FoodGiven;
        internal int FoodReceived;
        internal long EncounterScan;
        internal double EncounterStart;
        internal double LastGreeted = double.NegativeInfinity;
    }

    private readonly Dictionary<HumanAgent, Relationship> _relationships = [];
    private readonly List<HumanAgent> _neighbors = [];
    private long _socialScan = 1;
    private double _nextScan;
    private double _nextStory;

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
        var candidates = Village == null ? Parents : _world.Humans.Where(other => other.Village == Village);
        return candidates.Where(other => other.CanCare)
            .MinBy(other => Motion.Position.DistanceSquaredTo(other.Motion.Position));
    }

    private bool IsDependent(HumanAgent other) => other.Life.Stage == HumanStage.Child
        && (other.Parents.Contains(this) || other.FindGuardian() == this);
    private bool HasHungryDependent()
    {
        if (!CanCare)
            return false;
        _world.FindNearby(Motion.Position, 6, _neighbors);
        foreach (var other in _neighbors)
            if (!other.HasThreat && other.Inventory.Food == 0 && other.Needs.Hunger >= GatherAt
                && other.FindGuardian() == this)
                return true;
        return false;
    }

    private int HandoffReserve(HumanAgent recipient) =>
        recipient.Inventory.Food == 0 && Needs.Hunger < 0.5 * GatherAt && recipient.FindGuardian() == this
        ? 0 : HumanVillage.FoodReserve;

    private bool CanOffer(HumanAgent other, bool starting) => other != this && Life.Stage == HumanStage.Adult
        && CanPause && Needs.Hunger < 0.45 && Inventory.Food > HandoffReserve(other)
        && other.CanPause && other.Inventory.HasFoodSpace && other.Needs.Hunger >= (IsDependent(other) ? 0.60 : Attributes.NeighborHunger)
        && other.Motion.AtAnchor && Motion.Position.DistanceSquaredTo(other.Motion.Position) <= 1.5 * 1.5
        && (!starting || other.Action is null or Kind.Idle or Kind.Roam or Kind.FollowGuardian);

    private bool AddFoodOffers(List<Plan> options)
    {
        if (Life.Stage != HumanStage.Adult || !CanPause || Needs.Hunger >= 0.45 || Inventory.Food == 0)
            return false;
        int firstOffer = options.Count;
        bool feeding = false;
        _world.FindNearby(Motion.Position, 1.5f, _neighbors);
        foreach (var recipient in _neighbors)
        {
            if (!CanOffer(recipient, starting: true))
                continue;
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
                score *= Attributes.Sharing * (Traits.Has(HumanTrait.Kindhearted) ? 1.3 : Traits.Has(HumanTrait.Greedy) ? 0.65 : 1);
            options.Add(new(Kind.OfferFood, recipient.Motion.Tile, score) { Recipient = recipient });
        }
        return feeding;
    }

    internal double AffinityWith(HumanAgent other) => _relationships.GetValueOrDefault(other)?.Affinity ?? 0;
    internal int GreetingsWith(HumanAgent other) => _relationships.GetValueOrDefault(other)?.Greetings ?? 0;
    internal bool ChildhoodFriend(HumanAgent other) => _relationships.GetValueOrDefault(other)?.ChildhoodGreetings >= 2;

    private Relationship RelationshipWith(HumanAgent other)
    {
        if (!_relationships.TryGetValue(other, out var bond))
            _relationships.Add(other, bond = new Relationship());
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
            var reciprocal = other.RelationshipWith(this);
            if (!GreetingDue(bond, Memory.Now, childhood) || !GreetingDue(reciprocal, other.Memory.Now, childhood))
                continue;
            Greet(other, bond, childhood);
            other.Greet(this, reciprocal, childhood);
        }
        _socialScan = nextScan;
    }

    private static bool GreetingDue(Relationship bond, double now, bool childhood) =>
        ((childhood && bond.ChildhoodGreetings < 2) || bond.LastGreeted < bond.EncounterStart)
        && now - bond.LastGreeted >= 3;

    private void Greet(HumanAgent listener, Relationship bond, bool childhood)
    {
        bond.LastGreeted = Memory.Now;
        bond.Greetings++;
        if (childhood)
            bond.ChildhoodGreetings++;
        bond.Affinity = Math.Min(1, bond.Affinity + Attributes.GreetingGain);
        if (Traits.Has(HumanTrait.Mentor))
            Skills.Teach(listener.Skills);
        if (Traits.Has(HumanTrait.LivingMap))
            Memory.ShareLocations(listener.Memory);
        if (Traits.Has(HumanTrait.Storyteller) && listener.Memory.Now >= listener._nextStory)
        {
            listener.Needs.Rest(0.08);
            listener._nextStory = listener.Memory.Now + 10;
        }
    }
}
