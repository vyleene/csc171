using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading;
using Godot;
using Kinfield.Simulation;
using DrawBatch = Godot.Collections.Dictionary;

namespace Kinfield.Entities;

// Packed columns cross the Godot boundary once per layer, not once per animal field.
internal sealed class AnimalRenderState
{
    private const byte Young = 1;
    private const byte FeedingOrPerched = 2;
    private static readonly ConditionalWeakTable<object, Identity> Identities = new();
    private static long _nextId;
    private readonly Dictionary<EntityProfile, long> _profileIds = new(ReferenceEqualityComparer.Instance);
    private readonly Godot.Collections.Dictionary<long, DrawBatch> _profiles = [];

    internal DrawBatch Ground(GroundAnimalPopulation population)
    {
        var members = population.Members;
        var batch = new Batch(members.Count);
        float[] health = new float[members.Count];
        byte[] flags = new byte[members.Count];
        byte[] actions = new byte[members.Count];
        byte[] huntStages = new byte[members.Count];
        float[] targetX = new float[members.Count];
        for (int index = 0; index < members.Count; index++)
        {
            var member = members[index];
            var animal = member.Agent;
            batch.Add(index, animal, ProfileId(animal.Profile), animal.Position);
            health[index] = (float)animal.Life.HP.Fraction;
            flags[index] = Flags(member.BornInWorld && !animal.Life.IsMature, animal.IsFeeding);
            actions[index] = (byte)animal.Action;
            huntStages[index] = animal.HuntStage is { } stage ? (byte)((int)stage + 1) : (byte)0;
            targetX[index] = animal.HuntTargetX ?? float.NaN;
        }

        var result = batch.Pack(_profiles);
        result["health"] = health;
        result["flags"] = flags;
        result["actions"] = actions;
        result["hunt_stages"] = huntStages;
        result["target_x"] = targetX;
        return result;
    }

    internal DrawBatch Flying(FlyingAnimalPopulation population)
    {
        var members = population.Members;
        var batch = new Batch(members.Count);
        float[] health = new float[members.Count];
        byte[] flags = new byte[members.Count];
        byte[] poses = new byte[members.Count];
        float[] altitudes = new float[members.Count];
        double[] poseTimes = new double[members.Count];
        for (int index = 0; index < members.Count; index++)
        {
            var member = members[index];
            var bird = member.Agent;
            batch.Add(index, bird, ProfileId(bird.Profile), bird.Position);
            health[index] = (float)bird.Life.HP.Fraction;
            flags[index] = Flags(member.BornInWorld && !bird.Life.IsMature, bird.IsPerched);
            poses[index] = (byte)bird.Pose;
            altitudes[index] = bird.Altitude;
            poseTimes[index] = bird.FlightPoseTime;
        }

        var result = batch.Pack(_profiles);
        result["health"] = health;
        result["flags"] = flags;
        result["poses"] = poses;
        result["altitudes"] = altitudes;
        result["pose_times"] = poseTimes;
        return result;
    }

    internal DrawBatch Eggs(GroundAnimalPopulation ground, FlyingAnimalPopulation flying)
    {
        var batch = new Batch(ground.Eggs.Count + flying.Eggs.Count);
        foreach (var egg in ground.Eggs)
            Add(egg, EntityProfiles.Get(egg.Female.Species), egg.Tile);
        foreach (var egg in flying.Eggs)
            Add(egg, egg.Profile, egg.Perch);
        return batch.Pack(_profiles);

        void Add(object egg, EntityProfile profile, Vector2 position)
        {
            if (profile.EggArt != null)
                batch.Add(batch.Count, egg, ProfileId(profile), position);
        }
    }

    // Identity survives growth but is never reused by a regenerated world.
    private static long Id(object instance) =>
        Identities.GetValue(instance, static _ => new Identity(Interlocked.Increment(ref _nextId))).Value;

    private long ProfileId(EntityProfile profile)
    {
        if (!_profileIds.TryGetValue(profile, out long id))
        {
            id = Id(profile);
            _profiles.Add(id, Describe(profile));
            _profileIds.Add(profile, id);
        }
        return id;
    }

    private static byte Flags(bool young, bool feedingOrPerched) =>
        (byte)((young ? Young : 0) | (feedingOrPerched ? FeedingOrPerched : 0));

    private static DrawBatch Describe(EntityProfile profile)
    {
        var art = profile.Art!;
        var entry = new DrawBatch
        {
            ["species_name"] = profile.Name,
            ["folder"] = art.Folder,
            ["young_folder"] = art.YoungFolder,
            ["adult_prefix"] = art.AdultSheetPrefix,
            ["young_prefix"] = art.YoungPrefix ?? "",
            ["adult_height"] = art.AdultHeight,
            ["young_height"] = art.YoungHeight,
            ["move_sheet"] = art.MoveSheet,
            ["forage_sheet"] = art.ForageSheet,
            ["eats_forage"] = profile.Rates.EatsForage,
            ["flies"] = profile.Flight != null,
            ["perch_height"] = profile.Flight?.PerchHeightInTiles ?? 0,
        };
        if (profile.Hunt is { } hunt && art.Hunt is { } huntArt)
        {
            entry["stalk_clip"] = huntArt.StalkClip;
            entry["pursuit_clip"] = huntArt.PursuitClip;
            entry["strike_clip"] = huntArt.StrikeClip;
            entry["feed_fps"] = huntArt.FeedFramesPerSecond;
            entry["attack_seconds"] = hunt.AttackSeconds;
        }
        if (profile.EggArt is { } eggArt)
        {
            entry["egg_frame"] = eggArt.Frame;
            entry["egg_height"] = eggArt.HeightInTiles;
        }
        entry.MakeReadOnly();
        return entry;
    }

    private sealed record Identity(long Value);

    private sealed class Batch(int capacity)
    {
        private readonly long[] _ids = new long[capacity];
        private readonly long[] _profileIds = new long[capacity];
        private readonly Vector2[] _positions = new Vector2[capacity];
        internal int Count { get; private set; }

        internal void Add(int index, object instance, long profileId, Vector2 position)
        {
            _ids[index] = Id(instance);
            _profileIds[index] = profileId;
            _positions[index] = position;
            Count++;
        }

        internal DrawBatch Pack(Godot.Collections.Dictionary<long, DrawBatch> profiles) => new()
        {
            ["count"] = Count,
            ["ids"] = _ids,
            ["profile_ids"] = _profileIds,
            ["positions"] = _positions,
            ["profiles"] = profiles,
        };
    }
}
