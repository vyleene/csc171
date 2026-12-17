using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Kinfield.Simulation;
using Kind = Kinfield.People.HumanActionKind;
using T = Kinfield.People.HumanTrait;

namespace Kinfield.People;

internal sealed partial class HumanAgent
{
    private static readonly Vector2I[] Cardinal = [Vector2I.Left, Vector2I.Right, Vector2I.Up, Vector2I.Down];

    private double FightReach => Inventory.Weapon switch { Weapon.Bow => 4, Weapon.Spear => 2.5, _ => 1.5 };

    internal bool CanReachStorage(HumanVillage group, int range)
    {
        var search = _world.RentDecisionSearch(Motion, avoidDanger: true);
        try
        {
            var reachable = search.Within(range);
            if (reachable.Contains(group.Stockpile)) return true;
            foreach (var depot in group.Depots)
                if (reachable.Contains(depot)) return true;
            return false;
        }
        finally
        {
            _world.ReturnDecisionSearch(search);
        }
    }

    private double DefenseThreshold()
    {
        if (Traits.Has(T.SelfPreserving)) return 0.85;
        double threshold = Traits.Has(T.Fearless) ? 0.55 : 0.65;
        if (!Traits.Has(T.Protective)) return threshold;
        _world.FindNearby(Motion.Position, 4, _neighbors, ordered: false);
        foreach (var other in _neighbors)
            if (other != this && (other.Life.Stage == HumanStage.Child
                || (Village != null && other.Village == Village && other.Needs.Health < 0.65)))
                return threshold - 0.10;
        return threshold;
    }

    private HumanSighting? FightTarget()
    {
        if (!CanDefend)
            return null;

        HumanSighting? nearest = null;
        float distance = float.PositiveInfinity;
        foreach (var threat in _threats)
        {
            float candidate = Motion.Position.DistanceSquaredTo(threat.Position);
            // Don't turn a passing animal into a ranged kill. Hold fire until
            // it commits to a pursuit or enters immediate striking distance.
            if (!threat.PursuingHuman && candidate > 1.5 * 1.5) continue;
            if (candidate < distance && Motion.CanContact(Motion.Position, threat.Position, FightReach))
            {
                nearest = threat;
                distance = candidate;
            }
        }
        return nearest;
    }

    private void AddEscape(List<Plan> options, HumanReachability search)
    {
        if (FightTarget() is { } opponent)
        {
            options.Add(new(Kind.Fight, Motion.Tile, 1, 1) { Opponent = opponent.Id });
            return;
        }

        if (TryAssist(options, search)) return;

        var best = Motion.Tile;
        double clearance = Clearance(Motion.Position);
        // Maximizing distance alone can send a tired resident back and forth
        // between predators. Prefer a clear landing closer to shelter.
        bool seekShelter = Village != null
            && (Memory.Shaken || Life.Stage != HumanStage.Adult || Needs.Hunger >= GatherAt || Needs.Fatigue >= RestAt);
        var shelter = Motion.Tile;
        int homeDistance = seekShelter ? Village.DistanceSquaredToCenter(shelter) : 0;
        foreach (var tile in search.Within(6)[1..])
        {
            double candidate = Clearance(HumanMotion.Anchor(tile));
            if (seekShelter && candidate > HumanEnvironment.ThreatSightRadius * HumanEnvironment.ThreatSightRadius
                && Motion.IsSafe(tile))
            {
                int distance = Village.DistanceSquaredToCenter(tile);
                if (distance < homeDistance)
                {
                    shelter = tile;
                    homeDistance = distance;
                }
            }
            if (candidate <= clearance)
                continue;
            best = tile;
            clearance = candidate;
        }
        if (shelter != Motion.Tile) best = shelter;
        if (best != Motion.Tile)
            options.Add(new(Kind.Flee, best, 1));

        double Clearance(Vector2 point)
        {
            double nearest = double.PositiveInfinity;
            foreach (var threat in _threats)
                nearest = Math.Min(nearest, point.DistanceSquaredTo(threat.Position));
            return nearest;
        }
    }

