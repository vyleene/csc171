using System;
using System.Buffers.Binary;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using static Kinfield.Terrain.TerrainMath;

namespace Kinfield.Terrain;

internal sealed class TerrainLandforms
{
    private const float FootprintRadius = 414;
    private const float CoastalFadeStart = 421;
    private const float LandEnvelopeRadius = 440;
    private const float DeepOceanRadius = 468;
    private const float OuterHeadlandRadius = 427;
    private const double EdgeSeafloorHeight = -0.48;
    private const float ShoreSmoothingRadius = 10;
    private const float ConnectedHeadlandChance = 0.64f;
    private const float OffshorePatchChance = 0.22f;

    private readonly FastNoiseLite _elevation;
    private readonly FastNoiseLite _uplands;
    private readonly FastNoiseLite _hillDetail;
    private readonly FastNoiseLite _shelfWidth;
    private readonly FastNoiseLite _seafloorRelief;
    private readonly FastNoiseLite _ridgeNoise;
    private readonly Vector2 _ridgeRotation;
    private readonly FastNoiseLite _continents;
    private readonly FastNoiseLite _coves;
    private readonly FastNoiseLite _coastalRelief;
    private readonly FastNoiseLite _shoreDetail;
    private readonly Vector2 _landOffset;
    private CurvedFootprint _mainlandCore;
    private readonly List<CoastalArc> _coastalArcs = [];
    private readonly List<CurvedFootprint> _inlets = [];
    private CurvedFootprint? _offshorePatch;
    private readonly TerrainGrid _grid;
    private readonly double[] _surfaceSamples;
    private readonly double[] _uplandSamples;
    private readonly Vector2I _mountainSampleStep;
    internal ReadOnlySpan<double> SurfaceSamples => _surfaceSamples;

    private enum CoastLayout { Gulf, Forked, Scalloped }

    // An oval whose centerline bends along its long axis and whose width can taper.
    private readonly struct CurvedFootprint(Transform2D ellipse, float bend = 0, float taper = 0)
    {
        internal Vector2 Origin => ellipse.Origin;
        private Transform2D Inverse { get; } = ellipse.AffineInverse();

        internal CurvedFootprint At(Vector2 origin) => new(new Transform2D(ellipse.X, ellipse.Y, origin), bend, taper);

        internal Vector2 PointAt(float angle, float contour)
        {
            var local = Vector2.FromAngle(angle) * contour;
            float along = Math.Clamp(local.X, -1f, 1f);
            local.Y = local.Y * (1 + taper * along) + bend * along * along;
            return ellipse * local;
        }

        internal float DistanceSquared(Vector2 point)
        {
            var local = Inverse * point;
            float along = Math.Clamp(local.X, -1f, 1f);
            float across = (local.Y - bend * along * along) / (1 + taper * along);
            return local.X * local.X + across * across;
        }

        internal float ExtentAlong(Vector2 axis)
        {
            float across = axis.Dot(ellipse.Y);
            // Include the displaced centerline as well as the widest cross-section.
            return new Vector2(axis.Dot(ellipse.X), across * (1 + Math.Abs(taper))).Length()
                + Math.Abs(across * bend);
        }
    }

    private readonly struct CoastalArc(float heading, float sweep, float outerRadius, float halfWidth)
    {
        private readonly float _heading = heading;
        private readonly float _sweep = sweep;
        private readonly float _outerRadius = outerRadius;
        private readonly float _halfWidth = halfWidth;
        private readonly float _trackRadius = outerRadius - halfWidth;
        private readonly float _cosHalfSweep = MathF.Cos(sweep * 0.5f);
        private readonly Vector2 _axis = Vector2.FromAngle(heading);
        private readonly Vector2 _start = Vector2.FromAngle(heading - sweep * 0.5f) * (outerRadius - halfWidth);
        private readonly Vector2 _end = Vector2.FromAngle(heading + sweep * 0.5f) * (outerRadius - halfWidth);

        internal Vector2 DirectionAt(float fraction) => Vector2.FromAngle(_heading + fraction * _sweep);

        internal CoastalArc ExtendTo(float radius)
        {
            // Widen only the seaward flank; the inner radius of the arc stays in place.
            return new CoastalArc(_heading, _sweep, radius, _halfWidth + (radius - _outerRadius) * 0.5f);
        }

        internal double HeightAt(Vector2 point, float radius)
        {
            // The cross-section rolls inland at either end, rather than ending in a radial cut.
            float distance = point.Dot(_axis) >= radius * _cosHalfSweep
                ? Math.Abs(radius - _trackRadius)
                : MathF.Sqrt(Math.Min(point.DistanceSquaredTo(_start), point.DistanceSquaredTo(_end)));
            return Math.Min(0.15, (_halfWidth - distance) * 0.0048);
        }
    }

