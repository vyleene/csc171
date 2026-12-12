using System;
using Kinfield.Entities;

namespace Kinfield.Simulation;

public enum AnimalDeathCause { OldAge, Starvation, Predation, HumanHunt, LivestockHarvest }

// Shared by ground animals and birds; species supply their own life history.
public sealed class AnimalLife
{
    private readonly EntityLife _history;

    public AnimalLife(AnimalSpecies species, double initialAgeSeconds = 0)
        : this(EntityProfiles.Get(species).Life, initialAgeSeconds)
    {
    }

    internal AnimalLife(EntityLife history, double initialAgeSeconds)
    {
        _history = history;
        AgeSeconds = initialAgeSeconds;
    }
    private double _starvingSeconds;
    private double _breedingCooldown;
    private double _breedingRetry;

    public double AgeSeconds { get; private set; }
    public AnimalDeathCause? DeathCause { get; private set; }
    public bool IsMature => AgeSeconds >= _history.MaturitySeconds;
    public double MateRadiusInTiles => _history.MateRadius;
    public double? EggIncubationSeconds => _history.EggIncubationSeconds;

    internal void MarkPredation(bool byHuman = false) =>
        DeathCause ??= byHuman ? AnimalDeathCause.HumanHunt : AnimalDeathCause.Predation;

    internal void MarkLivestockHarvest() => DeathCause ??= AnimalDeathCause.LivestockHarvest;

    internal void Advance(double delta, double hungerBefore, double hunger)
    {
        AgeSeconds += delta;
        _breedingCooldown = Math.Max(0, _breedingCooldown - delta);
        _breedingRetry = Math.Max(0, _breedingRetry - delta);
        if (AgeSeconds >= _history.LifespanSeconds)
            DeathCause = AnimalDeathCause.OldAge;
        else if (hunger < _history.StarvationHunger)
            _starvingSeconds = 0;
        else if (hungerBefore >= _history.StarvationHunger)
        {
            _starvingSeconds += delta;
            if (_starvingSeconds >= _history.StarvationSeconds)
                DeathCause = AnimalDeathCause.Starvation;
        }
    }

    internal bool CanBreed(double hunger, double fatigue, double danger)
    {
        return DeathCause == null && IsMature && _breedingCooldown <= 0 && danger == 0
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