    private void AddNormalOptions(List<Plan> options, HumanReachability search)
    {
        if (Needs.SeekRelief && Needs.Hunger < Urgent)
        {
            if (ThermalRate == 0)
            {
                options.Add(new(Kind.Rest, Motion.Tile, 1, 2));
                return;
            }
            if (Home is { Complete: true } shelter && Village != null && ResourceOpen(shelter.Access)
                && search.Within(8).Contains(shelter.Access))
            {
                options.Add(new(Kind.ShelterRest, shelter.Access, 1) { Group = Village, Home = shelter });
                return;
            }
            foreach (var cell in search.Within(10)[1..])
            {
                if (_world.ClimateAt(cell).ThermalRate != 0 || !RoamTargetOpen(cell)
                    || !SafeDestination(cell) || _world.HasTraffic(cell, this)) continue;
                options.Add(new(Kind.Roam, cell, 1));
                return;
            }
        }
        // Recover before discretionary work. Hunger and threats always break this routine.
        if (Needs.NeedsRest && Needs.Hunger < GatherAt)
        {
            if (Home is { Complete: true } home && Village != null && ResourceOpen(home.Access)
                && search.Within(8).Contains(home.Access))
                options.Add(new(Kind.ShelterRest, home.Access, 1) { Group = Village, Home = home });
            else
                options.Add(new(Kind.Rest, Motion.Tile, 1, 3));
            return;
        }
        if (Memory.Away && Village != null && Life.Stage == HumanStage.Adult && TryReturnFromJourney(options, search))
            return;
        var guardian = FindGuardian();
        AddRoutine(options, search, guardian);
        var group = Village;
        int members = 0;
        if (group != null)
        {
            members = group.Residents.Length;
            group.UpdatePriority(group.Residents, _world.Time);
        }
        bool work = group is { Specialization: true } && Life.Stage == HumanStage.Adult
            && Needs.Hunger < GatherAt && Needs.Fatigue < RestAt
            && group.DistanceToStorage(this) <= group.WorkRadius;
        var demand = work ? group.WorkDemand(members) : default;
        bool volunteerFood = work && demand.Food > 0
            && Inventory.HasFoodSpace && Inventory.Food <= HumanVillage.FoodReserve;
        bool forage = volunteerFood && group.WorkOpen(HumanWork.Foraging);
        var shortage = group != null && (work || !group.Specialization) ? group.Shortfall : Vector2I.Zero;
        int firstTask = options.Count;
        AddResources(options, search, guardian, forage, shortage);
        bool caring = group != null && HasHungryDependent();
        if (group != null)
        {
            AddVillage(options, search, group, members, caring);
            bool continueFarming = work && Job == HumanWork.Farming
                && (group.Jobs.LargeVillage || Inventory.Food > HumanVillage.FoodReserve);
            bool farm = (volunteerFood || continueFarming) && group.WorkOpen(HumanWork.Farming);
            bool livestock = work && group.WorkOpen(HumanWork.Livestock);
            AddFarming(options, search, group, farm, maintainOnly: farm && demand.Food == 0);
            AddLivestock(options, search, group, volunteerFood && livestock, livestock);
            if (!caring) PreferNearbyFood(options, group, members);
        }
        AddHunt(options, search, forage);
        if (work)
        {
            WeighWork(options, group, demand, members, firstTask);
            if (Job != null)
            {
                AddTreatment(options, search, group);
                if (!caring) AddProvisions(options, search, group, members);
            }
        }

        if (group != null && Life.Stage == HumanStage.Adult && Needs.Hunger < GatherAt && Needs.Fatigue < RestAt)
            AddGear(options, search, group);

        AddFieldPreferences(options, search, firstTask);
        int endTask = options.Count;
        bool priorityHandoff = AddFoodOffers(options, search);
        // Apply preferences once to both personal and village motivation. Keep
        // discretionary tasks below a dependent or emergency handoff.
        if (Needs.Hunger < Urgent && Needs.Fatigue < Urgent)
        {
            WeighTraitPreferences(options, firstTask, endTask);
            for (int i = firstTask; i < endTask; i++)
            {
                var task = options[i];
                task.Score *= Attributes.Preference(task.Kind);
                if (priorityHandoff && Needs.Hunger < GatherAt && Needs.Fatigue < RestAt)
                    task.Score = Math.Min(task.Score, 0.79);
            }
        }

        bool needsHelp = (Life.Stage != HumanStage.Adult || Needs.Fatigue >= RestAt);
        double foodPriority = needsHelp ? 0.45 : HumanVillage.HouseholdHunger;
        if (Needs.Hunger >= foodPriority && options.Any(UrgentFood))
        {
            for (int index = 0; index < options.Count; index++)
            {
                var plan = options[index];
                double score = plan.Kind switch
                {
                    Kind.Eat => 0.86 + 0.13 * Needs.Hunger,
                    Kind.StockpileWithdraw or Kind.HomeWithdraw when needsHelp && plan.Transfer == HumanTransfer.WithdrawFood
                        && Motion.Tile.DistanceTo(plan.Target) <= HumanVillage.NearbyFoodRange =>
                        0.86 + 0.13 * Needs.Hunger,
                    Kind.StockpileWithdraw or Kind.HomeWithdraw when plan.Transfer == HumanTransfer.WithdrawFood =>
                        (plan.Target == Motion.Tile ? 0.84 : 0.80) + 0.17 * Needs.Hunger,
                    Kind.Gather or Kind.Harvest or Kind.HarvestLivestock or Kind.CollectEggs or Kind.MilkCow =>
                        0.81 + 0.17 * Needs.Hunger,
                    _ => Math.Clamp(plan.Score, 0, 1) * 0.75,
                };
                // Avoid walking past ready crops or stored meals for distant
                // forage. Even the longest food trip still beats optional work.
                if (UrgentFood(plan) && plan.Target != Motion.Tile)
                    score -= Math.Min(0.15, 0.01 * Motion.Tile.DistanceTo(plan.Target));
                plan.Score = score;
            }
        }
    }