    internal TerrainLandforms(TerrainGrid grid, byte[] digest)
    {
        _grid = grid;
        // Sample across a fixed world distance without flattening peaks on coarse grids.
        _mountainSampleStep = new Vector2I(Round(7 / grid.SampleScale.X), Round(7 / grid.SampleScale.Y));
        _surfaceSamples = new double[grid.CellCount];
        _uplandSamples = new double[grid.CellCount];

        int Seed(int offset) => BinaryPrimitives.ReadInt32LittleEndian(digest.AsSpan(offset));

        _elevation = MakeNoise(Seed(8), 0.019f);
        _uplands = MakeNoise(Seed(8) ^ Seed(28), 0.008f, 2);
        _hillDetail = MakeNoise(Seed(4) ^ Seed(20), 0.022f, 2);
        _shelfWidth = MakeNoise(Seed(0) ^ Seed(12), 0.006f, 2);
        _seafloorRelief = MakeNoise(Seed(4) ^ Seed(24), 0.012f, 2);
        _ridgeNoise = MakeNoise(Seed(8) ^ Seed(16), 0.012f, 2);
        _ridgeRotation = Vector2.FromAngle((float)(BinaryPrimitives.ReadUInt16LittleEndian(digest.AsSpan(30)) * Math.Tau / 65535.0));
        _continents = MakeNoise(Seed(12), 0.0075f, 2);
        _coves = MakeNoise(Seed(12) ^ Seed(20), 0.0095f, 1);
        _coastalRelief = MakeNoise(Seed(20) ^ Seed(28), 0.019f, 2);
        _shoreDetail = MakeNoise(Seed(16) ^ Seed(12), 0.035f, 2);
        _landOffset = new Vector2(BinaryPrimitives.ReadInt16LittleEndian(digest.AsSpan(24)),
            BinaryPrimitives.ReadInt16LittleEndian(digest.AsSpan(26))) * 0.125f;
        ShapeCoast(BinaryPrimitives.ReadUInt64LittleEndian(digest.AsSpan(8)));
        // Coast geometry and noise settings are read-only from here on. Each
        // parallel pass finishes before the next pass reads neighboring cells.
        Parallel.For(0, grid.CellCount, index =>
            _surfaceSamples[index] = SurfaceHeight(grid.Sample(grid.CellAt(index))));
        RemoveLandSpurs();
        RefineShoreline();
        ShapeSeafloor();
        // Mountain classification samples overlapping neighborhoods. Populate
        // the whole cache once instead of racing on lazy writes.
        Parallel.For(0, grid.CellCount, index => _uplandSamples[index] = SampleUpland(index));
    }

