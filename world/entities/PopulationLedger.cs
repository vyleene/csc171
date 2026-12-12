using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Godot;

namespace Kinfield.Entities;

internal enum EntryOrigin { Founder, Placement, Birth, Hatch }

internal sealed class PopulationLedger
{
    internal readonly record struct Event(long Id, string Species, string Kind, string Detail,
        double Time, Vector2I Tile, double Age, bool Female, long Mother, long Father);

    private sealed class Census
    {
        internal int Alive;
        internal int Introduced;
        internal int Born;
        internal int Died;
    }

    private readonly List<Event> _events = [];
    private readonly SortedDictionary<string, Census> _census = new(StringComparer.Ordinal);
    private long _nextId;

    internal IReadOnlyList<Event> Events => _events;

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
        _events.Add(new(id, species, born ? "birth" : "arrival", origin.ToString(), time, tile, age, female, mother, father));
        return id;
    }

    internal void Die(long id, string species, string cause, double time, Vector2I tile, double age, bool female)
    {
        var count = _census[species];
        count.Alive--;
        count.Died++;
        _events.Add(new(id, species, "death", cause, time, tile, age, female, 0, 0));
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

    internal void WriteCsv(TextWriter writer)
    {
        writer.WriteLine("id,species,event,detail,simulation_seconds,tile_x,tile_y,age_seconds,sex,mother_id,father_id");
        foreach (var e in _events)
        {
            string mother = e.Mother == 0 ? "" : e.Mother.ToString(CultureInfo.InvariantCulture);
            string father = e.Father == 0 ? "" : e.Father.ToString(CultureInfo.InvariantCulture);
            string species = e.Species.Replace("\"", "\"\"");
            string sex = e.Female ? "female" : "male";
            writer.WriteLine(FormattableString.Invariant(
                $"{e.Id},\"{species}\",{e.Kind},{e.Detail},{e.Time:0.######},{e.Tile.X},{e.Tile.Y},{e.Age:0.######},{sex},{mother},{father}"));
        }
    }
}