    // Read the existing outcome log once per decision. A failed plan affects
    // the next choice, not every frame, and never bypasses a claim or a need.
    private void WeighTraitPreferences(List<Plan> options, int first, int end)
    {
        if (first == end || Needs.Hunger >= GatherAt || Needs.Fatigue >= RestAt || Traits == T.None) return;
        Kind? successful = null;
        HumanOutcome? last = null;
        foreach (var outcome in Memory.Outcomes)
        {
            if (Memory.Now - outcome.EndedAt > 36 || outcome.Action is Kind.Idle or Kind.Roam
                or Kind.Flee or Kind.Fight or Kind.Rest or Kind.ShelterRest or Kind.Eat) continue;
            last = outcome;
            if (outcome.Status == HumanActionStatus.Success) successful = outcome.Action;
        }

        int company = Traits.Bias(T.Cooperative, T.Independent);
        double willingness = 1 + 0.15 * Traits.Bias(T.Diligent, T.Lazy);
        if (last is { Status: HumanActionStatus.Failure })
            willingness += 0.18 * Traits.Bias(T.Optimistic, T.Pessimistic);
        if (Traits.Has(T.Calm) && (Needs.Hunger > 0.30 || Needs.Fatigue > 0.40)) willingness += 0.10;

        for (int i = first; i < end; i++)
        {
            var plan = options[i];
            var kind = plan.Kind;
            if (plan.PriorityDelivery || kind is Kind.Eat or Kind.Rest or Kind.ShelterRest
                or Kind.StockpileWithdraw or Kind.HomeWithdraw or Kind.TreatWounds) continue;
            double bias = willingness;
            bool routine = kind is Kind.Gather or Kind.GatherWood or Kind.GatherStone or Kind.Chop or Kind.Harvest;
            bool complex = kind is Kind.BuildStructure or Kind.BuildPasture or Kind.CraftAxe;
            if (complex || routine)
                bias += (complex ? 1 : -1) * (0.13 * Traits.Bias(T.Ambitious, T.Content)
                    - (Traits.Has(T.SimpleMinded) ? 0.18 : 0));
            if (kind is Kind.Plant or Kind.PlantTree or Kind.Till or Kind.Water or Kind.Weed or Kind.StockPantry)
                bias += 0.20 * Traits.Bias(T.Strategic, T.Impulsive);
            if (routine && Traits.Has(T.Impulsive)) bias += 0.12;
            if (kind == Kind.StockpileDeposit) bias += 0.18 * Traits.Bias(T.Generous, T.Greedy);
            if (kind == successful) bias += 0.16 * Traits.Bias(T.Focused, T.Distractible);
            if (last is { Status: HumanActionStatus.Cancelled } interrupted && interrupted.Action == kind)
                bias += 0.25 * Traits.Bias(T.Rigid, T.Adaptable);
            if (last is { Status: HumanActionStatus.Failure } failed)
            {
                if (failed.Action == kind) bias += 0.22 * Traits.Bias(T.Persistent, T.EasilyDiscouraged);
                else if (Traits.Has(T.Creative)) bias += 0.20;
                if (kind == successful && Traits.Has(T.Conventional)) bias += 0.20;
            }
            bias += 0.015 * Math.Min(12, Motion.Tile.DistanceTo(plan.Target)) * Traits.Bias(T.Patient, T.Impatient);
            if (company != 0 && !IsFieldWork(kind))
            {
                _world.FindNearby(HumanMotion.Anchor(plan.Target), 3, _neighbors, ordered: false);
                bool shared = _neighbors.Count > 1 || (_neighbors.Count == 1 && _neighbors[0] != this);
                bias += (shared ? 0.15 : -0.10) * company;
            }
            plan.Score *= Math.Clamp(bias, 0.5, 1.6);
        }
    }

    private static bool UrgentFood(Plan option) => option.Kind is Kind.Gather or Kind.Eat or Kind.Harvest or Kind.HarvestLivestock
        or Kind.CollectEggs or Kind.MilkCow || option.Transfer == HumanTransfer.WithdrawFood;