    private void ShapeCoast(ulong placementSeed)
    {
        using var rng = new RandomNumberGenerator { Seed = placementSeed };
        using var coastalRng = new RandomNumberGenerator { Seed = placementSeed ^ 0x4b494e46 };
        using var inletRng = new RandomNumberGenerator { Seed = placementSeed ^ 0x62617973 };
        var layout = (CoastLayout)inletRng.RandiRange(0, 2);
        float offshoreHeading = coastalRng.RandfRange(0, Mathf.Tau);
        var offshoreDirection = Vector2.FromAngle(offshoreHeading);
        float tangent = offshoreHeading + Mathf.Pi / 2;
        var center = -offshoreDirection * 33 + offshoreDirection.Orthogonal() * rng.RandfRange(-20, 20);
        var coreRadii = layout switch
        {
            CoastLayout.Forked => new Vector2(rng.RandfRange(301, 336), rng.RandfRange(201, 242)),
            CoastLayout.Scalloped => new Vector2(rng.RandfRange(251, 293), rng.RandfRange(220, 253)),
            _ => new Vector2(rng.RandfRange(270, 314), rng.RandfRange(220, 261)),
        };
        _mainlandCore = new CurvedFootprint(new Transform2D(tangent + rng.RandfRange(-0.45f, 0.45f), coreRadii, 0, center));
        int lobeCount = rng.RandiRange(3, 5);
        float spacing = Mathf.Tau / lobeCount;
        // Leave a broad opening on the preferred offshore side instead of putting a headland there.
        float phase = offshoreHeading + spacing * rng.RandfRange(0.38f, 0.62f);
        for (int index = 0; index < lobeCount; index++)
        {
            float heading = phase + index * spacing + rng.RandfRange(-0.38f, 0.38f);
            float outerRadius = index % 2 == 0 ? rng.RandfRange(382, 402) : rng.RandfRange(343, 389);
            _coastalArcs.Add(new CoastalArc(heading, rng.RandfRange(0.35f, 0.74f),
                outerRadius, rng.RandfRange(76, 95)));
        }

        float side = inletRng.Randf() < 0.5f ? -1 : 1;
        if (coastalRng.Randf() < ConnectedHeadlandChance)
            _coastalArcs.Add(new CoastalArc(offshoreHeading + side * 0.36f, coastalRng.RandfRange(0.56f, 0.86f),
                coastalRng.RandfRange(387, 403), coastalRng.RandfRange(74, 88)));
        ShapeInlets(layout, offshoreHeading, side, inletRng);
        int rimHeadland = ExtendRimHeadland();
        if (rimHeadland >= 0 && (placementSeed & 3) == 0)
            ExtendRimHeadland(rimHeadland);
        if (coastalRng.Randf() < OffshorePatchChance)
            _offshorePatch = PlaceOffshorePatch(offshoreHeading + side * 3.25f, coastalRng);
    }

    private int ExtendRimHeadland(int existing = -1)
    {
        int selected = -1;
        float bestReach = existing < 0 ? 345 : 365;
        for (int index = 0; index < _coastalArcs.Count; index++)
        {
            var arc = _coastalArcs[index];
            var direction = arc.DirectionAt(0);
            if (existing >= 0 && direction.Dot(_coastalArcs[existing].DirectionAt(0)) > 0.45f)
                continue;
            // Extend a broad stretch of land that survived the inlet cuts, rather than a bay or isolated tip.
            float reach = Math.Min(MainlandShore(direction),
                Math.Min(MainlandShore(arc.DirectionAt(-0.25f)), MainlandShore(arc.DirectionAt(0.25f))));
            if (reach <= bestReach)
                continue;
            bestReach = reach;
            selected = index;
        }
        if (selected >= 0)
            _coastalArcs[selected] = _coastalArcs[selected].ExtendTo(OuterHeadlandRadius);
        return selected;
    }

    private void ShapeInlets(CoastLayout layout, float heading, float side, RandomNumberGenerator rng)
    {
        float first = heading + side * rng.RandfRange(0.69f, 1.46f);
        float second = first + side * rng.RandfRange(1.72f, 2.65f);
        float third = first - side * rng.RandfRange(1.37f, 2.18f);
        switch (layout)
        {
            case CoastLayout.Gulf:
                PlaceGulf(first, side, rng.RandfRange(182, 234), rng.RandfRange(115, 149), rng);
                PlaceInlet(second, rng.RandfRange(102, 145), rng.RandfRange(75, 104), 0.20f, rng);
                PlaceInlet(third, rng.RandfRange(58, 91), rng.RandfRange(31, 50), -0.24f, rng);
                break;
            case CoastLayout.Forked:
                PlaceSound(first, side, rng);
                PlaceSound(first + Mathf.Pi + side * rng.RandfRange(0.30f, 0.64f), -side, rng);
                PlaceInlet(third, rng.RandfRange(83, 121), rng.RandfRange(58, 97), 0.25f, rng);
                break;
            case CoastLayout.Scalloped:
                PlaceInlet(first, rng.RandfRange(98, 142), rng.RandfRange(95, 127), 0.26f, rng);
                PlaceInlet(second, rng.RandfRange(88, 133), rng.RandfRange(75, 111), 0.19f, rng);
                PlaceInlet(third, rng.RandfRange(76, 111), rng.RandfRange(64, 99), 0.14f, rng);
                PlaceInlet(second + side * rng.RandfRange(0.71f, 1.04f),
                    rng.RandfRange(48, 74), rng.RandfRange(29, 46), -0.22f, rng);
                break;
        }
    }

