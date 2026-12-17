using System;
using Godot;
using Kind = Kinfield.People.HumanActionKind;
using Status = Kinfield.People.HumanActionStatus;

namespace Kinfield.People;

internal sealed partial class HumanAgent
{
    internal bool Camping => _active?.Camping == true;

    private void InviteHunter()
    {
        if (Village == null || CompanyPreference < -0.2 || Inventory.Weapon == Weapon.None) return;
        _world.FindNearby(Motion.Position, 5, _neighbors);
        HumanAgent best = null;
        double bestScore = 0;
        foreach (var candidate in _neighbors)
        {
            if (candidate == this || candidate.Village != Village || !candidate.CanDepart
                || candidate.Job is not (HumanWork.Foraging or HumanWork.Materials)
                || candidate.Inventory.Weapon == Weapon.None || candidate.Needs.Hunger >= GatherAt
                || candidate.Needs.Fatigue >= RestAt || candidate.Needs.HP.SeriouslyInjured
                || candidate.Memory.Shaken || candidate.Memory.Away || candidate.HasThreat
                || candidate.CompanyPreference < 0.2) continue;
            double score = candidate.CompanyPreference + 1 - candidate.Motion.Position.DistanceTo(Motion.Position) / 6;
            if (score <= bestScore || !candidate.Motion.Search().Within(7).Contains(Motion.Tile)) continue;
            bestScore = score;
            best = candidate;
        }
        if (best == null) return;
        best.Finish(Status.Cancelled);
        best.Start(new(Kind.Accompany, Motion.Tile, 1) { Recipient = this }, best.Motion.Search());
    }

    private Status? TickAssist(ActionState state)
    {
        // A report authorizes movement, never a blind attack. Prefer fresh sightings.
        if (!Motion.AtAnchor) return null;
        var point = Memory.Alarm.Position;
        foreach (var threat in _threats)
        {
            if (threat.Id != state.Plan.Opponent || threat.PursuedId == Id) return Status.Cancelled;
            point = threat.Position;
        }
        if (Motion.CanContact(Motion.Position, point, FightReach))
        {
            Motion.Cancel();
            Memory.AlarmUntil = Memory.Now;
            return Status.Success;
        }
        if (Motion.IsMoving && Motion.CanContact(HumanMotion.Anchor(state.Target), point, FightReach))
            return null;
        Motion.Cancel();
        var search = Motion.Search(false);
        if (Approach(point, search, FightReach, 12) is not { } stand
            || !Motion.Travel(stand, Pace * 1.6f, search))
        {
            Memory.AlarmUntil = Memory.Now;
            return Status.Failure;
        }
        state.Target = stand;
        return null;
    }

    private Status? TickEscort(ActionState state)
    {
        var leader = state.Plan.Recipient;
        if (leader._active is not { } task || task.Escort != this || leader.Village != Village
            || leader.HasThreat || state.Elapsed >= 30)
        {
            Motion.Cancel();
            return state.Joined ? Status.Success : Status.Cancelled;
        }
        if (!Motion.AtAnchor) return null;
        bool hunting = task.Plan.Kind == Kind.Hunt;
        if (Motion.CanContact(Motion.Position, leader.Motion.Position, 2.5)) state.Joined = true;
        var goal = leader.Motion.Position;
        double reach = 1.8;
        if (hunting && state.Joined && Inventory.Weapon != Weapon.None
            && _world.ResolvePrey(task.Plan.Prey) is { } game && game.Position.DistanceSquaredTo(goal) <= 16)
        {
            goal = game.Position;
            reach = FightReach;
        }
        if (Motion.CanContact(Motion.Position, goal, reach))
        {
            Motion.Cancel();
            return null;
        }
        if (Motion.IsMoving && Motion.CanContact(HumanMotion.Anchor(state.Target), goal, reach)) return null;
        Motion.Cancel();
        var search = Motion.Search();
        if (Approach(goal, search, reach, 12) is not { } stand ||
            !Motion.Travel(stand, Pace * (hunting ? 2.3f : 1.35f), search))
            return Status.Failure;
        state.Target = stand;
        return null;
    }

    // One prey claim and one food award. A partner must be in reach and pays fatigue.
    private int EscortStrike(ActionState leader, Vector2 prey)
    {
        var other = leader.Escort;
        if (other == null || other._active is not { Joined: true, Plan.Kind: Kind.Accompany } escort
            || escort.Plan.Recipient != this || other.Inventory.Weapon == Weapon.None || other.HasThreat
            || other.Needs.Fatigue >= Urgent || !other.Motion.CanContact(other.Motion.Position, prey, other.FightReach))
            return 0;
        int damage = other.WeaponDamage;
        other.Needs.Fatigue = System.Math.Min(1, other.Needs.Fatigue + 0.08 / other.Stamina);
        return damage;
    }
}