    private void AddRoutine(List<Plan> options, HumanReachability search, HumanAgent guardian)
    {
        if (Needs.Fatigue >= RestAt + 0.06 * Traits.Bias(T.Calm, T.Anxious))
            options.Add(new(Kind.Rest, Motion.Tile, Needs.Fatigue, 3));
        if (guardian != null)
        {
            const double reach = 1.45 * 1.45;
            var target = Motion.Tile;
            double best = Motion.Position.DistanceSquaredTo(guardian.Motion.Position);
            if (best <= reach)
                return;
            foreach (var cell in search.Within(8)[1..])
            {
                double distance = HumanMotion.Anchor(cell).DistanceSquaredTo(guardian.Motion.Position);
                if (distance >= best || _world.HasTraffic(cell, this) || Memory.IsBlocked(cell))
                    continue;
                target = cell;
                best = distance;
                if (distance <= reach)
                    break;
            }
            if (target != Motion.Tile)
                options.Add(new(Kind.FollowGuardian, target, 0.47));
            return;
        }

        bool leisure = Needs.Hunger < GatherAt;
        if (leisure)
            AddPartnerVisit(options, search);
        bool explore = leisure && Traits.Has(T.Adventurous);
        bool stayClose = leisure && Traits.Has(T.Homebody);
        int steps = explore ? 20 : stayClose ? 5 : Needs.Hunger >= 0.70 ? 8 : 16;
        if (leisure && !explore && FamilyHome is { } visit && Motion.Position.DistanceSquaredTo(HumanMotion.Anchor(visit)) > 4)
        {
            foreach (var cell in search.Within(stayClose ? 5 : 18)[1..])
            {
                if (HumanMotion.Anchor(cell).DistanceSquaredTo(HumanMotion.Anchor(visit)) > 4
                    || !RoamTargetOpen(cell) || _world.HasTraffic(cell, this))
                    continue;
                options.Add(new(Kind.Roam, cell, 0.62));
                break;
            }
        }
        var cells = search.Within(steps)[1..];
        Vector2I? roam = null;
        if (leisure && !explore && Village is { } group)
        {
            var home = stayClose && Home is { Complete: true } assigned ? assigned.Access
                : group.Homes.FirstOrDefault(site => site.Complete)?.Access ?? group.Stockpile;
            double best = Motion.Position.DistanceSquaredTo(HumanMotion.Anchor(home));
            // At most 13 grid points lie within two tiles of an entrance.
            Span<Vector2I> local = stackalloc Vector2I[13];
            int count = 0;
            foreach (var cell in cells)
            {
                if (!RoamTargetOpen(cell) || _world.HasTraffic(cell, this))
                    continue;
                double distance = (cell - home).LengthSquared();
                if (distance <= (stayClose ? 2 : 4))
                    local[count++] = cell;
                if (distance < best)
                {
                    best = distance;
                    roam = cell;
                }
            }
            if (count > 0)
                roam = RoamTarget(local[..count]);
        }
        roam ??= RoamTarget(cells);
        if (roam is { } targetTile)
        {
            double curiosity = Needs.Hunger < Urgent ? Attributes.Preference(Kind.Roam) : 1;
            if (leisure && Traits.Has(T.Lazy)) curiosity *= 1.15;
            options.Add(new(Kind.Roam, targetTile, 0.28 * curiosity * (1 - Needs.Fatigue)));
        }
    }

    private Vector2I? RoamTarget(ReadOnlySpan<Vector2I> cells)
    {
        if (cells.IsEmpty)
            return null;
        var pool = ArrayPool<(Vector2I Cell, double Score)>.Shared;
        var buffer = pool.Rent(cells.Length);
        try
        {
            return RankRoamTargets(cells, buffer);
        }
        finally
        {
            pool.Return(buffer);
        }
    }

    private Vector2I? RankRoamTargets(ReadOnlySpan<Vector2I> cells, Span<(Vector2I Cell, double Score)> ranked)
    {
        int used = 0;
        double best = double.NegativeInfinity;
        var position = Motion.Position;
        foreach (var cell in cells)
        {
            if (!RoamTargetOpen(cell))
                continue;
            var point = HumanMotion.Anchor(cell);
            var offset = point - position;
            double score = offset.Length() + 4 * offset.Normalized().Dot(_roamHeading);
            int recent = _recentSectors.IndexOf(HumanMotion.Cell(point / 5));
            if (recent >= 0)
                score -= (8.0 + 12 * Traits.Bias(T.Inquisitive, T.Uncurious)) * (recent + 1) / _recentSectors.Count;
            if (_world.HasTraffic(cell, this))
                score -= 6;
            best = Math.Max(best, score);
            if (score >= best - 1)
                ranked[used++] = (cell, score);
        }
        int count = 0;
        foreach (var candidate in ranked[..used])
            if (candidate.Score >= best - 1)
                ranked[count++] = candidate;
        return count == 0 ? null : ranked[_random.Next(count)].Cell;
    }

    private bool RoamTargetOpen(Vector2I cell) => !_world.HasRoamTarget(cell) && !Memory.IsBlocked(cell);

    private bool SafeDestination(Vector2I cell) => Motion.IsSafe(cell) && !Memory.IsBlocked(cell);
    private bool ResourceOpen(Vector2I cell) => SafeDestination(cell) && _world.SiteOpen(cell, this);

    private bool ObserveResource(HumanResource resource, Vector2I cell)
    {
        bool available = _world.HasResource(resource, cell);
        Memory.Observe(resource, cell, available);
        return available;
    }