    private void PlaceSound(float heading, float side, RandomNumberGenerator rng)
    {
        var radial = Vector2.FromAngle(heading);
        var across = radial.Orthogonal() * side;
        float shore = MainlandShore(radial);
        // Stagger the two arms so a narrow opening bends into a wider inland pocket.
        var elbow = radial * (shore - rng.RandfRange(71, 116)) + across * rng.RandfRange(24, 49);
        var mouth = radial * (FootprintRadius + 36) - across * rng.RandfRange(9, 30);
        var channel = mouth - elbow;
        float width = rng.RandfRange(36, 52);
        _inlets.Add(new CurvedFootprint(new Transform2D(channel.Angle(),
            new Vector2(channel.Length() * 0.61f, width), 0, (mouth + elbow) * 0.5f), -side * 0.52f, 0.12f));
        _inlets.Add(new CurvedFootprint(new Transform2D(heading + side * 0.91f,
            new Vector2(rng.RandfRange(66, 102), width * 1.16f), 0, elbow), side * 0.25f, -0.13f));
    }

    private void PlaceGulf(float heading, float side, float reach, float width, RandomNumberGenerator rng)
    {
        var radial = Vector2.FromAngle(heading);
        var across = radial.Orthogonal() * side;
        float shore = MainlandShore(radial);
        var basin = radial * (shore - reach * 0.52f) + across * rng.RandfRange(21, 57);
        _inlets.Add(new CurvedFootprint(new Transform2D(heading + side * rng.RandfRange(0.32f, 0.76f),
            new Vector2(reach * 0.52f, width * 0.82f), 0, basin), side * 0.22f, -0.16f));

        // The basin is wider than its mouth and sits off the mouth's axis.
        var mouth = radial * (FootprintRadius + 51) - across * rng.RandfRange(5, 31);
        var outlet = mouth - basin;
        _inlets.Add(new CurvedFootprint(new Transform2D(outlet.Angle(),
            new Vector2(outlet.Length() * 0.57f, width * rng.RandfRange(0.52f, 0.69f)), 0, (mouth + basin) * 0.5f),
            -side * 0.28f, 0.13f));
    }

    private void PlaceInlet(float heading, float reach, float width, float taper, RandomNumberGenerator rng)
    {
        var radial = Vector2.FromAngle(heading);
        float shore = MainlandShore(radial);
        // Extend the footprint past the coast so the inlet has an open mouth.
        float first = shore - Math.Min(reach, shore * 0.60f);
        float last = Math.Max(FootprintRadius + 40, shore + 115);
        var center = radial * ((first + last) * 0.5f);
        var radii = new Vector2((last - first) * 0.5f, width);
        float bend = rng.RandfRange(-0.48f, 0.48f);
        _inlets.Add(new CurvedFootprint(new Transform2D(heading, radii, 0, center), bend, taper));
    }

