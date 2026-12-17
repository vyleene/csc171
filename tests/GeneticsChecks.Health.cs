#if DEBUG
using Godot;
using Kinfield.Simulation;
using Kind = Kinfield.People.HumanActionKind;

namespace Kinfield.People;

public sealed partial class GeneticsChecks
{
    public void SeedIllness(Kinfield.Entities.WorldHumans humans)
    {
        ref var illness = ref humans.Environment.Humans[0].Needs.Illness;
        illness.Expose(Disease.Cold);
        illness.Advance(20, false);
        illness.Expose(Disease.Fever);
        illness.Advance(5, false);
        illness.InfectWound();
        illness.CheckCancer(0);
        illness.AdvanceCancer(4 * HumanLife.SecondsPerYear);
        humans.Environment.Humans[0].Needs.AdvanceTemperature(11.25, NormalWinter.ThermalRate, false);
    }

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
        CheckIllness();
        CheckCancer();
        CheckTemperature();
        GD.Print("Health, disease, immunity, movement and recovery checks passed.");
    }

    private static Climate NormalWinter => new(Season.Winter, -24, false, false, 50);

    private static void CheckTemperature()
    {
        foreach (int celsius in new[] { -34, -24, 41, -10, 35 })
        {
            bool hot = celsius > 0;
            var climate = new Climate(hot ? Season.Summer : Season.Winter, celsius, false, false, 100);
            var world = new HumanEnvironment(_ => true)
            {
                RegionAt = _ => hot ? RegionType.Savanna : RegionType.Tundra,
                ClimateAt = _ => climate,
            };
            var person = new HumanAgent(world, default, 42, attributes: Genome());
            double limit = celsius switch { -34 => 8.5, -24 => 15, -10 => 24, 41 => 8, _ => 12 };
            var adapted = new HumanAgent(world, new(20, 0), 43, attributes: hot
                ? Genome((Gene.Endurance, 38), (Gene.Vitality, 59))
                : Genome((Gene.Endurance, 62), (Gene.Vitality, 41)));
            Expect(adapted.ThermalRate, person.ThermalRate * (hot ? 0.8 : 0.65), "Matching thermal adaptation");
            if (climate.ColdSnap)
            {
                Require(adapted.Needs.AdvanceTemperature(9, adapted.ThermalRate, false) == HumanDeath.None,
                    "Cold adaptation protects through a complete cold snap");
                var sheltered = new HumanNeeds();
                sheltered.AdvanceTemperature(4, climate.ThermalRate, false);
                sheltered.AdvanceTemperature(1, climate.ThermalRate, true);
                Require(sheltered.AdvanceTemperature(4, climate.ThermalRate, false) == HumanDeath.None,
                    "A shelter break prevents fatal exposure");
            }
            for (int i = 0; i < limit * 10 - 1; i++)
                person.Advance(0.1);
            Require(person.Death == HumanDeath.None && person.Needs.Mobility < 0.7, "Exposure slows before death");
            Expect(person.Needs.SecondsToThermalDeath(person.ThermalRate), 0.1, "Thermal countdown");
            person.Advance(0.1);
            Require(person.Death == (hot ? HumanDeath.Heatstroke : HumanDeath.Hypothermia), "Fatal exposure");
        }

        var winter = NormalWinter;
        var edge = new HumanEnvironment(_ => true)
        {
            RegionAt = tile => tile.X <= 0 ? RegionType.Tundra : RegionType.Forest,
            ClimateAt = tile => tile.X <= 0 ? winter : default,
        };
        var traveler = new HumanAgent(edge, default, 42, attributes: Genome());
        traveler.Needs.AdvanceTemperature(4, winter.ThermalRate, false);
        Require(traveler.Needs.ThermalCondition == "Chills", "Early cold warning");
        traveler.Advance(0.05);
        Require(traveler.Destination is { X: > 0 }, "Seek a milder tile");
        for (int i = 0; i < 100 && traveler.Needs.ThermalStress > 0; i++)
            traveler.Advance(0.05);
        Expect(traveler.Needs.ThermalStress, 0, "Recover outdoors after escape");

        var resident = new HumanAgent(edge, new(-2, 0), 24, attributes: Genome())
        {
            Village = new(default), Home = new(new(-2, 0)) { Tier = 1 },
        };
        resident.Needs.AdvanceTemperature(9, winter.ThermalRate, false);
        Require(resident.Needs.ThermalCondition == "Hypothermia", "A full winter is hazardous but survivable");
        resident.Advance(0.05);
        Require(resident.IsIndoors, "Seek shelter from hypothermia");
        // Stop at recovery, before the first step outside starts fresh exposure.
        for (int i = 0; i < 26 && resident.IsIndoors; i++) resident.Advance(0.05);
        Expect(resident.Needs.ThermalStress, 0, "Recover in shelter");
    }

    private static void CheckCancer()
    {
        // The first annual draw for this world falls below 1 in 5,000.
        var world = new HumanEnvironment(_ => true, 1120);
        world.Advance(HumanLife.SecondsPerYear - 0.1);
        var person = new HumanAgent(world, new(2, 0), 24, attributes: Genome())
        {
            Village = new(default), Home = new(new(2, 0)) { Tier = 1 },
        };
        ref var illness = ref person.Needs.Illness;
        illness.CheckCancer(0.0002);
        person.Needs.HP.Damage(60);
        world.Advance(0.05);
        Require(person.IsIndoors && illness.CancerRemaining == 0, "No early diagnosis or inclusive cutoff");
        world.Advance(0.05);
        Expect(illness.CancerRemaining, 360, "Annual cancer roll includes sheltered humans");
        double work = person.TestRate(Kind.Chop);
        double pace = person.Needs.Mobility;
        double healing = person.NaturalHealingRate;
        int damage = person.WeaponDamage;
        illness.AdvanceCancer(180);
        illness.CheckCancer(0);
        illness.Treat();
        Expect(illness.CancerRemaining, 180, "Treatment and repeat rolls cannot reset cancer");
        Expect(person.TestRate(Kind.Chop), work * 0.625, "Progressive work decline");
        Expect(person.Needs.Mobility, pace * 0.625, "Progressive movement decline");
        Expect(person.NaturalHealingRate, healing * 0.625, "Progressive healing decline");
        Require(person.WeaponDamage < damage, "Progressive combat decline");
        illness.AdvanceCancer(179.9);
        world.Advance(0.05);
        Require(person.Death == HumanDeath.None, "Alive before ten years");
        world.Advance(0.05);
        Require(person.Death == HumanDeath.Cancer && world.Living.Count == 0, "Cancer fatal at ten years");
    }

    private sealed class GuaranteedExposure : System.Random
    {
        public override double NextDouble() => 0;
    }

    private static void CheckIllness()
    {
        var world = new HumanEnvironment(_ => true);
        var source = new HumanAgent(world, default, 1, attributes: Genome());
        var contact = new HumanAgent(world, new(1, 0), 2, attributes: Genome());
        var distant = new HumanAgent(world, new(3, 0), 3, attributes: Genome());
        var random = new GuaranteedExposure();
        ref var illness = ref source.Needs.Illness;
        illness.Expose(Disease.Fever);
        source.CheckExposure(random);
        Require(contact.Needs.Illness.Active == Disease.None, "No spread during incubation");
        Expect(illness.Advance(5, false), 1.4, "Damage only after incubation");
        source.CheckExposure(random);
        Require(contact.Needs.Illness.Active == Disease.Fever && distant.Needs.Illness.Active == Disease.None,
            "Only nearby contacts exposed");
        source.Advance(0.05);
        Require(source.Action == Kind.Rest && source.Needs.Mobility < 1, "Fever prompts rest and slows travel");
        illness.InfectWound();
        double remaining = illness.Symptoms;
        illness.Treat();
        Expect(illness.WoundInfection, 0, "Care clears infection");
        Expect(illness.Symptoms, remaining / 2, "Care shortens fever");
        illness.Advance(illness.Symptoms / 1.5 + 1, true);
        Expect(illness.FeverImmunity, 107, "Rest speeds recovery; excess time ages immunity");
        illness.Expose(Disease.Fever);
        Require(illness.Active == Disease.None, "Immune to recovered disease");
        illness.Expose(Disease.Cold);
        Require(illness.Active == Disease.Cold, "No cross-immunity");
        illness.Advance(107, false);
        illness.Expose(Disease.Fever);
        Require(illness.Active == Disease.Fever && illness.ColdImmunity > 0, "Independent immunity expiry");
        double resistance = distant.Resistance;
        distant.Needs.Hunger = distant.Needs.Fatigue = 1;
        Require(distant.Resistance < resistance, "Deprivation reduces resistance");
    }
}
#endif
