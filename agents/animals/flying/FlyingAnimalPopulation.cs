#nullable enable

using System;
using System.Collections.Generic;
using Godot;
using Kinfield.Entities;
using Kinfield.Terrain;

namespace Kinfield.Simulation;

internal sealed class FlyingAnimalPopulation(string seed)
{
    internal sealed record Egg(EntityProfile Profile, Vector2I Perch, IReadOnlyList<Vector2I> Perches, double HatchAt);

    private readonly Random _random = new(unchecked((int)TerrainMath.TextSeed("birds:" + seed)));
    private readonly List<AnimalMember<FlyingAnimalBehavior>> _members = [];
    private readonly List<Egg> _eggs = [];
    private double _elapsed;

    internal IReadOnlyList<AnimalMember<FlyingAnimalBehavior>> Members => _members;
    internal IReadOnlyList<Egg> Eggs => _eggs;

    internal bool TryPlace(EntityProfile profile, Vector2I perch, IReadOnlyList<Vector2I> perches)
    {
        if (IsOccupied(perch))
            return false;
        Spawn(profile, perch, perches, _random.Next(2) == 0, bornInWorld: false);
        return true;
    }

    internal void Seed(EntityProfile profile, IReadOnlyList<IReadOnlyList<Vector2I>> habitats)
    {
        if (habitats.Count == 0)
            return;
        var settings = profile.Flight!;
        int firstHabitat = _random.Next(habitats.Count);
        for (int index = 0; index < habitats.Count; index++)
        {
            var perches = habitats[(firstHabitat + index) % habitats.Count];
            if (perches.Count < 2)
                continue;
            int first = _random.Next(perches.Count);
            for (int offset = 0; offset < perches.Count; offset++)
            {
                var perch = perches[(first + offset) % perches.Count];
                if (IsOccupied(perch))
                    continue;
                foreach (var other in perches)
                {
                    float distance = ((Vector2)perch).DistanceTo(other);
                    if (other == perch || distance < settings.MinimumLeg || distance > settings.MaximumLeg || IsOccupied(other))
                        continue;
                    Spawn(profile, perch, perches, isFemale: true, bornInWorld: false);
                    Spawn(profile, other, perches, isFemale: false, bornInWorld: false);
                    return;
                }
            }
        }
    }

    internal void Advance(double delta)
    {
        _elapsed += delta;
        foreach (var member in _members)
            member.Agent.Tick(delta);
        _members.RemoveAll(member => member.Agent.Life.DeathCause != null);
        HatchEggs();
        BreedMembers();
    }

    private void HatchEggs()
    {
        for (int index = _eggs.Count - 1; index >= 0; index--)
        {
            var egg = _eggs[index];
            if (_elapsed < egg.HatchAt || IsOccupiedByBird(egg.Perch))
                continue;
            _eggs.RemoveAt(index);
            Spawn(egg.Profile, egg.Perch, egg.Perches, _random.Next(2) == 0);
        }
    }

    private void BreedMembers()
    {
        foreach (var member in _members)
        {
            var bird = member.Agent;
            if (member.IsFemale && bird.CanBreed && bird.Life.TryBeginBreedingAttempt()
                && FindMate(bird) is { } mate)
                TryLay(bird, mate);
        }
    }

    private FlyingAnimalBehavior? FindMate(FlyingAnimalBehavior mother)
    {
        double radius = mother.Life.MateRadiusInTiles;
        double radiusSquared = radius * radius;
        double bestDistance = double.PositiveInfinity;
        FlyingAnimalBehavior? best = null;
        foreach (var member in _members)
        {
            var bird = member.Agent;
            if (member.IsFemale || bird.Profile.Species != mother.Profile.Species || !bird.CanBreed)
                continue;
            double distance = mother.Position.DistanceSquaredTo(bird.Position);
            if (distance <= radiusSquared && distance < bestDistance)
            {
                best = bird;
                bestDistance = distance;
            }
        }
        return best;
    }

    private void TryLay(FlyingAnimalBehavior mother, FlyingAnimalBehavior mate)
    {
        if (mother.Life.EggIncubationSeconds is not { } incubation)
            return;
        int residents = 0;
        foreach (var member in _members)
            if (ReferenceEquals(member.Agent.Perches, mother.Perches))
                residents++;
        foreach (var egg in _eggs)
            if (ReferenceEquals(egg.Perches, mother.Perches))
                residents++;
        if (residents >= mother.Profile.Flight!.HabitatCapacity)
            return;

        Vector2I? best = null;
        float bestDistance = float.PositiveInfinity;
        foreach (var perch in mother.Perches)
        {
            float distance = mother.Position.DistanceSquaredTo(perch);
            if (distance >= bestDistance || IsOccupied(perch))
                continue;
            best = perch;
            bestDistance = distance;
        }
        if (best is not { } nest)
            return;

        _eggs.Add(new(mother.Profile, nest, mother.Perches, _elapsed + incubation));
        mother.Life.StartBreedingCooldown();
        mate.Life.StartBreedingCooldown();
    }

    private void Spawn(EntityProfile profile, Vector2I perch, IReadOnlyList<Vector2I> perches, bool isFemale, bool bornInWorld = true) =>
        _members.Add(new(new FlyingAnimalBehavior(profile, perch, perches, new Random(_random.Next())), isFemale, bornInWorld));

    internal bool IsOccupied(Vector2I perch)
    {
        if (IsOccupiedByBird(perch))
            return true;
        foreach (var egg in _eggs)
            if (egg.Perch == perch)
                return true;
        return false;
    }

    private bool IsOccupiedByBird(Vector2I perch)
    {
        foreach (var member in _members)
        {
            var bird = member.Agent;
            if (bird.Destination == perch || (bird.IsPerched && bird.Position == (Vector2)perch))
                return true;
        }
        return false;
    }
}
