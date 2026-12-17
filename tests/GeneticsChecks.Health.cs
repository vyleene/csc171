#if DEBUG
using Godot;
using Kinfield.Simulation;
using Kind = Kinfield.People.HumanActionKind;

namespace Kinfield.People;

public sealed partial class GeneticsChecks
{
    private static void CheckHealth()
    {
        var hp = new HitPoints(100);
        Require(hp.Condition == Injury.Healthy, "Initial health");
        hp.Damage(25);
        Expect(hp.RecoveryDelay, 8, "Quarter-health hit");
        hp.Recover(1, 10);
        hp.Damage(1);
        Expect(hp.RecoveryDelay, 7, "Small hit does not shorten recovery delay");
        hp.Recover(7.5, 2);
        Expect(hp.Current, 75, "Partial recovery tick");
        hp.Damage(25);
        Require(hp.Condition == Injury.Wounded && hp.SeriouslyInjured, "Half-health boundary");
        hp.Damage(25);
        Require(hp.Condition == Injury.Critical, "Critical boundary");
        Expect(hp.Mobility, 0.85, "Critical pace");
        hp.Resize(120);
        Expect(hp.Current, 30, "Resize preserves remaining health fraction");
        hp.Heal(15);
        Expect(hp.Current, 45, "Treatment during natural recovery delay");
        hp.Heal(500);
        Expect(hp.Current, 120, "No overhealing");
        hp.Damage(500);
        hp.Heal(50);
        hp.Recover(100, 10);
        Require(hp.Condition == Injury.Dead && hp.Current == 0, "No revival after lethal hit");

        var needs = new HumanNeeds { Hunger = 0.94 };
        needs.Advance(2, 0, 1, HumanStage.Adult, HumanFood.Current with { HungerPerSecond = 0.01 }, 1, 1);
        Expect(needs.HP.Current, 99.2, "Only one second of starvation");
        Expect(needs.HP.RecoveryDelay, 0, "Starvation is not combat");
        var wolf = new AnimalLife(AnimalSpecies.Wolf);
        wolf.Advance(2, 0.94, 0.96);
        Expect(wolf.HP.Current, wolf.HP.Maximum * (1 - 1.0 / 180), "Animal starvation threshold");
        wolf.TakeHit(1000, AnimalDeathCause.HumanDefense);
        wolf.Advance(100, 0, 0);
        Require(wolf.HP.Current == 0 && wolf.DeathCause == AnimalDeathCause.HumanDefense, "Lethal animal damage");

        var world = new HumanEnvironment(_ => true);
        var person = new HumanAgent(world, default, 23, attributes: Genome());
        person.Needs.HP.Damage(60);
        person.Advance(0.05);
        Require(person.Action == Kind.Rest, "Injured worker rests outdoors");
        Expect(person.NaturalHealingRate, 0.4, "Outdoor rest");
        var resident = new HumanAgent(world, new(2, 0), 24, attributes: Genome())
        {
            Village = new(default), Home = new(new(2, 0)) { Tier = 1 },
        };
        resident.Needs.HP.Damage(60);
        resident.Advance(0.05);
        Require(resident.IsIndoors && resident.Action == Kind.ShelterRest, "Injured resident seeks shelter");
        Expect(resident.NaturalHealingRate, 0.6, "Shelter rest");
        resident.Needs.Hunger = 0.5;
        resident.Advance(0.05);
        Require(!resident.IsIndoors && resident.NaturalHealingRate == 0, "Hunger interrupts recovery");
        GD.Print("Health, combat delay, starvation, movement and recovery checks passed.");
    }
}
#endif
