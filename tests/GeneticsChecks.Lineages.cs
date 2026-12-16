#if DEBUG
using Godot;
using Kinfield.Entities;
using Batch = Godot.Collections.Dictionary;

namespace Kinfield.People;

public sealed partial class GeneticsChecks
{
    private static void CheckLineages()
    {
        var world = new HumanEnvironment(_ => true);
        HumanAgent Origin(int id, bool female = false, EntryOrigin entry = EntryOrigin.Founder) =>
            new(world, new(id, 0), id, female: female, origin: entry, attributes: Genome());
        HumanAgent Child(HumanAgent mother, HumanAgent father, ushort mask, bool female) =>
            new(world, new(world.Humans.Count, 0), world.Humans.Count, female: female,
                parents: [mother, father], attributes: Genome((Gene.Strength, 55)))
            {
                Inheritance = new() { FatherAttributes = mask, MutatedAttributes = 1,
                    Steps = [5, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0] },
            };

        var a = Origin(0, true);
        var b = Origin(1);
        var c = Origin(2);
        var lost = Origin(3);
        var placed = Origin(4, entry: EntryOrigin.Placement);
        // Synthetic diamond: two paths to A. Equal founder values and changed
        // child scores deliberately make value-based attribution impossible.
        var left = Child(a, b, 0x00f, true);
        var right = Child(a, c, 0, false);
        var last = Child(left, right, 0xfc0, true);
        foreach (var h in new[] { a, b, c, lost, left, right })
            h.TryTakePredatorHit(1000);

        var report = WorldHumans.TraceLineages(world.Humans, [(1, 4), (2, 2), (3, 8), (4, 5)]);
        var rows = report["origins"].AsGodotArray<Batch>();
        Require(rows.Count == 5 && report["alive"].AsInt32() == 2, "Origins and living population");
        Require(rows[0]["descendants"].AsInt32() == 1, "Repeated ancestry counted twice");
        Expect(rows[0]["share"].AsDouble(), 8.0 / 24, "Shared ancestor sources");
        Expect(rows[1]["positions"].AsInt32(), 4, "Paternal positions through mother");
        Require(rows[2]["descendants"].AsInt32() == 1 && !rows[2]["lost"].AsBool()
            && rows[2]["positions"].AsInt32() == 0, "Descent without a gene source");
        Require(rows[3]["lost"].AsBool() && report["lost"].AsInt32() == 1
            && report["absent"].AsInt32() == 2, "Lost line vs absent source");
        Expect(rows[4]["share"].AsDouble(), 0.5, "Placement contributes its own genes");
        Expect(report["effective_parents"].AsDouble(), 4.5, "Parent concentration");
        Expect(report["decline"].AsDouble(), 0.5, "Largest relative bottleneck");
        Expect(report["trough_year"].AsInt32(), 2, "Bottleneck year");
        placed.TryTakePredatorHit(1000);
        last.TryTakePredatorHit(1000);
        var empty = WorldHumans.TraceLineages(world.Humans, [(1, 5), (2, 0)]);
        Require(empty["lost"].AsInt32() == 5 && empty["positions"].AsInt32() == 0
            && empty["decline"].AsDouble() == 1, "Extinction");
        GD.Print("Lineage, gene-source, concentration and bottleneck checks passed.");
    }
}
#endif
