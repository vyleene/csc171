using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Kinfield.Simulation;
using Kinfield.Structures;

namespace Kinfield.People;

internal enum HumanTransfer { DepositFood, WithdrawFood, DepositWood, DepositStone, WithdrawWood, WithdrawStone }
internal enum HumanPriority { FoodSecurity, Safety, Construction, Supplies }

// A village supplies physical sites; these rules own material/food accounting
// and the agent-side utility of work. No scene or land-use system is required.
internal sealed class HumanVillage(Vector2I stockpile)
{
    internal const int FoodReserve = 1;
    internal const double HouseholdHunger = 0.60;
    internal const int NearbyFoodRange = 8;
    private static readonly int[] TierBeds = [0, 3, 4, 5, 8];
    private static readonly int FoodCapacity = ConstructionProfiles.TownHalls.Max(profile => profile.RequiredFood);
    private static readonly int WoodCapacity = ConstructionProfiles.TownHalls.Concat(ConstructionProfiles.Houses)
        .Max(profile => profile.Wood);
    private static readonly int StoneCapacity = ConstructionProfiles.TownHalls.Concat(ConstructionProfiles.Houses)
        .Max(profile => profile.Stone);
    private static readonly Vector4[] LeaderWeights =
    [
        new(0.45f, 0.25f, 0.20f, 0.10f), new(0.10f, 0.30f, 0.15f, 0.45f),
        new(0.15f, 0.20f, 0.50f, 0.15f), new(0.30f, 0.30f, 0.25f, 0.15f),
    ];
    internal VillageJobs Jobs { get; } = new();
    // Match the global roster's ID order, including after transfers and mergers.
    private readonly List<HumanAgent> _residents = [];
    private readonly Dictionary<HumanAgent, double> _trust = [];
    internal ReadOnlySpan<HumanAgent> Residents => System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_residents);

    internal void AddResident(HumanAgent person)
    {
        int index = _residents.FindIndex(other => other.Id > person.Id);
        _residents.Insert(index < 0 ? _residents.Count : index, person);
        _trust.Clear();
    }

    internal void RemoveResident(HumanAgent person)
    {
        _residents.Remove(person);
        _trust.Clear();
    }

    internal void InvalidateTrust(HumanAgent candidate) => _trust.Remove(candidate);

    // Births, deaths and mergers invalidate the whole village at once. Split
    // candidates, not voters: each sum must keep its original floating-point order.
    private double[] _scores = [];

    private void RebuildTrust()
    {
        // During cooldown the incumbent can be the only cached candidate.
        if (_residents.Count < 96 || _trust.Count > 1 || System.Environment.ProcessorCount < 2)
            return;
        int candidates = 0;
        foreach (var resident in _residents)
            if (Eligible(resident) && ++candidates >= 2) break;
        if (candidates < 2) return;
        if (_scores.Length < _residents.Count)
            Array.Resize(ref _scores, _residents.Count * 2);
        Parallel.For(0, _residents.Count, ComputeTrust);
        for (int i = 0; i < _residents.Count; i++)
            if (Eligible(_residents[i]))
                _trust[_residents[i]] = _scores[i];
    }

    private void ComputeTrust(int index)
    {
        var candidate = _residents[index];
        if (Eligible(candidate))
            _scores[index] = SumTrust(candidate, Residents);
    }

    private static bool Eligible(HumanAgent candidate) =>
        candidate.Life.Stage == HumanStage.Adult && candidate.Needs.Health >= 0.5;

    private double Trust(HumanAgent candidate, ReadOnlySpan<HumanAgent> members)
    {
        // A merger reviews a temporary, differently ordered roster. Never reuse
        // its sums: floating-point addition must follow the original voter order.
        bool cache = members == Residents;
        if (cache && _trust.TryGetValue(candidate, out double trust)) return trust;
        trust = SumTrust(candidate, members);
        if (cache) _trust[candidate] = trust;
        return trust;
    }

    private static double SumTrust(HumanAgent candidate, ReadOnlySpan<HumanAgent> members)
    {
        double trust = 0;
        foreach (var member in members)
            if (member != candidate)
                trust += member.AffinityWith(candidate);
        return trust / Math.Max(1, members.Length - 1);
    }
    private readonly Dictionary<HumanAgent, int> _completed = [];
    private readonly Dictionary<HumanAgent, Vector2I> _contributions = [];
    private readonly Queue<Construction> _inheritedProjects = [];
    private readonly List<Construction> _deferredHomes = [];
    internal const int LocalBuildRange = 12;
    private const int FailedBuildLimit = 3;
    private const double StallSeconds = 60;
    private const double RetrySeconds = 30;
    private const double BuilderCheckSeconds = 3;
    private readonly List<Vector2I> _centers = [stockpile];
    private double _electedAt = double.NegativeInfinity;

    internal readonly record struct Demand(double Food, double Materials, double Construction)
    {
        internal double For(HumanWork work) => work switch
        {
            HumanWork.Foraging or HumanWork.Farming or HumanWork.Livestock => Food,
            HumanWork.Materials => Materials, HumanWork.Construction => Construction,
            _ => Math.Max(Food, Materials),
        };
    }

    internal class Building(Vector2I access)
    {
        internal Vector2I Access => access;
        internal int Tier { get; set; }
        internal bool Complete => Tier > 0;
    }

    internal sealed class Shelter(Vector2I access) : Building(access)
    {
        internal (HumanAgent First, HumanAgent Second)? Family { get; set; }
        internal int Beds => TierBeds[Tier];
        internal HumanInventory Stored { get; } = new(foodCapacity: 6, woodCapacity: 8, stoneCapacity: 4);
        internal bool Occupied { get; set; }
        internal bool NeedsMeal { get; set; }
    }

    internal sealed class Construction(Building building, ConstructionProfile profile)
    {
        internal const int RequiredStages = 2;
        internal Building Building => building;
        internal Vector2I Access => building.Access;
        internal int Tier { get; } = building.Tier + 1;
        internal Vector2I StageCost => Stages == 0 ? profile.Materials - FinalStageCost : FinalStageCost;
        internal Vector2I RemainingCost => Stages == 0 ? profile.Materials : FinalStageCost;
        internal Vector2I Spent => profile.Materials - RemainingCost;
        private Vector2I FinalStageCost => profile.Materials / RequiredStages;
        internal int Stages { get; set; }
        internal int FailedAttempts { get; set; }
        internal double? WaitingSince { get; set; }
        internal double RetryAfter { get; set; }
    }

    internal Vector2I FoundingSite => stockpile;
    internal Vector2I Stockpile => TownHall is { Complete: true } hall ? hall.Access : FoundingSite;
    internal List<Vector2I> Depots { get; } = [];
    internal int Radius { get; private set; } = VillageLayout.Radius;
    internal const double PlantingInterval = 3 * HumanLife.SecondsPerYear;
    [Historical(23)] internal double NextTreePlanting;
    [Historical(26)] internal double NextSurvey;
    [Historical(23)] internal double NextTreeSearch;

    internal bool NearForestEdge(Vector2I tile)
    {
        int distance = DistanceSquaredToCenter(tile);
        return distance > Radius * Radius && distance <= (Radius + 6) * (Radius + 6);
    }
    internal double NextDistrictSearch { get; set; }

    // Keep developed land in bounds through deaths, departures and mergers.
    internal void ExpandBoundary(int residents)
    {
        Radius = Math.Max(Radius, VillageLayout.Radius + Math.Min(4, residents / 50));
    }

    internal void AddDistrict(Vector2I center)
    {
        _centers.Add(center);
        Depots.Add(center);
    }
    internal bool IsStorage(Vector2I tile) => tile == Stockpile || Depots.Contains(tile);

    internal Vector2I NearestStorage(HumanAgent person) => NearestStorage(person.Motion.Position);

    internal Vector2I NearestStorage(Vector2 position)
    {
        var closest = Stockpile;
        foreach (var depot in Depots)
            if (position.DistanceSquaredTo(HumanMotion.Anchor(depot)) < position.DistanceSquaredTo(HumanMotion.Anchor(closest)))
                closest = depot;
        return closest;
    }

    internal double DistanceToStorage(HumanAgent person) =>
        person.Motion.Position.DistanceTo(HumanMotion.Anchor(NearestStorage(person)));

    internal int DistanceSquaredToCenter(Vector2I tile)
    {
        int distance = int.MaxValue;
        foreach (var center in _centers)
            distance = Math.Min(distance, (tile - center).LengthSquared());
        return distance;
    }
    internal HumanInventory Shared { get; } = new(Math.Max(12, FoodCapacity), Math.Max(24, WoodCapacity), Math.Max(12, StoneCapacity));
    // Don't block housing behind a smithy in a village that hasn't found ore.
    private bool HasSmithyOre => Shared.Forge?.StarterOre >= ConstructionProfiles.BlacksmithOre;
    internal bool CanPlanSmithy => TownHall is { Tier: >= 3 } && Smithy == null && Pending == null && HasSmithyOre;
    [field: Historical(24)] internal Building Smithy { get; private set; }
    internal bool PlanSmithy(Vector2I access)
    {
        if (!CanPlanSmithy) return false;
        Smithy = new(access);
        Pending = new(Smithy, ConstructionProfiles.Tier1Blacksmith);
        return true;
    }

    internal Building TownHall { get; private set; }
    internal List<Shelter> Homes { get; } = [];
    // The layout can request a resource be cleared, with lot/entrance work ahead
    // of road work. The agent still checks availability, capacity and reachability.
    internal Dictionary<Vector2I, (HumanResource Resource, int Priority)> Clearing { get; } = [];
    internal Construction Pending { get; private set; }
    internal int FarmPlotCount { get; set; }
    internal List<LivestockPasture> Pastures { get; } = [];
    internal int Beds => Homes.Sum(home => home.Beds);
    internal bool Specialization { get; set; } = true;
    internal bool IndependentFamily { get; set; }
    internal (HumanAgent First, HumanAgent Second)? FoundingCouple { get; set; }
    internal HashSet<HumanAgent> FoundersAfterMerger { get; } = [];
    internal HumanPriority Priority { get; private set; }
    internal HumanAgent Leader { get; private set; }
    internal double LeaderScore { get; private set; }
    internal double LastBirth { get; set; } = double.NegativeInfinity;
    internal double WorkRadius => Leader != null && Priority == HumanPriority.Safety ? 8 : 14;
    private bool NeedsSmithyOre(Construction project) =>
        project.Building == Smithy && project.Stages == Construction.RequiredStages - 1;
    internal bool CanAffordStage => Pending is { } project && CanAfford(Shared, project.StageCost)
        && (!NeedsSmithyOre(project) || HasSmithyOre);
    private Vector2I RemainingCost => Pending?.RemainingCost ?? Vector2I.Zero;
    internal Vector2I Shortfall => (RemainingCost - new Vector2I(Shared.Wood, Shared.Stone)).Max(Vector2I.Zero);

    private ConstructionProfile? NextHall
    {
        get
        {
            int tier = TownHall?.Tier ?? 0;
            return tier < ConstructionProfiles.TownHalls.Count ? ConstructionProfiles.TownHalls[tier] : null;
        }
    }

    internal bool CanPlanTownHall => TownHall == null && MeetsHallRequirements(ConstructionProfiles.TownHalls[0]);

    internal bool PlanTownHall(Vector2I access)
    {
        if (!CanPlanTownHall || access == Stockpile)
            return false;
        TownHall = new(access);
        Pending = new(TownHall, ConstructionProfiles.TownHalls[0]);
        return true;
    }

    // Keep a meal in reserve when expanding ahead of occupancy.
    private bool HasExpansionFood(int residents) =>
        Shared.Food >= Math.Min(Shared.FoodCapacity, residents + FoodReserve);

    internal bool CanExpandForFamily(int residents, bool requestMaterials = false) =>
        Pending == null && TownHall is { Complete: true }
        && residents >= 2 && Beds - residents < HumanFamilies.MaxBirthSize
        && HasExpansionFood(residents)
        && (requestMaterials || CanAfford(Shared, ConstructionProfiles.Houses[0].Materials));

    internal bool CanPlanShelter(int residents, bool forFamily = false, bool requestMaterials = false) => forFamily
        ? CanExpandForFamily(residents, requestMaterials)
        : TownHall is { Complete: true } && Pending == null && residents > 0
            && (Homes.Count == 0 || residents >= Beds || Homes.Count < (NextHall?.RequiredHouses ?? 0));

    internal bool PlanShelter(Vector2I access, int residents, bool forFamily = false, bool requestMaterials = false)
    {
        if (!CanPlanShelter(residents, forFamily, requestMaterials) || access == TownHall.Access
            || Homes.Any(home => home.Access == access))
            return false;
        var home = new Shelter(access);
        Homes.Add(home);
        Pending = new(home, ConstructionProfiles.Houses[0]);
        return true;
    }

    // A loft adds the same capacity as a starter house without using a new lot.
    internal bool PlanLoft(int residents)
    {
        if (Pending != null || TownHall?.Tier != ConstructionProfiles.TownHalls.Count
            || Beds - residents >= HumanFamilies.MaxBirthSize)
            return false;
        var home = Homes.FirstOrDefault(h => h.Tier == 3 && ProjectFor(h) == null);
        if (home == null) return false;
        Pending = new(home, ConstructionProfiles.Houses[home.Tier]);
        return true;
    }

    internal bool PlanUpgrade()
    {
        if (Pending != null || TownHall is not { Complete: true })
            return false;

        // Use an unlocked house upgrade before funding the next hall tier.
        var home = Homes.FirstOrDefault(home => home.Tier < TownHall.Tier && ProjectFor(home) == null);
        if (home != null)
            Pending = new(home, ConstructionProfiles.Houses[home.Tier]);
        else if (NextHall is { } profile && MeetsHallRequirements(profile))
            Pending = new(TownHall, profile);
        return Pending != null;
    }

    private bool HasRequiredHouses(ConstructionProfile profile) =>
        Homes.Count(home => home.Tier >= (TownHall?.Tier ?? 1)) >= profile.RequiredHouses;

    private bool MeetsHallRequirements(ConstructionProfile profile) =>
        Shared.Food >= profile.RequiredFood && HasRequiredHouses(profile);

    internal bool BuildStage(Construction project)
    {
        if (project == null || project != Pending || !CanAffordStage)
            return false;
        // Fit the forge at completion; an abandoned frame has no ore to refund.
        if (NeedsSmithyOre(project)) Shared.Forge.SpendStarterOre(ConstructionProfiles.BlacksmithOre);
        Shared.Wood -= project.StageCost.X;
        Shared.Stone -= project.StageCost.Y;
        project.FailedAttempts = 0;
        project.WaitingSince = null;
        if (++project.Stages == Construction.RequiredStages)
        {
            project.Building.Tier = project.Tier;
            if (project.Building == Smithy) Jobs.OpenSmithy();
            Pending = _inheritedProjects.TryDequeue(out var next) ? next : null;
        }
        return true;
    }

    internal Construction ProjectFor(Building home)
    {
        if (Pending?.Building == home)
            return Pending;
        foreach (var project in _inheritedProjects)
            if (project.Building == home)
                return project;
        foreach (var project in _deferredHomes)
            if (project.Building == home)
                return project;
        return null;
    }

    // Preserve the lot and paid construction stages. A blocked house must not
    // monopolize the village's work queue while another neighborhood can build.
    internal void ScheduleHomes(HumanEnvironment world)
    {
        if (Pending is { Building: Shelter } active)
        {
            if (CanAffordStage)
                active.WaitingSince ??= world.Time;
            else
                active.WaitingSince = null;
            if ((active.FailedAttempts >= FailedBuildLimit || world.Time - active.WaitingSince >= StallSeconds)
                && world.SiteOpen(active.Access, null))
            {
                active.FailedAttempts = 0;
                active.WaitingSince = null;
                active.RetryAfter = world.Time + RetrySeconds;
                _deferredHomes.Add(active);
                Pending = _inheritedProjects.TryDequeue(out var next) ? next : null;
            }
        }
        if (Pending != null) return;
        for (int i = 0; i < _deferredHomes.Count; i++)
        {
            var project = _deferredHomes[i];
            if (world.Time < project.RetryAfter) continue;
            if (!HasLocalBuilder(world, project.Access, Clearing.ContainsKey(project.Access)))
            {
                project.RetryAfter = world.Time + BuilderCheckSeconds;
                continue;
            }
            Pending = project;
            _deferredHomes.RemoveAt(i);
            return;
        }
    }

    internal bool HasLocalBuilder(HumanEnvironment world, Vector2I site, bool clearTree)
    {
        foreach (var worker in Residents)
        {
            if (worker.Life.Stage != HumanStage.Adult
                || worker.HasThreat || (worker.Motion.Tile - site).LengthSquared() > LocalBuildRange * LocalBuildRange)
                continue;
            var search = world.RentDecisionSearch(worker.Motion, avoidDanger: true);
            try
            {
                var reachable = search.Within(LocalBuildRange);
                if (reachable.Contains(site)) return true;
                if (clearTree)
                    foreach (var side in VillageLayout.Sides)
                        if (reachable.Contains(site + side)) return true;
            }
            finally
            {
                world.ReturnDecisionSearch(search);
            }
        }
        return false;
    }

    internal void Absorb(HumanVillage other, HumanAgent elected, double now)
    {
        // Retire the second hall, but keep local access to the combined inventory.
        _centers.AddRange(other._centers);
        Radius = Math.Max(Radius, other.Radius);
        NextTreePlanting = Math.Max(NextTreePlanting, other.NextTreePlanting);
        Depots.Add(other.Stockpile);
        Depots.AddRange(other.Depots);
        if (Smithy == null && other.Smithy != null)
        {
            Smithy = other.Smithy;
            if (Smithy.Complete) Jobs.OpenSmithy();
        }
        else if (other.Smithy != null) Depots.Add(other.Smithy.Access);
        var refund = Vector2I.Zero;
        if (other.Pending is { } project)
        {
            if (project.Building == other.TownHall || (project.Building == other.Smithy && Smithy != other.Smithy))
            {
                refund = project.Spent;
                other.Clearing.Remove(project.Access);
            }
            else if (Pending == null)
                Pending = project;
            else
                _inheritedProjects.Enqueue(project);
        }
        foreach (var queued in other._inheritedProjects)
            _inheritedProjects.Enqueue(queued);
        _deferredHomes.AddRange(other._deferredHomes);
        Shared.CombineStorage(other.Shared, refund.X, refund.Y);
        Homes.AddRange(other.Homes);
        Pastures.AddRange(other.Pastures);
        FarmPlotCount += other.FarmPlotCount;
        LastBirth = Math.Max(LastBirth, other.LastBirth);
        foreach (var (tile, request) in other.Clearing)
            Clearing[tile] = request;
        foreach (var (member, work) in other._completed)
            _completed[member] = _completed.GetValueOrDefault(member) + work;
        foreach (var (member, supplies) in other._contributions)
            _contributions[member] = _contributions.GetValueOrDefault(member) + supplies;

        // Preserve household commitments without treating every new resident as a founder.
        FoundersAfterMerger.UnionWith(other.FoundersAfterMerger);
        if (FoundingCouple is { } first)
            FoundersAfterMerger.UnionWith([first.First, first.Second]);
        if (other.FoundingCouple is { } second)
            FoundersAfterMerger.UnionWith([second.First, second.Second]);
        IndependentFamily = false;
        FoundingCouple = null;
        Leader = elected;
        _electedAt = now;
        other.Leader = null;
    }

    private static bool CanAfford(HumanInventory inventory, Vector2I cost) =>
        inventory.Wood >= cost.X && inventory.Stone >= cost.Y;

    internal void UpdatePriority(ReadOnlySpan<HumanAgent> members, double now)
    {
        bool shortOnFood = Shared.Food < Math.Min(members.Length, Shared.FoodCapacity);
        bool hasHomes = Homes.Exists(home => home.Complete);
        if (Homes.Count > 0)
        {
            foreach (var home in Homes)
                home.Occupied = home.NeedsMeal = false;
        }
        int waiting = 0;
        bool incumbentPresent = false;
        Priority = shortOnFood ? HumanPriority.FoodSecurity
            : RemainingCost != Vector2I.Zero ? HumanPriority.Construction : HumanPriority.Supplies;
        foreach (var member in members)
        {
            if (member == Leader) incumbentPresent = true;
            if (member.HasThreat)
                Priority = HumanPriority.Safety;
            if (member.Home is { Complete: true } home)
            {
                home.Occupied = true;
                if (home.Stored.Food == 0 && member.Inventory.Food == 0 && member.Needs.Hunger >= HouseholdHunger)
                {
                    home.NeedsMeal = true;
                    waiting++;
                }
            }
        }
        if (Specialization) Jobs.Review(members, hasHomes, shortOnFood, waiting, now);
        // During the election cooldown only the incumbent's live score affects work.
        // Still hold an immediate election if the leader left, aged out or lost health.
        if (incumbentPresent && now - _electedAt < 20 && Eligible(Leader))
        {
            LeaderScore = Score(Leader, members);
            return;
        }
        if (members == Residents) RebuildTrust();
        HumanAgent best = null;
        double bestScore = -1;
        bool incumbentEligible = false;
        foreach (var candidate in members)
        {
            if (!Eligible(candidate))
                continue;
            double score = Score(candidate, members);
            if (candidate == Leader)
            {
                incumbentEligible = true;
                LeaderScore = score;
            }
            if (best == null || Outranks(candidate, score, best, bestScore))
            {
                best = candidate;
                bestScore = score;
            }
        }
        if (!incumbentEligible)
        {
            Leader = null;
            LeaderScore = 0;
        }
        if (best != null && (Leader == null || (best != Leader && bestScore > LeaderScore + 0.08)))
        {
            Leader = best;
            LeaderScore = bestScore;
            _electedAt = now;
        }
    }

    private double Score(HumanAgent candidate, ReadOnlySpan<HumanAgent> members)
    {
        var supplies = _contributions.GetValueOrDefault(candidate);
        int relevant = Priority == HumanPriority.FoodSecurity ? supplies.X : supplies.X + supplies.Y;
        double trust = Trust(candidate, members);
        double endurance = candidate.Attributes.Endurance / 100.0;
        double stamina = endurance * candidate.Needs.Health * (1 - candidate.Needs.Fatigue);
        var metrics = new Vector4(Math.Min(relevant / 6f, 1), (float)trust,
            Math.Min(_completed.GetValueOrDefault(candidate) / 6f, 1), (float)stamina);
        double score = LeaderWeights[(int)Priority].Dot(metrics) + 0.10 * (candidate.Attributes.Leadership - 0.5);
        score += 0.06 * candidate.Traits.Bias(HumanTrait.Ambitious, HumanTrait.Content)
            + 0.05 * candidate.Traits.Bias(HumanTrait.Charismatic, HumanTrait.Awkward);
        return score;
    }

    private bool Outranks(HumanAgent candidate, double score, HumanAgent other, double otherScore)
    {
        bool tied = Mathf.IsEqualApprox(score, otherScore);
        if (!tied)
            return score > otherScore;
        int social = candidate.Attributes.Sociability.CompareTo(other.Attributes.Sociability);
        return social != 0 ? social > 0 : candidate.Id < other.Id;
    }

    internal double WorkPreference(HumanWork task)
    {
        if (Leader == null)
            return 1;
        double emphasis = 0.15 + 0.15 * Math.Clamp(LeaderScore, 0, 1);
        return Priority switch
        {
            HumanPriority.FoodSecurity when task is HumanWork.Foraging or HumanWork.Farming or HumanWork.Livestock or HumanWork.Hauling => 1 + emphasis,
            HumanPriority.Safety => task is HumanWork.Foraging or HumanWork.Farming or HumanWork.Livestock or HumanWork.Hauling ? 0.85 : 0.55,
            HumanPriority.Construction when task is HumanWork.Construction or HumanWork.Materials => 1 + emphasis,
            HumanPriority.Supplies when task is HumanWork.Materials or HumanWork.Hauling => 1 + 0.6 * emphasis,
            _ => 1,
        };
    }

    internal bool UseLocalPantries => Jobs.LargeVillage;
    internal int CentralReserve(int members) => UseLocalPantries
        ? (Math.Min(members, Shared.FoodCapacity) + 1) / 2
        : members + FoodReserve;

    internal int SpareProvisions(int members)
    {
        int reserve = CentralReserve(members);
        if (NextHall is { } next && HasRequiredHouses(next))
            reserve = Math.Max(reserve, next.RequiredFood);
        return Math.Max(0, Shared.Food - reserve);
    }

    internal Demand WorkDemand(int members)
    {
        int goal = Math.Min(Shared.FoodCapacity, Math.Max(members + FoodReserve, NextHall?.RequiredFood ?? 0));
        var remaining = RemainingCost;
        double food = Math.Clamp((double)(goal - Shared.Food) / Math.Max(1, goal), 0, 1);
        double wood = Math.Clamp(1 - (double)Shared.Wood / Math.Max(2, remaining.X), 0, 1);
        double stone = remaining.Y == 0 || Shared.Stone >= Shared.StoneCapacity ? 0
            : Math.Clamp(1 - (double)Shared.Stone / remaining.Y, 0, 1);
        return new(food, Math.Max(wood, stone), CanAffordStage ? 1 : 0);
    }

    internal bool WorkOpen(HumanWork work) => Jobs.Open(work);
    internal bool Claim(HumanWork work, HumanAgent agent) =>
        agent.Village == this && agent.Death == HumanDeath.None && agent.Life.Stage == HumanStage.Adult
        && Jobs.Claim(work, agent);
    internal void Release(HumanWork work, HumanAgent agent, bool completed)
    {
        if (!Jobs.Release(work, agent))
            return;
        if (completed)
            _completed[agent] = _completed.GetValueOrDefault(agent) + 1;
    }

    internal void RecordSupplies(HumanAgent agent, HumanTransfer transfer, int amount)
    {
        var contribution = transfer == HumanTransfer.DepositFood ? new Vector2I(amount, 0) : new Vector2I(0, amount);
        _contributions[agent] = _contributions.GetValueOrDefault(agent) + contribution;
    }

    internal IEnumerable<(HumanTransfer Transfer, double Score)> Transfers(HumanAgent agent, int members, bool caring)
    {
        // Exhausted residents can still pick up a nearby meal. Planning checks
        // the walking route and commit rechecks the stock on arrival.
        bool exhausted = agent.Needs.Fatigue >= 0.8;

        if (agent.HasThreat) yield break;
        if (exhausted && DistanceToStorage(agent) > NearbyFoodRange)

            yield break;
        var personal = agent.Inventory;
        double hunger = agent.Needs.Hunger;
        // Offer a partial load even to retired workers before the optional
        // meal pickup below. Essential food and rest still come first.
        if (agent.Life.Stage != HumanStage.Child && personal.Wood > 0
            && !(agent.Job == HumanWork.Materials && personal.Stone >= 3 && !personal.HasAxe && personal.Wood <= 2
                && !Jobs.HasWoodcutter)
            && Shortfall.X > 0 && Shared.HasWoodSpace(1) && hunger < 0.40 && agent.Needs.Fatigue < 0.55)
            yield return (HumanTransfer.DepositWood, 0.92);
        // Let slower residents pack a meal while passing a stocked depot.
        // Don't drain the village's central reserve for a future need.
        if (agent.Life.Stage != HumanStage.Adult && personal.Food == 0
            && hunger < 0.40 && Shared.Food > CentralReserve(members) && DistanceToStorage(agent) <= 2)
        {
            yield return (HumanTransfer.WithdrawFood, 0.54);
            yield break;
        }
        if (agent.Life.Stage == HumanStage.Child)
        {
            if (hunger >= 0.40
                && personal.Food == 0 && Shared.Food > 0)
                yield return (HumanTransfer.WithdrawFood, Math.Max(hunger, 0.55));
            yield break;
        }
        // Offer the store as soon as a hungry resident would set out to forage.
        double withdrawal = (exhausted || agent.Life.Stage == HumanStage.Elder) ? 0.40
            : Beds > 0 && members >= 2 && Shared.Food <= FoodReserve ? 0.65
            : UseLocalPantries ? 0.40 : 0.45;
        int careReserve = hunger >= 0.2 ? FoodReserve : 0;
        if (caring && personal.HasFoodSpace && personal.Food <= careReserve && Shared.Food > 0)
            yield return (HumanTransfer.WithdrawFood, 0.77);
        else if (hunger >= withdrawal && personal.Food == 0 && Shared.Food > 0)
        {
            double distance = DistanceToStorage(agent);
            yield return (HumanTransfer.WithdrawFood, hunger * Math.Clamp(1.06 - 0.02 * distance, 0.65, 1.06));
        }
        if (exhausted || hunger >= 0.75)
            yield break;
        if (!caring && personal.Food > FoodReserve && Shared.HasFoodSpace
            && (hunger < 0.40 || personal.Food > FoodReserve + 1))
            yield return (HumanTransfer.DepositFood, 0.44);
        if (agent.Life.Stage != HumanStage.Adult || hunger >= 0.40)
            yield break;
        if ((Shortfall.X == 0) && personal.Wood > AxeReserve(personal, members) && Shared.HasWoodSpace(1))
            yield return (HumanTransfer.DepositWood, personal.HasAxe && !personal.HasWoodSpace(HumanInventory.ChopYield)
                && Clearing.Count > 0 ? 0.70 : 0.46);
        if (personal.HasAxe && personal.Stone > 0 && Shared.Stone < Shared.StoneCapacity)
            yield return (HumanTransfer.DepositStone, 0.47);
        if (!personal.HasAxe && personal.Wood < 2 && Shared.Wood > 0
            && Shared.Wood > RemainingCost.X && personal.Stone >= 3)

            yield return (HumanTransfer.WithdrawWood, agent.Motion.Tile == Stockpile ? 0.62 : 0.48);
    }

    internal bool BuildingWoodPriority(int members) => Shortfall.X > 0 && (Homes.Count <= 1 || members >= 3);

    internal IEnumerable<HumanTransfer> HomeTransfers(HumanAgent agent, Shelter home, int members, bool caring)
    {
        var personal = agent.Inventory;
        var stored = home.Stored;
        double hunger = agent.Needs.Hunger;
        if (personal.HasFoodSpace && stored.Food > 0
            && ((caring && personal.Food <= FoodReserve) || (hunger >= 0.40 && personal.Food == 0)))
            yield return HumanTransfer.WithdrawFood;
        if (!caring && hunger < 0.65 && personal.Food > FoodReserve + 1 && stored.HasFoodSpace
            && Shared.Food >= Math.Min(Shared.FoodCapacity, members + FoodReserve))
            yield return HumanTransfer.DepositFood;
        if (agent.Life.Stage != HumanStage.Adult || hunger >= 0.45)
            yield break;
        if (personal.HasAxe)
        {
            // Put idle household supplies back into circulation via a real hauling trip.
            if (personal.Wood == 0 && stored.Wood > 0 && Shortfall.X > 0)
                yield return HumanTransfer.WithdrawWood;
            if (personal.Wood > 0 && stored.HasWoodSpace(1) && Shortfall.X == 0)
                yield return HumanTransfer.DepositWood;
            if (personal.Stone > 0 && stored.Stone < stored.StoneCapacity && Shortfall.Y == 0)
                yield return HumanTransfer.DepositStone;
        }
        else
        {
            if (personal.Wood < 2 && stored.Wood > 0)
                yield return HumanTransfer.WithdrawWood;
            if (personal.Stone < 3 && stored.Stone > 0)
                yield return HumanTransfer.WithdrawStone;
        }
    }

    internal static int TransferAtHome(HumanInventory personal, Shelter home, HumanTransfer operation,
        bool packMeal = false) => operation switch
    {
        HumanTransfer.DepositFood => -personal.GiveFood(home.Stored, FoodReserve + 1, personal.Food),
        HumanTransfer.WithdrawFood => home.Stored.GiveFood(personal, 0, packMeal && home.Stored.Food >= 3 ? 2 : 1),
        HumanTransfer.DepositWood => personal.GiveWood(home.Stored, 1) ? -1 : 0,
        HumanTransfer.WithdrawWood => home.Stored.GiveWood(personal, 1) ? 1 : 0,
        HumanTransfer.DepositStone => personal.GiveStone(home.Stored) ? -1 : 0,
        HumanTransfer.WithdrawStone => home.Stored.GiveStone(personal) ? 1 : 0,
        _ => 0,
    };

    private int AxeReserve(HumanInventory inventory, int members) =>
        inventory.HasAxe || (Shortfall.X > 0)
            || (BuildingWoodPriority(members) && inventory.Stone < 3) ? 0 : 2;

    // Prioritize the next stage, even if later stages need more supplies.
    internal bool PriorityDelivery(HumanTransfer transfer, HumanInventory inventory, int members)
    {
        if (transfer == HumanTransfer.DepositFood)
            return Shared.Food < members;
        if (Pending == null)
            return false;
        var needed = Pending.StageCost - new Vector2I(Shared.Wood, Shared.Stone);
        return transfer switch
        {
            HumanTransfer.DepositWood => needed.X > 0 && inventory.Wood - AxeReserve(inventory, members)
                >= 1,
            HumanTransfer.DepositStone => needed.Y > 0 && inventory.Stone >= needed.Y,
            _ => false,
        };
    }

    internal int Transfer(HumanAgent agent, HumanTransfer operation, int members)
    {
        var personal = agent.Inventory;
        if (operation == HumanTransfer.WithdrawFood)
        {
            // A second portion must leave the central reserve intact. Adults
            // also leave supplies for the next hall unless storage is full.
            bool extra = agent.PackMeal && Shared.Food >= CentralReserve(members) + 2
                && (agent.Life.Stage != HumanStage.Adult || !Shared.HasFoodSpace || SpareProvisions(members) >= 2);
            return Shared.GiveFood(personal, 0, extra ? 2 : 1);
        }
        return operation switch
        {
            HumanTransfer.DepositFood => -personal.GiveFood(Shared, FoodReserve, personal.Food),
            HumanTransfer.DepositStone => personal.GiveStone(Shared) ? -1 : 0,
            HumanTransfer.WithdrawWood => Shared.GiveWood(personal, 1) ? 1 : 0,
            HumanTransfer.DepositWood => DepositWood(personal, members),
            _ => 0,
        };
    }

    private int DepositWood(HumanInventory personal, int members)
    {
        int surplus = personal.Wood - AxeReserve(personal, members);
        int wanted = Math.Max(1, Shortfall.X);
        if (personal.HasAxe && !personal.HasWoodSpace(HumanInventory.ChopYield) && Clearing.Count > 0)
            wanted = surplus;
        int amount = Math.Min(wanted, Math.Min(surplus, Shared.WoodCapacity - Shared.Wood));
        return personal.GiveWood(Shared, amount) ? -amount : 0;
    }
}
