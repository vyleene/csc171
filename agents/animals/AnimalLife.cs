using System;
using Kinfield.Entities;

namespace Kinfield.Simulation;

public enum AnimalDeathCause { OldAge, Starvation, Predation, HumanHunt, LivestockHarvest, HumanDefense }

// Shared by ground animals and birds; species supply their own life history.
public sealed class AnimalLife
{
    private readonly EntityLife _history;

    public AnimalLife(AnimalSpecies species, double initialAgeSeconds = 0)
        : this(EntityProfiles.Get(species), initialAgeSeconds)
    {
    }

    internal AnimalLife(EntityProfile profile, double initialAgeSeconds)
    {
        _history = profile.Life;
        HP = new(profile.Species switch
        {
            AnimalSpecies.Robin or AnimalSpecies.Songbird => 10,
            AnimalSpecies.MeadowBunny or AnimalSpecies.SnowBunny or AnimalSpecies.Chicken => 20,
            AnimalSpecies.RedFox or AnimalSpecies.SnowFox or AnimalSpecies.Penguin => 40,
            AnimalSpecies.Sheep or AnimalSpecies.Gazelle or AnimalSpecies.Doe => 60,
            AnimalSpecies.Pig or AnimalSpecies.Stag => 80,
            AnimalSpecies.Wolf => 72,
            AnimalSpecies.Camel or AnimalSpecies.Cow => 110,
            AnimalSpecies.Lion => 120,
            AnimalSpecies.BlackBear => 132,
            AnimalSpecies.BrownBear => 160,
            AnimalSpecies.PolarBear => 176,
            _ => 60,
        });
        AgeSeconds = initialAgeSeconds;
    }

    private double _breedingCooldown;
    private double _breedingRetry;

    public HitPoints HP { get; }
    public double AgeSeconds { get; private set; }
    public AnimalDeathCause? DeathCause { get; private set; }
    public bool IsMature => AgeSeconds >= _history.MaturitySeconds;
    public double MateRadiusInTiles => _history.MateRadius;
    public double? EggIncubationSeconds => _history.EggIncubationSeconds;

    internal void TakeHit(int damage, AnimalDeathCause cause)
    {
        HP.Damage(damage);
        if (HP.Current == 0)
            Die(cause);
    }

    private void Die(AnimalDeathCause cause)
    {
        HP.Damage(HP.Current);
        DeathCause ??= cause;
    }

    internal void MarkLivestockHarvest() => Die(AnimalDeathCause.LivestockHarvest);

    internal void Advance(double delta, double hungerBefore, double hunger, double recoveryFactor = 1)
    {
        if (DeathCause != null)
            return;
        AgeSeconds += delta;
        _breedingCooldown = Math.Max(0, _breedingCooldown - delta);
        _breedingRetry = Math.Max(0, _breedingRetry - delta);
        if (AgeSeconds >= _history.LifespanSeconds)
            Die(AnimalDeathCause.OldAge);
        else if (hunger >= _history.StarvationHunger)
        {
            double starving = hungerBefore >= _history.StarvationHunger ? delta
                : delta * (hunger - _history.StarvationHunger) / (hunger - hungerBefore);
            HP.Damage(HP.Maximum * starving / _history.StarvationSeconds, combat: false);
            if (HP.Current == 0)
                Die(AnimalDeathCause.Starvation);
        }
        HP.Recover(delta, hunger < 0.5 ? HP.Maximum * 0.005 * recoveryFactor : 0);
    }

    internal bool CanBreed(double hunger, double fatigue, double danger)
    {
        return DeathCause == null && HP.Fraction >= 0.75 && IsMature && _breedingCooldown <= 0 && danger == 0
            && hunger <= _history.BreedingMaxHunger && fatigue <= _history.BreedingMaxFatigue;
    }

    internal bool TryBeginBreedingAttempt()
    {
        if (_breedingRetry > 0)
            return false;
        _breedingRetry = _history.BreedingRetrySeconds;
        return true;
    }

    public void StartBreedingCooldown() => DelayBreeding(_history.BreedingCooldownSeconds);

    internal void DelayBreeding(double seconds) => _breedingCooldown = seconds;
}
