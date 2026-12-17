using System;
using System.Collections.Generic;
using Godot;
using Kind = Kinfield.People.HumanActionKind;
using T = Kinfield.People.HumanTrait;

namespace Kinfield.People;

internal sealed partial class HumanAgent
{
    internal string DefenseDescription => Memory.Shaken
        ? $"Shaken: avoiding hunts for {Math.Ceiling(Memory.ShakenUntil - Memory.Now)}s. "
        : Action == Kind.Assist ? "Responding to a predator alarm. "
        : Action == Kind.Accompany ? $"Accompanying {_active.Plan.Recipient.Name.Full}. "
        : Memory.Now < Memory.NextCall ? "Calling for help. "
        : Memory.Alerted ? "Warned of a nearby predator. "
        : Camping ? "Resting on an expedition. "
        : Action == Kind.Salvage ? "Recovering ore from an abandoned settlement. "
        : Action == Kind.ProvisionTrip ? "Heading to storage for expedition supplies. "
        : _active?.Escort is { } partner ? $"Working with {partner.Name.Full}. "
        : Memory.Away ? $"On expedition with {Inventory.Food} meals. " : "";

    private bool CanDefend => Inventory.Weapon != Weapon.None && _world.RepelPredator != null
        && Life.Stage == HumanStage.Adult && Memory.Now >= _fightRetryAt && !Traits.Has(T.Fearful)
        && Needs.Health >= DefenseThreshold() && Needs.Fatigue < Urgent && Needs.Hunger < Urgent;

    private bool CanAssist => Memory.Alerted && !Memory.Shaken && CanDefend
        && !Traits.Has(T.SelfPreserving) && Needs.Fatigue < RestAt
        && (Traits.Has(T.Protective) || Attributes.Courage + Attributes.Empathy
            + 12 * Traits.Bias(T.Cooperative, T.Independent) >= 112);

    private void RememberAttack(bool wounded)
    {
        double seconds = (wounded ? 24 : 6) + (100 - Attributes.Courage) * (wounded ? 0.35 : 0.08)
            + 10 * Traits.Bias(T.Anxious, T.Calm) + 7 * Traits.Bias(T.Fearful, T.Fearless);
        Memory.ShakenUntil = Math.Max(Memory.ShakenUntil, Memory.Now + Math.Max(2, seconds));
    }

    private void SoundAlarm(HumanSighting threat)
    {
        if (threat.PursuedId == Id) RememberAttack(wounded: false);
        // Only direct witnesses call out. Reports are never rebroadcast.
        if (Memory.Now < Memory.NextCall || (Life.Stage == HumanStage.Adult && !Traits.Has(T.Protective)
            && Attributes.Sociability + Attributes.Empathy + 20 * Traits.Bias(T.Cooperative, T.Independent) < 88))
            return;
        Memory.NextCall = Memory.Now + 1.5;
        _world.FindNearby(Motion.Position, 5 + Attributes.Sociability * 0.05f, _neighbors, ordered: false);
        foreach (var listener in _neighbors)
        {
            if (listener == this || listener.IsIndoors || listener.Death != HumanDeath.None
                || listener.Id == threat.PursuedId) continue;
            var memory = listener.Memory;
            memory.ObserveThreat(threat.Id, threat.Position);
            // Don't redirect a responder away from an active pursuit to investigate a passing animal.
            if (memory.Alerted && memory.Alarm.Id != threat.Id && memory.Alarm.PursuingHuman && !threat.PursuingHuman)
                continue;
            memory.Alarm = threat;
            // Allow enough time to reach the caller, not just the next decision.
            memory.AlarmUntil = memory.Now + 3 + Math.Min(6, listener.Motion.Position.DistanceTo(threat.Position) / 1.25);
        }
    }

    private bool TryAssist(List<Plan> options, HumanReachability search)
    {
        if (!CanAssist) return false;
        var alarm = Memory.Alarm;
        var point = alarm.Position;
        foreach (var threat in _threats)
        {
            if (threat.Id != alarm.Id || threat.PursuedId == Id || !threat.PursuingHuman) return false;
            point = threat.Position;
        }
        // Approach to weapon range, never strike solely on a second-hand report.
        foreach (var tile in search.Within(10)[1..])
        {
            if (!Motion.CanContact(HumanMotion.Anchor(tile), point, FightReach) || _world.HasTraffic(tile, this))
                continue;
            options.Add(new(Kind.Assist, tile, 1) { Opponent = alarm.Id });
            return true;
        }
        return false;
    }

