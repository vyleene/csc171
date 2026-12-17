#if DEBUG
using System.Collections.Generic;
using System.Linq;
using Godot;
using Kinfield.Chunks;
using Kinfield.Simulation;

namespace Kinfield.People;

// Observe the ordinary 60 Hz simulation without adding draws, placements or save fields.
public sealed partial class FieldTrial : RefCounted
{
    public void Run(WorldChunks world, int years)
    {
        var env = world.GetHumans().Environment;
        var last = new Dictionary<int, double>();
        var wolves = new HashSet<GroundAnimalBehavior>();
        var kills = new Dictionary<AnimalSpecies, int>();
        var quarry = new Dictionary<int, AnimalSpecies>();
        var actions = new Dictionary<HumanActionKind, int>();
        var resolved = new Dictionary<HumanActionKind, int>();
        var weapons = new Dictionary<Weapon, int>();
        var picks = new Dictionary<Pickaxe, int>();
        var gear = new Dictionary<int, (Weapon weapon, Pickaxe pick)>();
        for (int year = 1; year <= years; year++)
        {
            for (int sample = 0; sample < 72; sample++)
            {
                world.AdvanceSteps(1.0 / 60, year == years && sample == 71 ? 29 : 30);
                foreach (var member in world.GetAnimals().Ground.Members)
                    if (member.Agent.Species == AnimalSpecies.Wolf) wolves.Add(member.Agent);
                foreach (var person in env.Living)
                {
                    // Wildlife resolves after the human tick; removal is deferred to the next one.
                    if (person.Death != HumanDeath.None) continue;
                    double since = last.GetValueOrDefault(person.Id);
                    foreach (var outcome in person.Memory.Outcomes)
                    {
                        if (outcome.EndedAt <= since) continue;
                        resolved[outcome.Action] = resolved.GetValueOrDefault(outcome.Action) + 1;
                        if (outcome.Status == HumanActionStatus.Success)
                        {
                            actions[outcome.Action] = actions.GetValueOrDefault(outcome.Action) + 1;
                            if (outcome.Action == HumanActionKind.Hunt && quarry.Remove(person.Id, out var species))
                                kills[species] = kills.GetValueOrDefault(species) + 1;
                        }
                    }
                    if (person.TrialPrey is { } prey) quarry[person.Id] = prey;
                    else if (person.Action != HumanActionKind.Hunt) quarry.Remove(person.Id);
                    last[person.Id] = person.Memory.Now;
                    var old = gear.GetValueOrDefault(person.Id);
                    var bag = person.Inventory;
                    if (old.pick != bag.Pick) picks[bag.Pick] = picks.GetValueOrDefault(bag.Pick) + 1;
                    if (old.weapon != bag.Weapon) weapons[bag.Weapon] = weapons.GetValueOrDefault(bag.Weapon) + 1;
                    gear[person.Id] = (bag.Weapon, bag.Pick);
                }
            }
            if (year % 10 != 0 && year != years && year != 1) continue;
            var animals = world.GetAnimals().Ground.Members;
            int Count(AnimalSpecies species) => animals.Count(m => m.Agent.Species == species);
            var stats = new[] { HumanActionKind.Fight, HumanActionKind.Assist, HumanActionKind.Accompany,
                HumanActionKind.Hunt, HumanActionKind.Mine, HumanActionKind.Salvage, HumanActionKind.DeliverOre,
                HumanActionKind.Forge, HumanActionKind.CollectGear, HumanActionKind.TreatWounds };
            GD.Print($"Y{year} humans={env.Living.Count(h => h.Death == HumanDeath.None)} predation={env.Humans.Count(h => h.Death == HumanDeath.Predation)} " +
                $"deprivation={env.Humans.Count(h => h.Death == HumanDeath.Deprivation)} " +
                $"wolves={Count(AnimalSpecies.Wolf)} lions={Count(AnimalSpecies.Lion)} blackBears={Count(AnimalSpecies.BlackBear)} " +
                $"smithies={env.Villages.Count(v => v.Smithy?.Complete == true)} " +
                string.Join(" ", stats.Select(k => $"{k}={actions.GetValueOrDefault(k)}/{resolved.GetValueOrDefault(k)}")) +
                " picks=" + string.Join(",", picks) + " weapons=" + string.Join(",", weapons));
        }
        GD.Print("Wolf outcomes: " + string.Join(", ", wolves.GroupBy(a => a.Life.DeathCause?.ToString() ?? "Alive").Select(g => $"{g.Key}={g.Count()}")));
        GD.Print("Observed food kills: " + string.Join(", ", kills));
        GD.Print($"Population digest: {world.Population.Digest}");
    }
}

internal sealed partial class HumanAgent
{
    internal AnimalSpecies? TrialPrey => _active is { Plan.Kind: HumanActionKind.Hunt } hunt
        ? _world.ResolvePrey(hunt.Plan.Prey)?.Species : null;
}
#endif