    private void AddResources(List<Plan> options, HumanReachability search, HumanAgent guardian,
        bool volunteerFood, Vector2I shortage)
    {
        double hunger = Needs.Hunger;
        if (Inventory.Food > 0 && hunger >= EatAt)
            options.Add(new(Kind.Eat, Motion.Tile, hunger, 1.5));
        bool seekFood = volunteerFood || (hunger >= GatherAt
            && Inventory.Food == 0
            && (guardian == null || hunger >= Urgent));
        bool canWork = Life.Stage == HumanStage.Adult && hunger < GatherAt && Needs.Fatigue < RestAt;
        var shared = Village?.Shared;
        // A full materials crew still leaves personal tool-making and explicit
        // clearing requests available. Don't start another unclaimed supply run.
        bool supply = Job == null || !Village.Specialization || Village.WorkOpen(HumanWork.Materials);
        bool needWood = supply && (shared == null || (shared.HasWoodSpace(1) && (shortage.X > 0 || shared.Wood < 2)));
        bool canGatherMaterials = canWork && _world.CanGatherMaterials(this);
        if (canWork && Village is { } village && _world.Time >= village.NextTreePlanting
            && _world.Time >= village.NextTreeSearch)
            AddTreePlanting(options, search, village);
        bool seekTree = canGatherMaterials && needWood
            && Inventory.HasAxe && Inventory.HasWoodSpace(HumanInventory.ChopYield);
        double foodFloor = Village is { Beds: > 0 } && shared.Food < HumanVillage.FoodReserve ? 0.44 : 0.18;
        if (seekFood && Inventory.CanStoreFood(_world.Food.Forage))
            FindResource(HumanResource.Food, Kind.Gather, 0.85 * (volunteerFood ? Math.Max(hunger, foodFloor) : hunger));
        if (canWork && Inventory.CanCraft)
            options.Add(new(Kind.CraftAxe, Motion.Tile, 0.5, 1));
        if (canGatherMaterials)
        {
            var recipe = Recipe;
            if (Inventory.Wood < recipe.Wood)
                FindResource(HumanResource.Wood, Kind.GatherWood, 0.65);
            else if (Inventory.HasWoodSpace(1)
                && ((!Inventory.HasAxe && Inventory.Wood < 2) || (shortage.X > 0 && needWood)))
                FindResource(HumanResource.Wood, Kind.GatherWood, 0.4);
            if (Inventory.Stone < recipe.Stone)
                FindResource(HumanResource.Stone, Kind.GatherStone, 0.65);
            else if (Inventory.Stone < Inventory.StoneCapacity
                && (!Inventory.HasAxe || (supply && shortage.Y > 0 && shared.Stone < shared.StoneCapacity)))
                FindResource(HumanResource.Stone, Kind.GatherStone, 0.39);
        }
        if (seekTree)
        {
            int trees = 0;
            foreach (var stand in search.Within(ResourceRange))
            {
                if (_world.HasTraffic(stand, this) || Memory.IsBlocked(stand))
                    continue;
                foreach (var offset in Cardinal)
                {
                    var tree = stand + offset;
                    if (!ResourceOpen(tree) || !_world.HasResource(HumanResource.Tree, tree))
                        continue;
                    options.Add(new(Kind.Chop, stand, 0.42, 16.0 / 12) { Site = tree });
                    if (++trees >= 3 || !ChooseCompany) return;
                    break;
                }
            }
        }

        void FindResource(HumanResource resource, Kind action, double score)
        {
            int range = ResourceRange;
            var local = search.Within(range);
            if (_resume is { } goal && goal.Kind == resource && Memory.Now <= goal.Until && ResourceOpen(goal.Tile))
            {
                var stand = FindStand(local, goal.Tile);
                if (stand is { } nearby && ObserveResource(resource, goal.Tile))
                {
                    Add(nearby, goal.Tile);
                    return;
                }
                if (stand == null && Memory.Remembers(resource, goal.Tile)
                    && FindStand(search.Within(26), goal.Tile) is { } distant)
                {
                    Add(distant, goal.Tile);
                    return;
                }
                local = search.Within(range);
            }
            int alternatives = 0;
            foreach (var cell in local)
            {
                if (ResourceOpen(cell) && ObserveResource(resource, cell))
                {
                    Add(cell, cell);
                    if (++alternatives >= 3 || !ChooseCompany) return;
                    continue;
                }
                if (resource != HumanResource.Stone)
                    continue;
                foreach (var offset in Cardinal)
                {
                    var rock = cell + offset;
                    if (!_world.Walkable(rock) && ResourceOpen(rock) && ObserveResource(resource, rock))
                    {
                        Add(cell, rock);
                        if (++alternatives >= 3 || !ChooseCompany) return;
                        break;
                    }
                }
            }
            if (alternatives != 0) return;
            var remembered = Memory.Remembered(resource, Motion.Tile, 26).Where(ResourceOpen).ToHashSet();
            if (remembered.Count == 0)
                return;
            foreach (var cell in search.Within(26))
            {
                if (remembered.Contains(cell))
                {
                    Add(cell, cell);
                    return;
                }
                if (resource != HumanResource.Stone)
                    continue;
                foreach (var offset in Cardinal)
                {
                    var rock = cell + offset;
                    if (!_world.Walkable(rock) && remembered.Contains(rock))
                    {
                        Add(cell, rock);
                        return;
                    }
                }
            }
            if (!Motion.HasAvoidance)
                foreach (var cell in remembered)
                    Memory.Block(cell);

            Vector2I? FindStand(ReadOnlySpan<Vector2I> cells, Vector2I site)
            {
                if (cells.Contains(site))
                    return site;
                if (resource == HumanResource.Stone && !_world.Walkable(site))
                    foreach (var cell in cells)
                        if (Math.Abs(cell.X - site.X) + Math.Abs(cell.Y - site.Y) == 1)
                            return cell;
                return null;
            }

            void Add(Vector2I stand, Vector2I site) => options.Add(new(action, stand, score, 1.6) { Site = site });
        }
    }