    private CurvedFootprint? PlaceOffshorePatch(float preferredHeading, RandomNumberGenerator rng)
    {
        float coarseTile = Math.Max(_grid.SampleScale.X, _grid.SampleScale.Y);
        const int attempts = 20;
        for (int attempt = 0; attempt < attempts; attempt++)
        {
            float sweep = Mathf.Lerp(0.20f, 1.25f, (float)attempt / (attempts - 1));
            float heading = preferredHeading + rng.RandfRange(-sweep, sweep);
            var radial = Vector2.FromAngle(heading);
            float shore = MainlandShore(radial);
            float length = rng.RandfRange(33, 56);
            float angle = heading + Mathf.Pi / 2 + rng.RandfRange(-0.60f, 0.60f);
            var radii = new Vector2(length, length * rng.RandfRange(0.46f, 0.66f));
            var lobe = new CurvedFootprint(new Transform2D(angle, radii, 0, Vector2.Zero),
                rng.RandfRange(-0.55f, 0.55f), rng.RandfRange(-0.35f, 0.35f));
            float gap = Math.Max(rng.RandfRange(22, 34), coarseTile);
            float reach = lobe.ExtentAlong(radial);
            float distance = shore + reach + gap;
            // Fit the footprint's radial bounding rectangle inside the circular envelope.
            float tangent = lobe.ExtentAlong(radial.Orthogonal());
            if (distance > MathF.Sqrt(FootprintRadius * FootprintRadius - tangent * tangent) - reach)
                continue;
            lobe = lobe.At(radial * distance);
            if (HasShallowChannel(lobe))
                return lobe;
        }
        return null;
    }

    private float MainlandShore(Vector2 radial)
    {
        for (float distance = FootprintRadius; distance > 0; distance -= 8)
        {
            if (MainlandHeight(radial * distance) >= 0)
                return distance;
        }
        return 0;
    }

    private bool HasShallowChannel(CurvedFootprint patch)
    {
        double nearestShore = double.NegativeInfinity;
        const int samples = 24;
        for (int index = 0; index < samples; index++)
        {
            var point = patch.PointAt(index * Mathf.Tau / samples, 1.32f);
            double height = MainlandHeight(point);
            if (height > -0.021)
                return false;
            nearestShore = Math.Max(nearestShore, height);
        }
        return nearestShore >= -0.13;
    }

    private void RemoveLandSpurs()
    {
        // At coarse resolutions one tile can represent a whole headland, not a raster spur.
        if (Math.Max(_grid.SampleScale.X, _grid.SampleScale.Y) > 12)
            return;

        int width = _grid.Size.X;
        List<int> spurs = [];
        for (int y = 1; y < _grid.Size.Y - 1; y++)
        {
            for (int x = 1; x < width - 1; x++)
            {
                int index = y * width + x;
                if (_surfaceSamples[index] is < 0 or > 0.03)
                    continue;
                int connected = 0;
                foreach (int offset in _grid.CardinalIndexOffsets)
                {
                    if (_surfaceSamples[index + offset] >= 0)
                        connected++;
                }
                // Only remove tips. A tile connecting two dry cells may be an isthmus.
                if (connected > 1)
                    continue;
                int diagonals = (_surfaceSamples[index - width - 1] >= 0 ? 1 : 0)
                    + (_surfaceSamples[index - width + 1] >= 0 ? 1 : 0)
                    + (_surfaceSamples[index + width - 1] >= 0 ? 1 : 0)
                    + (_surfaceSamples[index + width + 1] >= 0 ? 1 : 0);
                if (connected + diagonals <= 3)
                    spurs.Add(index);
            }
        }
        foreach (int index in spurs)
            _surfaceSamples[index] = -0.015;
    }

    private void RefineShoreline()
    {
        var labels = new int[_surfaceSamples.Length];
        List<int> frontier = [];
        int mainland = 0;
        int mainlandSize = 0;
        int patchLabel = 0;
        int patchSize = 0;
        int patchCenter = _offshorePatch is { } patch
            ? _grid.Index((Vector2I)(patch.Origin / _grid.SampleScale).Round()) : -1;
        for (int index = 0; index < labels.Length; index++)
        {
            if (labels[index] != 0 || _surfaceSamples[index] < 0)
                continue;
            int label = index + 1;
            Flood(index, label, land: true);
            if (frontier.Count > mainlandSize)
            {
                mainland = label;
                mainlandSize = frontier.Count;
            }
            if (patchCenter >= 0 && labels[patchCenter] == label)
            {
                patchLabel = label;
                patchSize = frontier.Count;
            }
        }

        // Keep only the mainland and the intentionally placed small coastal patch, if it survived rasterization.
        bool keepPatch = patchSize >= 3 && patchSize <= mainlandSize / 20;
        for (int index = 0; index < labels.Length; index++)
        {
            int label = labels[index];
            if (label == 0 || label == mainland || (keepPatch && label == patchLabel))
                continue;
            labels[index] = 0;
            _surfaceSamples[index] = -0.035;
        }

        // The map perimeter is ocean; any remaining basin cut off from it becomes dry land.
        Flood(0, -1, land: false);
        for (int index = 0; index < labels.Length; index++)
        {
            if (labels[index] == 0)
                _surfaceSamples[index] = 0.08;
        }

        void Flood(int start, int label, bool land)
        {
            frontier.Clear();
            frontier.Add(start);
            labels[start] = label;
            Span<int> neighbors = stackalloc int[4];
            for (int cursor = 0; cursor < frontier.Count; cursor++)
            {
                int count = _grid.CardinalNeighbors(frontier[cursor], neighbors);
                foreach (int adjacent in neighbors[..count])
                {
                    if (labels[adjacent] != 0 || (_surfaceSamples[adjacent] >= 0) != land)
                        continue;
                    frontier.Add(adjacent);
                    labels[adjacent] = label;
                }
            }
        }
    }

