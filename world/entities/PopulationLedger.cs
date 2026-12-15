using System;
using System.Collections.Generic;
using System.Security.Cryptography;
using System.IO;
using Godot;

namespace Kinfield.Entities;

internal enum EntryOrigin { Founder, Placement, Birth, Hatch }

internal sealed class PopulationLedger
{
    private readonly record struct Event(long Id, string Species, string Kind, string Detail,
        double Time, Vector2I Tile, double Age, bool Female, long Mother, long Father);

    private sealed class Census
    {
        internal int Alive;
        internal int Introduced;
        internal int Born;
        internal int Died;
    }

    private readonly byte[] _digest = new byte[SHA256.HashSizeInBytes];
    private readonly SortedDictionary<string, Census> _census = new(StringComparer.Ordinal);
    private long _nextId;

    internal int Revision { get; private set; }
    internal string Digest => Convert.ToHexString(_digest);

    internal long Enter(string species, EntryOrigin origin, double time, Vector2I tile,
        double age, bool female, long mother = 0, long father = 0)
    {
        if (!_census.TryGetValue(species, out var count))
            _census.Add(species, count = new());
        bool born = origin is EntryOrigin.Birth or EntryOrigin.Hatch;
        count.Alive++;
        if (born)
            count.Born++;
        else
            count.Introduced++;
        long id = ++_nextId;
        Record(new(id, species, born ? "birth" : "arrival", origin.ToString(), time, tile, age, female, mother, father));
        return id;
    }

    internal void Die(long id, string species, string cause, double time, Vector2I tile, double age, bool female)
    {
        var count = _census[species];
        count.Alive--;
        count.Died++;
        Record(new(id, species, "death", cause, time, tile, age, female, 0, 0));
    }

    internal Godot.Collections.Array<Godot.Collections.Dictionary> Snapshot()
    {
        Godot.Collections.Array<Godot.Collections.Dictionary> result = [];
        foreach (var (species, count) in _census)
            result.Add(new()
            {
                ["species"] = species, ["alive"] = count.Alive, ["introduced"] = count.Introduced,
                ["born"] = count.Born, ["died"] = count.Died,
            });
        return result;
    }

    // Chain events in chronological order without retaining every animal and villager
    // that ever lived. Length-prefixed strings keep the encoding unambiguous.
    private void Record(Event entry)
    {
        using var buffer = new MemoryStream(128);
        using var writer = new BinaryWriter(buffer);
        writer.Write(_digest);
        writer.Write(entry.Id);
        writer.Write(entry.Species);
        writer.Write(entry.Kind);
        writer.Write(entry.Detail);
        writer.Write(entry.Time);
        writer.Write(entry.Tile.X);
        writer.Write(entry.Tile.Y);
        writer.Write(entry.Age);
        writer.Write(entry.Female);
        writer.Write(entry.Mother);
        writer.Write(entry.Father);
        SHA256.HashData(buffer.GetBuffer().AsSpan(0, (int)buffer.Length), _digest);
        Revision++;
    }
}