    private void AddTreePlanting(List<Plan> options, HumanReachability search, HumanVillage village)
    {
        double aptitude = Attributes.Aptitude(HumanWork.Farming)
            + 10 * Traits.Bias(T.Diligent, T.Lazy) + 10 * Traits.Bias(T.Strategic, T.Impulsive);
        if (aptitude < 45) return;

        // Only qualified residents spend the village's shared search budget.
        village.NextTreeSearch = _world.Time + 2;
        foreach (var resident in village.Residents)
            if (resident.Action == Kind.PlantTree) return;
        foreach (var stand in search.Within(20))
        {
            if (Memory.IsBlocked(stand) || _world.HasTraffic(stand, this)) continue;
            foreach (var side in Cardinal)
            {
                var site = stand + side;
                if (!village.NearForestEdge(site) || !_world.CanPlantTree(site) || !SafeDestination(site))
                    continue;
                options.Add(new(Kind.PlantTree, stand, 0.45 + aptitude / 250, 1.6) { Site = site, Group = village });
                return;
            }
        }
    }

    private void AddHunt(List<Plan> options, HumanReachability search, bool volunteerFood)
    {
        if (Life.Stage != HumanStage.Adult || (Needs.HP.SeriouslyInjured && Needs.Hunger < Urgent)
            || Memory.Shaken || Memory.Now < _huntRetryAt || Needs.Fatigue >= RestAt || !Inventory.HasFoodSpace
            || (!volunteerFood && (Needs.Hunger < 0.62 || Inventory.Food > 0)))
            return;
        bool forage = options.Exists(option => option.Kind == Kind.Gather);
        bool preserveHerd = Needs.Hunger < Urgent
            && options.Exists(option => option.Kind is Kind.TameLivestock or Kind.BuildPasture);
        // Rank only reachable, unclaimed prey that fit in the hunter's inventory.
        // Keep every candidate in the best class for distance and company scoring.
        int firstHunt = options.Count, bestRank = 0;
        double range = (InForest ? 4 : 6) + (Effective(Gene.Perception) - 50) / 50.0
            + Traits.Bias(T.Observant, T.Oblivious);
        bool tracker = Job == HumanWork.Foraging && Inventory.Weapon != Weapon.None && Needs.Hunger < 0.65;
        foreach (var prey in _world.Prey(Motion.Position))
        {
            double distance = Motion.Position.DistanceTo(prey.Position);
            bool tracks = tracker && prey.Species is AnimalSpecies.Doe or AnimalSpecies.Stag or AnimalSpecies.Gazelle;
            double sight = tracks ? range + 14 + Attributes.Memory / 12.0 : range;
            if (distance > sight || !Inventory.CanStoreFood(prey.FoodUnits)) continue;
            int rank = prey.Species switch
            {
                AnimalSpecies.Doe or AnimalSpecies.Stag or AnimalSpecies.Gazelle => 3,
                { } species when LivestockPasture.Supports(species) => 1,
                _ => 2,
            };
            if (rank < bestRank || (rank == 1 && preserveHerd)
                || !_world.PreyOpen(prey.Id) || (!Motion.CanContact(Motion.Position, prey.Position, FightReach) && Approach(prey.Position, search, FightReach, tracks ? 32 : 7) == null))
                continue;
            if (rank > bestRank)
            {
                options.RemoveRange(firstHunt, options.Count - firstHunt);
                bestRank = rank;
            }
            double effort = Math.Clamp(0.55 * distance / sight + 0.25 * Needs.Fatigue, 0, 1);
            double motivation = volunteerFood ? Math.Max(Needs.Hunger, 0.25) : Needs.Hunger;
            double preference = forage && prey.FoodUnits <= _world.Food.Forage ? 0.30 : 1;
            if (rank == 1 && Needs.Hunger < Urgent) preference *= 0.4;
            // A full deer can supply most of a pack. Give a tracked herd a
            // meaningful advantage over a nearby two-meal forage patch.
            if (tracks) motivation = Math.Max(motivation, 0.52);
            double value = 1 + (prey.FoodUnits - 1) * 0.10;
            options.Add(new(Kind.Hunt, HumanMotion.Cell(prey.Position), 0.85 * motivation * (1 - effort) * preference * value)
            {
                Prey = prey.Id,
            });
        }
    }

    private Vector2I? Approach(Vector2 prey, HumanReachability search, double reach = 1.5, int limit = 7)
    {
        foreach (var cell in search.Within(limit))
            if (Motion.CanContact(HumanMotion.Anchor(cell), prey, reach))
                return cell;
        return null;
    }

    private static int Members(HumanVillage group) => group.Residents.Length;