    internal static bool IsOuterOcean(Vector2 point) => point.LengthSquared() >= DeepOceanRadius * DeepOceanRadius;

    private double SurfaceHeight(Vector2 point)
    {
        float radius = point.Length();
        if (radius >= LandEnvelopeRadius)
            return EdgeSeafloorHeight;

        var bend = CoastBend(point);
        double height = MainlandHeight(point, bend);
        if (_offshorePatch is { } patch)
        {
            double patchHeight = (1 - Math.Sqrt(patch.DistanceSquared(point + bend * 23))) * 0.31;
            height = Math.Max(height, patchHeight + _shoreDetail.GetNoise2Dv(point) * 0.040);
        }
        return Lerp(height, EdgeSeafloorHeight, SmoothStep(CoastalFadeStart, LandEnvelopeRadius, radius));
    }

    private void ShapeSeafloor()
    {
        // Measure from the final land mask so the shallow band still follows beaches and inlets.
        var distances = new float[_surfaceSamples.Length];
        for (int index = 0; index < distances.Length; index++)
            distances[index] = _surfaceSamples[index] >= 0 ? 0 : float.PositiveInfinity;
        int width = _grid.Size.X;
        int height = _grid.Size.Y;
        float horizontal = _grid.SampleScale.X;
        float vertical = _grid.SampleScale.Y;
        float diagonal = _grid.SampleScale.Length();
        Sweep(0, height, 0, width, 1);
        Sweep(height - 1, -1, width - 1, -1, -1);

        const double maxShelfWidth = 52;
        const double depthPerUnit = 0.10;
        double shelfLimit = Math.Ceiling(-EdgeSeafloorHeight * maxShelfWidth / depthPerUnit);
        float halfTile = Math.Min(horizontal, vertical) * 0.5f;
        Parallel.For(0, distances.Length, index =>
        {
            if (distances[index] == 0)
                return;
            float shoreDistance = Math.Max(1, distances[index] - halfTile);
            // Past the shelf, relief and rim blending are already zero and depth is clamped.
            if (shoreDistance >= shelfLimit)
            {
                _surfaceSamples[index] = EdgeSeafloorHeight;
                return;
            }
            var point = _grid.Sample(_grid.CellAt(index));
            float radius = point.Length();
            if (radius >= DeepOceanRadius)
                return;
            double shelf = Lerp(10, maxShelfWidth, ShelfWidth(point));
            // Underwater terrain cuts through the bands in deeper channels and raises broad shoals.
            var currentPoint = RotateWithRidge(point) * new Vector2(0.68f, 1.15f);
            double bankRelief = _seafloorRelief.GetNoise2Dv(currentPoint);
            double reliefWeight = SmoothStep(4, 24, shoreDistance) * (1 - SmoothStep(88, 140, shoreDistance));
            double depth = depthPerUnit * shoreDistance / shelf;
            if (reliefWeight > 0)
                depth += (bankRelief * 0.19 + _shoreDetail.GetNoise2Dv(point) * 0.019) * reliefWeight;
            depth = Math.Clamp(depth, 0.008, -EdgeSeafloorHeight);

            // Round the middle band between nearby headlands, but don't draw a ring across open sea.
            double rimWeight = SmoothStep(325, 390, radius) * (1 - SmoothStep(55, 119, shoreDistance));
            if (rimWeight > 0)
            {
                var rimPoint = point * (FootprintRadius / radius);
                double shelfBreak = Lerp(389, 423, ShelfWidth(rimPoint)) - bankRelief * 19;
                double radialDepth = Lerp(0.13, -EdgeSeafloorHeight, SmoothStep(shelfBreak - 25, shelfBreak + 25, radius));
                depth = Lerp(depth, Math.Min(depth, radialDepth), rimWeight);
            }
            // Leave room past the dry-land envelope for the headlands' shelves to round the rim.
            double outerFalloff = SmoothStep(442 + bankRelief * 12, DeepOceanRadius, radius);
            depth = Math.Max(depth, -EdgeSeafloorHeight * outerFalloff);
            _surfaceSamples[index] = -depth;
        });

        void Sweep(int firstRow, int endRow, int firstColumn, int endColumn, int step)
        {
            int rowOffset = width * step;
            for (int y = firstRow; y != endRow; y += step)
            {
                for (int x = firstColumn; x != endColumn; x += step)
                {
                    int index = y * width + x;
                    if (distances[index] == 0)
                        continue;
                    if (x != firstColumn)
                        Relax(index, index - step, horizontal);
                    if (y == firstRow)
                        continue;
                    int adjacent = index - rowOffset;
                    Relax(index, adjacent, vertical);
                    if (x > 0)
                        Relax(index, adjacent - 1, diagonal);
                    if (x + 1 < width)
                        Relax(index, adjacent + 1, diagonal);
                }
            }
        }

        void Relax(int index, int adjacent, float step) =>
            distances[index] = Math.Min(distances[index], distances[adjacent] + step);
    }