    private static bool IsFieldWork(Kind kind) => kind is Kind.Hunt or Kind.Gather or Kind.GatherStone
        or Kind.GatherWood or Kind.Chop or Kind.Mine;

    private double CompanyPreference => Math.Clamp((Attributes.Sociability - 50) / 60.0
        + 0.5 * Traits.Bias(T.Cooperative, T.Independent) + 0.2 * Traits.Bias(T.Anxious, T.Fearless), -1, 1);
    private bool ChooseCompany => Needs.Hunger < Urgent && Math.Abs(CompanyPreference) >= 0.20;

    private void AddFieldPreferences(List<Plan> options, HumanReachability search, int first)
    {
        if (Memory.Shaken && Village != null && Needs.Hunger < GatherAt && Needs.Fatigue < RestAt)
        {
            var refuge = Home is { Complete: true } home ? home.Access : Village.NearestStorage(this);
            if ((refuge - Motion.Tile).LengthSquared() > 9 && Motion.IsSafe(refuge)
                && search.Within(32).Contains(refuge))
                options.Add(new(Kind.Regroup, refuge, 0.9) { Group = Village });
        }
        if (Life.Stage != HumanStage.Adult || Needs.Hunger >= Urgent) return;
        double preference = CompanyPreference;
        if (!ChooseCompany && !Memory.Shaken) return;
        _world.FindNearby(Motion.Position, 12, _neighbors);
        HumanAgent partner = null;
        double bestPartner = double.NegativeInfinity;
        foreach (var other in _neighbors)
        {
            if (other == this || other.Life.Stage != HumanStage.Adult || other.HasThreat
                || other.Village != Village || other.Action is not { } kind || !IsFieldWork(kind)
                || other.Destination is not { } goal) continue;
            if (other.CompanyPreference < -0.2 || other._active?.Escort != null || other.Memory.Away
                || other.Motion.Position.DistanceSquaredTo(Motion.Position) > 36) continue;
            double score = (kind == Kind.Hunt ? 10 : 0) + other.CompanyPreference - Motion.Tile.DistanceTo(other.Motion.Tile);
            if (score <= bestPartner || (kind != Kind.Hunt && (goal - Motion.Tile).LengthSquared() <= 9)) continue;
            bestPartner = score;
            partner = other;
        }
        for (int i = first; i < options.Count; i++)
        {
            var plan = options[i];
            if (!IsFieldWork(plan.Kind)) continue;
            bool together = false;
            foreach (var other in _neighbors)
            {
                if (other == this || other.Life.Stage != HumanStage.Adult || other.HasThreat) continue;
                if ((other.Motion.Tile - plan.Target).LengthSquared() <= 9
                    || (other.Action is { } work && IsFieldWork(work) && other.Destination is { } goal
                        && (goal - plan.Target).LengthSquared() <= 9))
                {
                    together = true;
                    break;
                }
            }
            double affinity = together ? preference : -preference;
            if (Memory.Shaken && !together) affinity -= 1;
            plan.Score *= Math.Clamp(1 + 0.32 * affinity - 0.012 * Motion.Tile.DistanceTo(plan.Target), 0.35, 1.35);
        }

        // A sociable field worker can escort a willing colleague without
        // stealing the colleague's prey or exclusive resource claim.
        if (preference < 0.35 || partner == null || Memory.Shaken || Needs.Hunger >= GatherAt
            || Needs.Fatigue >= RestAt || Job is not (HumanWork.Foraging or HumanWork.Materials)) return;
        if (search.Within(8).Contains(partner.Motion.Tile))
            options.Add(new(Kind.Accompany, partner.Motion.Tile,
                (partner.Action == Kind.Hunt ? 0.72 : 0.35) + 0.18 * preference) { Recipient = partner });
    }
}