    private void AddVillage(List<Plan> options, HumanReachability search,
        HumanVillage group, int members, bool caring)
    {
        var storage = group.NearestStorage(this);
        if (SafeDestination(storage))
        {
            foreach (var (transfer, score) in group.Transfers(this, members, caring))
            {
                bool withdraw = transfer is HumanTransfer.WithdrawFood or HumanTransfer.WithdrawWood;
                // Food trips and parallel wood deliveries need no exclusive lock.
                // Commit rechecks stock and capacity when each carrier arrives.
                bool pickup = transfer == HumanTransfer.WithdrawFood;
                bool sharedAccess = pickup || (group.UseLocalPantries && transfer == HumanTransfer.DepositFood)
                    || (transfer == HumanTransfer.DepositWood && group.Shortfall.X > 0);
                if (pickup)
                {
                    if (Needs.Fatigue >= Urgent && !search.Within(HumanVillage.NearbyFoodRange).Contains(storage)) continue;
                    if (Life.Stage != HumanStage.Adult && Needs.Hunger < GatherAt && !search.Within(2).Contains(storage)) continue;
                }
                if (!sharedAccess && !_world.SiteOpen(storage, this)) continue;
                options.Add(new(withdraw ? Kind.StockpileWithdraw : Kind.StockpileDeposit, storage, score, 16.0 / 12)
                {
                    Transfer = transfer, Group = group, Site = sharedAccess ? null : storage,
                });
            }
        }
        var clearing = Life.Stage == HumanStage.Adult && Needs.Hunger < GatherAt && Needs.Fatigue < 0.45
            ? FindClearing(group, search) : null;
        if (clearing != null)
            options.Add(clearing);
        else if (group.Pending is { } pending && !group.Clearing.ContainsKey(pending.Access)
            && group.CanAffordStage && ResourceOpen(pending.Access)
            && Life.Stage == HumanStage.Adult && Needs.Hunger < GatherAt && Needs.Fatigue < RestAt
            && !LocalBuilderAvailable(group, pending.Access))
            options.Add(new(Kind.BuildStructure, pending.Access, 0.65, 1 + pending.Tier)
            {
                Group = group, Construction = pending, Site = pending.Access,
            });
        AddHome(options, search, group, members, caring);
        AddEmergencyPantry(options, search, group);
    }

    private bool LocalBuilderAvailable(HumanVillage group, Vector2I site)
    {
        // Prefer a local worker over a cross-village walk. Among locals, give
        // a ready builder first chance at the single project site.
        const int range = HumanVillage.LocalBuildRange;
        bool distant = group.Depots.Count > 0 && (Motion.Tile - site).LengthSquared() > range * range;
        bool deferToBuilder = Job != null && Job != HumanWork.Construction && group.Specialization
            && group.Jobs.Assigned(HumanWork.Construction) > 0;
        if (!distant && !deferToBuilder)
            return false;
        foreach (var other in group.Residents)
        {
            if (other == this || other.Village != group || other.Death != HumanDeath.None || other.Life.Stage != HumanStage.Adult
                || !other.CanDepart || other.HasThreat || other.Needs.Hunger >= GatherAt || other.Needs.Fatigue >= RestAt
                || (other.Motion.Tile - site).LengthSquared() > range * range)
                continue;
            if (!distant && (other.Job != HumanWork.Construction || !other.ResourceOpen(site)
                || group.DistanceToStorage(other) > group.WorkRadius))
                continue;
            if (other.Motion.Search().Within(range).Contains(site))
                return true;
        }
        return false;
    }

    private void AddHome(List<Plan> options, HumanReachability search, HumanVillage group, int members, bool caring)
    {
        if (Home is not { Complete: true } home || !SafeDestination(home.Access))
            return;
        bool open = _world.SiteOpen(home.Access, this);
        double distance = Motion.Position.DistanceTo(HumanMotion.Anchor(home.Access));
        if (open && Needs.Fatigue >= HomeRestAt && Needs.Hunger < 0.70)
        {
            double stepFatigue = HumanNeeds.TravelFatigue(Math.Sqrt(2), TravelStamina);
            int budget = Math.Clamp((int)Math.Floor((0.88 - Needs.Fatigue) / stepFatigue), 0, 10);
            if (distance <= budget * Math.Sqrt(2) && search.Within(budget).Contains(home.Access))
                options.Add(new(Kind.ShelterRest, home.Access, Needs.Fatigue + 0.20 - distance * 0.018)
                    { Group = group, Home = home });
        }
        if (distance > 10)
            return;
        foreach (var transfer in group.HomeTransfers(this, home, members, caring))
        {
            if (!open && transfer != HumanTransfer.WithdrawFood) continue;
            if (!search.Within(10).Contains(home.Access))
                return;
            bool withdraw = transfer is HumanTransfer.WithdrawFood or HumanTransfer.WithdrawWood or HumanTransfer.WithdrawStone;
            double score = transfer switch
            {
                HumanTransfer.WithdrawFood => caring ? 0.79 : Needs.Hunger + 0.06,
                HumanTransfer.WithdrawWood when group.Shortfall.X > 0 => 0.78,
                HumanTransfer.WithdrawWood or HumanTransfer.WithdrawStone => 0.49,
                _ => 0.46,
            };
            options.Add(new(withdraw ? Kind.HomeWithdraw : Kind.HomeDeposit, home.Access, score - distance * 0.018, 1)
                { Group = group, Home = home, Transfer = transfer });
        }
    }