    private Vector2 CoastBend(Vector2 point) =>
        new(_uplands.GetNoise2Dv(point), _uplands.GetNoise2Dv(point + new Vector2(241, -389)));

    private double ShelfWidth(Vector2 point) => SmoothStep(-0.55, 0.55, _shelfWidth.GetNoise2Dv(point));

    internal double BeachShelterAt(Vector2I cell) => ShelfWidth(_grid.Sample(cell));

    internal double BeachPocketAt(Vector2I cell) => _coastalRelief.GetNoise2Dv(_grid.Sample(cell) + _landOffset);

    private double MainlandHeight(Vector2 point) => MainlandHeight(point, CoastBend(point));

    private double MainlandHeight(Vector2 point, Vector2 bend)
    {
        double height = MainlandHeightSample(point, bend);
        double shoreWeight = 1 - SmoothStep(0.05, 0.12, Math.Abs(height));
        if (shoreWeight <= 0)
            return height;

        // Round narrow capes and inlets in the height field, before rasterizing beaches.
        // Sample in world space so the smoothing stays consistent at different map sizes.
        double sum = height * 2;
        foreach (var direction in TerrainGrid.Cardinal)
        {
            var sample = point + (Vector2)direction * ShoreSmoothingRadius;
            sum += MainlandHeightSample(sample, CoastBend(sample));
        }
        return Lerp(height, sum / 6, shoreWeight * Lerp(0.37, 0.65, ShelfWidth(point)));
    }

    private double MainlandHeightSample(Vector2 point, Vector2 bend)
    {
        var warped = point + bend * 48;
        double shelf = (1 - Math.Sqrt(_mainlandCore.DistanceSquared(warped))) * 0.52;
        // Warp the circular arcs less than the interior to keep the outer sweep readable.
        var rimPoint = point + bend * 17;
        float radius = rimPoint.Length();
        if (radius > 146)
        {
            double arcHeight = double.NegativeInfinity;
            foreach (var arc in _coastalArcs)
                arcHeight = Math.Max(arcHeight, arc.HeightAt(rimPoint, radius));
            shelf = -SmoothMinimum(-shelf, -arcHeight, 0.075);
        }
        double outline = _continents.GetNoise2Dv(warped + _landOffset);
        double coastalShape = _coves.GetNoise2Dv(warped - _landOffset);
        double cove = SmoothStep(0.05, 0.70, -coastalShape) * 0.092;
        double outerCoast = SmoothStep(310, 389, radius);
        double height = shelf + outline * Lerp(0.119, 0.054, outerCoast) - cove * Lerp(1, 0.53, outerCoast);
        foreach (var inlet in _inlets)
        {
            double cut = (Math.Sqrt(inlet.DistanceSquared(warped)) - 1) * 0.42;
            height = SmoothMinimum(height, cut, 0.09);
        }
        double nearEdge = 1 - SmoothStep(0.025, 0.13, Math.Abs(height));
        if (nearEdge > 0)
        {
            // Concentrate larger rock noses and notches in clusters, not at every point on the contour.
            var edgePoint = warped + bend.Orthogonal() * 34;
            float edgeRelief = _coastalRelief.GetNoise2Dv(edgePoint + _landOffset);
            double ledges = Math.Sign(edgeRelief) * SmoothStep(0.08, 0.63, Math.Abs(edgeRelief)) * 0.090;
            double detail = _shoreDetail.GetNoise2Dv(edgePoint) * 0.052;
            height += (ledges + detail) * nearEdge;
        }
        return Math.Clamp(height, EdgeSeafloorHeight, 0.60);
    }

    internal bool IsWater(Vector2I cell) =>
        !_grid.Bounds.HasPoint(cell) || _surfaceSamples[_grid.Index(cell)] < 0;

    internal double UplandHeight(Vector2I cell) =>
        _grid.Bounds.HasPoint(cell) ? _uplandSamples[_grid.Index(cell)] : EdgeSeafloorHeight * 0.34;

    internal double MountainHeightAt(int index)
    {
        if (_mountainSampleStep == Vector2I.Zero)
            return _uplandSamples[index];

        int width = _grid.Size.X;
        int column = index % width;
        int west = Math.Min(column, _mountainSampleStep.X);
        int east = Math.Min(width - 1 - column, _mountainSampleStep.X);
        int north = Math.Max(0, index / width - _mountainSampleStep.Y) * width + column;
        int south = Math.Min(_grid.Size.Y - 1, index / width + _mountainSampleStep.Y) * width + column;
        // A weighted neighborhood keeps the broad ridge while softening tile-sized notches.
        double smoothed = (Row(north) + 2 * Row(index) + Row(south)) / 16;
        return Lerp(_uplandSamples[index], smoothed, 0.7);

        double Row(int center) =>
            _uplandSamples[center - west] + 2 * _uplandSamples[center] + _uplandSamples[center + east];
    }

    private double SampleUpland(int index)
    {
        double coastHeight = _surfaceSamples[index];
        if (coastHeight <= 0.025)
            return coastHeight * 0.34;
        var point = _grid.Sample(_grid.CellAt(index));
        float relief = _elevation.GetNoise2Dv(point);
        double inland = SmoothStep(0.025, 0.17, coastHeight);
        float detail = _hillDetail.GetNoise2Dv(point);
        double hills = _uplands.GetNoise2Dv(point + _landOffset + new Vector2(detail, relief) * 18);
        var ridgePoint = RotateWithRidge(point) * new Vector2(0.53f, 1.45f) + new Vector2(detail, (float)hills) * 18;
        double ridge = 1.0 - Math.Abs(_ridgeNoise.GetNoise2Dv(ridgePoint));
        double crest = SmoothStep(0.58, 0.96, ridge) * SmoothStep(-0.13, 0.31, hills) * 0.18;
        return coastHeight * 0.32 + inland * (0.15 + hills * 0.32 + detail * 0.11 + crest);
    }

    private Vector2 RotateWithRidge(Vector2 point) =>
        new(point.X * _ridgeRotation.X - point.Y * _ridgeRotation.Y,
            point.X * _ridgeRotation.Y + point.Y * _ridgeRotation.X);

    internal static FastNoiseLite MakeNoise(int seed, float frequency, int octaves = 3) => new()
    {
        Seed = seed,
        NoiseType = FastNoiseLite.NoiseTypeEnum.SimplexSmooth,
        Frequency = frequency,
        FractalType = FastNoiseLite.FractalTypeEnum.Fbm,
        FractalOctaves = octaves,
        FractalGain = 0.4f
    };
}