    private Plan FindClearing(HumanVillage group, HumanReachability search)
    {
        if (group.Clearing.Count == 0)
            return null;
        int bestPriority = -1;
        int bestIndex = int.MaxValue;
        Plan best = null;
        foreach (var (site, request) in group.Clearing)
        {
            bool tree = request.Resource == HumanResource.Tree;
            if (request.Priority < bestPriority || (tree && !Inventory.HasAxe)
                || !Inventory.HasWoodSpace(tree ? HumanInventory.ChopYield : 1) || !ResourceOpen(site)
                || !_world.HasResource(request.Resource, site))
                continue;
            if (tree)
                foreach (var offset in Cardinal)
                    Consider(site + offset);
            else
                Consider(site);

            void Consider(Vector2I stand)
            {
                if (_world.HasTraffic(stand, this) || Memory.IsBlocked(stand))
                    return;
                // Reachability is FIFO, so the earlier index wins ties between work sites.
                int index = search.Within(26).IndexOf(stand);
                if (index < 0 || (request.Priority == bestPriority && index >= bestIndex))
                    return;
                bestPriority = request.Priority;
                bestIndex = index;
                best = new(tree ? Kind.Chop : Kind.GatherWood, stand, 0.65, tree ? 16.0 / 12 : 1.6)
                {
                    Group = group, Site = site,
                };
            }
        }
        return best;
    }

    // The historical replay uses one shared food assignment for all three trades.

    private void WeighWork(List<Plan> options, HumanVillage group, HumanVillage.Demand demand, int members, int firstTask)
    {
        var shortage = group.Shortfall;
        for (int index = firstTask; index < options.Count; index++)
        {
            var plan = options[index];
            HumanWork? task = plan.Kind switch
            {
                Kind.Gather or Kind.Hunt => HumanWork.Foraging,
                Kind.Till or Kind.Plant or Kind.Water or Kind.Weed or Kind.Harvest => HumanWork.Farming,
                Kind.BuildPasture or Kind.TameLivestock or Kind.FeedLivestock or Kind.HarvestLivestock
                    or Kind.CollectEggs or Kind.MilkCow =>
                    HumanWork.Livestock,
                Kind.Chop => HumanWork.Materials,
                Kind.GatherWood when Job == HumanWork.Materials || Inventory.HasAxe || Inventory.Wood >= 2
                    || group.BuildingWoodPriority(members) => HumanWork.Materials,
                Kind.GatherStone when Job == HumanWork.Materials || Inventory.HasAxe => HumanWork.Materials,
                Kind.BuildStructure => HumanWork.Construction,
                Kind.StockpileDeposit => HumanWork.Hauling,
                _ => null,
            };
            if (task is not { } assignment || !group.WorkOpen(assignment))
                continue;
            var preference = plan.Kind != Kind.StockpileDeposit ? assignment
                : plan.Transfer == HumanTransfer.DepositFood ? HumanWork.Foraging : HumanWork.Materials;
            if ((plan.Kind == Kind.GatherStone || plan.Transfer == HumanTransfer.DepositStone) && shortage.Y == 0)
                continue;
            if ((plan.Kind is Kind.Chop or Kind.GatherWood || plan.Transfer == HumanTransfer.DepositWood)
                && shortage.X == 0 && group.Shared.Wood >= 2)
                continue;
            double priority = demand.For(preference);
            // Farmers can maintain existing crops while the store is full.
            if (priority <= 0 && assignment != HumanWork.Farming)
                continue;
            bool building = preference is HumanWork.Construction or HumanWork.Materials;
            double weight = group.Beds > 0 && members >= group.Beds && building
                && (preference == HumanWork.Construction || shortage != Vector2I.Zero) ? 0.50 : 0.34;
            double score = plan.Score + weight * priority * group.WorkPreference(preference);
            bool delivery = Job != null && assignment == HumanWork.Hauling
                && group.PriorityDelivery(plan.Transfer.Value, Inventory, members);
            // Keep the specialty useful even when only a few supplies are missing.
            // Discount the whole fallback score, including the base action utility.
            if (Job == assignment)
                score += 0.22;
            else if (delivery)
                score += 0.28;
            else if (Job != null && group.Jobs.Assigned(assignment) > 0)
                score *= 0.62;
            options[index] = plan with
            {
                Group = group, Work = assignment, Score = score, PriorityDelivery = delivery,
            };
        }
    }

    private static HumanResource? ResourceFor(Kind kind) => kind switch
    {
        Kind.Gather => HumanResource.Food, Kind.GatherWood => HumanResource.Wood, Kind.GatherStone => HumanResource.Stone,
        _ => null,
    };
}
