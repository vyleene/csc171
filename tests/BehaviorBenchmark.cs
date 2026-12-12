using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using Godot;
using Kinfield.Chunks;
using Kinfield.Entities;
using Kinfield.People;
using Kinfield.Simulation;

namespace Kinfield.Tests;

public partial class BehaviorBenchmark : Node
{
    private const int Hz = 60;
    private readonly Dictionary<long, Track> _tracks = [];
    private readonly Dictionary<string, Totals> _populations = [];
    private readonly Dictionary<(string Population, string Action), Trips> _actions = [];
    private readonly Dictionary<(string Population, string Action, Vector2I Tile), List<Arrival>> _arrivals = [];
    private readonly Dictionary<(string Population, Vector2I A, Vector2I B, Vector2I C, Vector2I D), SegmentUse> _segments = [];
    private readonly Dictionary<(string Population, Vector2I Tile), int> _occupied = [];
    private readonly Dictionary<(string Population, Vector2I Tile), int> _destinations = [];
    private int _tick;

    public override void _Ready()
    {
        try
        {
            var options = OS.GetCmdlineUserArgs().Select(argument => argument.Split('=', 2))
                .Where(pair => pair.Length == 2).ToDictionary(pair => pair[0], pair => pair[1]);
            string seed = options.GetValueOrDefault("seed", "kinfield");
            int size = int.Parse(options.GetValueOrDefault("size", "256"), CultureInfo.InvariantCulture);
            int seconds = int.Parse(options.GetValueOrDefault("seconds", "600"), CultureInfo.InvariantCulture);
            int humans = int.Parse(options.GetValueOrDefault("humans", "0"), CultureInfo.InvariantCulture);
            if (size is < 32 or > 512 || seconds <= 0 || humans < 0)
                throw new ArgumentException("Use size=32..512, seconds>0, and humans>=0 (0 keeps the normal founders).");

            // Main initializes the same world and region catalogs used by the UI. Drive only its simulation clock.
            var main = GD.Load<PackedScene>("res://Main.tscn").Instantiate();
            AddChild(main);
            var world = main.Get("_world").As<WorldChunks>();
            var bounds = world.Generate(seed, new Vector2I(size, size));
            using var probe = new SimulationStressProbe();
            if (!probe.Populate(world, bounds, humans, 0, 0))
                throw new InvalidOperationException("Could not spawn the requested human population.");

            var initial = probe.Population(world);
            var people = world.GetHumans().Environment.Humans;
            var wildlife = world.GetAnimals();
            GD.Print($"BENCHMARK_START {seed} size={size} seconds={seconds} population={initial}");
            for (_tick = 1; _tick <= checked(seconds * Hz); _tick++)
            {
                world.AdvanceSimulation(1.0 / Hz);
                foreach (var human in people)
                {
                    if (human.Death != HumanDeath.None || human.IsIndoors)
                        continue;
                    var action = human.Action;
                    var context = _tick % Hz == 0 && action == HumanActionKind.Roam
                        ? HumanRoamContext(human) : null;
                    Observe(human.PopulationId, "Human", ActionNames[(int)(action ?? HumanActionKind.Idle)],
                        human.Motion.Tile, HumanMotion.Cell(human.Motion.Position),
                        human.Motion.IsMoving && action is not (HumanActionKind.Hunt or HumanActionKind.TameLivestock)
                            ? human.Destination : null, context: context);
                }
                foreach (var member in wildlife.Ground.Members)
                {
                    var animal = member.Agent;
                    Observe(member.Id, animal.Pasture == null ? "Ground" : "Livestock", GroundNames[(int)animal.Action],
                        animal.Tile, (Vector2I)animal.Position.Round(), animal.RouteDestination, context: animal.DisplayName);
                }
                foreach (var member in wildlife.Flying.Members)
                {
                    var bird = member.Agent;
                    var cell = (Vector2I)bird.Position.Round();
                    Observe(member.Id, "Bird", "FlightLeg", cell, cell,
                        bird.IsPerched ? null : bird.Destination, flight: true, context: bird.Profile.Name);
                }
                if (_tick % Hz == 0)
                    SummarizeSnapshot();
            }
            GD.Print("ROUTE_CONTROL " + JsonSerializer.Serialize(RouteControl()));
            GD.Print("BEHAVIOR_RESULT " + JsonSerializer.Serialize(new
            {
                seed, size, seconds, hz = Hz, requestedHumans = humans,
                initial = initial.ToDictionary(entry => entry.Key.AsString(), entry => entry.Value.AsInt32()),
                final = probe.Population(world).ToDictionary(entry => entry.Key.AsString(), entry => entry.Value.AsInt32()),
                populations = _populations.OrderBy(entry => entry.Key).Select(entry => new
                {
                    population = entry.Key, stats = entry.Value,
                }),
                actions = _actions.OrderBy(entry => entry.Key.Population).ThenByDescending(entry => entry.Value.Completed)
                    .Select(entry => new { population = entry.Key.Population, action = entry.Key.Action, stats = entry.Value }),
            }));
            GetTree().Quit();
        }
        catch (Exception error)
        {
            GD.PushError(error.ToString());
            GetTree().Quit(1);
        }
    }

    private static readonly string[] ActionNames = Enum.GetNames<HumanActionKind>();
    private static readonly string[] GroundNames = Enum.GetNames<GroundAnimalAction>();

    private static string HumanRoamContext(HumanAgent human)
    {
        if (human.Village is not { } village)
            return "no village";
        var hub = village.Homes.FirstOrDefault(site => site.Complete)?.Access ?? village.Stockpile;
        return human.FamilyHome is { } family ? $"hub={hub}, family={family}" : $"hub={hub}";
    }

    private void Observe(long id, string population, string action, Vector2I anchor, Vector2I cell, Vector2I? goal,
        bool flight = false, string context = null)
    {
        if (!flight && goal == anchor)
            goal = null;
        if (!_tracks.TryGetValue(id, out var track))
            _tracks.Add(id, track = new());
        bool continuous = track.Tick == _tick - 1 && track.Population == population;
        bool step = continuous && anchor != track.Anchor
            && Math.Abs(anchor.X - track.Anchor.X) <= 1 && Math.Abs(anchor.Y - track.Anchor.Y) <= 1;
        if (continuous && !flight && step)
            RecordStep(track, population, id, anchor);
        else if (!continuous || (!flight && anchor != track.Anchor))
            track.Recent.Clear();

        var trip = continuous ? track.Trip : null;
        if (trip != null)
        {
            if (flight && trip.Goal != goal && anchor == trip.Goal)
                Complete(population, id, trip);
            if (!flight && step)
            {
                trip.Path.Add(anchor);
                if (anchor == trip.Goal)
                    Complete(population, id, trip);
            }
            if (trip.Goal != goal || trip.Action != action || (!flight && anchor == trip.Goal))
                trip = null;
        }
        if (trip == null && goal is { } destination)
        {
            // A bird's leg may change on the same tick it reaches the previous perch.
            var origin = flight && continuous ? track.Anchor : anchor;
            if (flight && continuous && track.Trip is { } previous)
                origin = previous.Goal;
            trip = new(action, destination, [origin]);
        }
        track.Trip = trip;
        track.Population = population;
        track.Anchor = anchor;
        track.Tick = _tick;

        if (_tick % Hz != 0)
            return;
        track.Context = context;
        // A flying bird above a tile is not occupying the perch.
        if (!flight || goal == null)
            _occupied[(population, cell)] = _occupied.GetValueOrDefault((population, cell)) + 1;
        if (goal is { } target)
            _destinations[(population, target)] = _destinations.GetValueOrDefault((population, target)) + 1;
    }

    private void RecordStep(Track track, string population, long id, Vector2I anchor)
    {
        var recent = track.Recent;
        if (recent.Count == 0 || _tick - track.LastStep > 5 * Hz)
        {
            recent.Clear();
            recent.Add(track.Anchor);
        }
        track.LastStep = _tick;
        recent.Add(anchor);
        if (recent.Count < 4)
            return;
        var key = (population, recent[0], recent[1], recent[2], recent[3]);
        recent.RemoveAt(0);
        var last = _segments.GetValueOrDefault(key);
        var totals = Population(population);
        totals.Segments++;
        int peerTick = last.Id == id ? last.PeerTick : last.Tick;
        if (peerTick > 0 && _tick - peerTick <= 10 * Hz)
            totals.ReusedSegments++;
        _segments[key] = new(id, _tick, peerTick);
    }

    private void Complete(string population, long id, Trip trip)
    {
        var actionKey = (population, trip.Action);
        if (!_actions.TryGetValue(actionKey, out var stats))
            _actions.Add(actionKey, stats = new());
        stats.Completed++;
        var key = (population, trip.Action, trip.Goal);
        if (!_arrivals.TryGetValue(key, out var arrivals))
            _arrivals.Add(key, arrivals = []);
        arrivals.RemoveAll(arrival => _tick - arrival.Tick > 30 * Hz || arrival.Id == id);
        if (arrivals.Count > 0)
        {
            stats.SharedGoal++;
            if (arrivals.Any(arrival => arrival.Path.SequenceEqual(trip.Path)))
                stats.IdenticalRoute++;
            if (trip.Path.Count >= 4 && arrivals.Any(arrival => arrival.Path.Count >= 4
                && arrival.Path[0] != trip.Path[0] && arrival.Path.TakeLast(4).SequenceEqual(trip.Path.TakeLast(4))))
                stats.MergedFromDifferentStarts++;
        }
        arrivals.Add(new(id, _tick, trip.Path));
    }

    private void SummarizeSnapshot()
    {
        foreach (var (key, count) in _occupied)
        {
            var totals = Population(key.Population);
            totals.OccupantSamples += count;
            if (count > 1)
                totals.SharedOccupantSamples += count;
            totals.PeakOccupants = Math.Max(count, totals.PeakOccupants);
        }
        foreach (var (key, count) in _destinations)
        {
            var totals = Population(key.Population);
            totals.DestinationSamples += count;
            if (count > 1)
                totals.SharedDestinationSamples += count;
            if (count > totals.PeakDestinationCount)
            {
                totals.PeakDestinationCount = count;
                totals.PeakDestination = key.Tile.ToString();
                totals.PeakSecond = _tick / Hz;
                totals.PeakActions = string.Join("; ", _tracks.Values
                    .Where(track => track.Tick == _tick && track.Population == key.Population && track.Trip?.Goal == key.Tile)
                    .GroupBy(track => (track.Trip.Action, track.Context))
                    .Select(group => $"{group.Key.Action} [{group.Key.Context ?? "-"}]: {group.Count()}"));
            }
        }
        _occupied.Clear();
        _destinations.Clear();
    }

    private Totals Population(string name)
    {
        if (!_populations.TryGetValue(name, out var totals))
            _populations.Add(name, totals = new());
        return totals;
    }

    private static object RouteControl()
    {
        var motion = new HumanMotion(Vector2I.Zero, OpenGrid);
        var goal = new Vector2I(8, 3);
        var starts = new[] { Vector2I.Zero, new Vector2I(0, 1), new Vector2I(0, 2), new Vector2I(0, 3) };
        var people = starts.Select(start => motion.SearchFrom(start).RouteTo(goal, 16)).ToArray();
        var wildlife = starts.Select(start => motion.SearchFrom(start).Navigation.FindRoute(start, tile => tile == goal, 16))
            .ToArray();
        Vector2I[] foodStarts = [new(-1, 0), new(1, 0)];
        Vector2I[] forage = [new(0, -3), new(0, 3)];
        var navigation = motion.Search().Navigation;
        var foodChoices = foodStarts.Select(start => navigation.FindRoute(start, forage.Contains, 16)[^1]).ToArray();
        var otherMeal = navigation.FindRoute(foodStarts[1], forage.Contains, 16, goalPenalty: tile => tile == foodChoices[0] ? 6 : 0);
        var onlyMeal = navigation.FindRoute(foodStarts[1], tile => tile == foodChoices[0], 16, goalPenalty: _ => 6);
        if (otherMeal == null || otherMeal[^1] == foodChoices[0] || onlyMeal == null)
            throw new InvalidOperationException("Forage should favor an open alternative without rejecting the only meal.");

        var varied = new HashSet<string>();
        for (int seed = 0; seed < 16; seed++)
        {
            var traveler = new HumanMotion(starts[0], OpenGrid, routeSeed: seed);
            if (!traveler.Travel(goal, 1, traveler.Search()))
                throw new InvalidOperationException("The open route was rejected.");
            List<Vector2I> steps = [];
            double distance = 0;
            while (traveler.IsMoving)
            {
                distance += traveler.Advance(2);
                steps.Add(traveler.Tile);
            }
            if (traveler.Tile != goal || steps.Count != 8 || Math.Abs(distance - (5 + 3 * Math.Sqrt(2))) > 0.001)
                throw new InvalidOperationException("Route variation changed distance, steps, or destination.");
            varied.Add(Format(steps));
        }
        if (varied.Count < 2)
            throw new InvalidOperationException("Equal-cost traveled routes did not vary by agent seed.");

        var occupiedPerch = new Vector2I(4, 0);
        var openPerch = new Vector2I(2, 3);
        var bird = new FlyingAnimalMotion(Vector2I.Zero, [occupiedPerch, openPerch], new EntityFlight(),
            2.5f, new Random(0), perch => perch == occupiedPerch);
        var fallback = new FlyingAnimalMotion(Vector2I.Zero, [occupiedPerch], new EntityFlight(),
            2.5f, new Random(0), _ => true);
        bird.Start();
        fallback.Start();
        if (bird.Destination != openPerch || !fallback.Airborne || fallback.Destination != occupiedPerch)
            throw new InvalidOperationException("Flight should prefer open perches without blocking the only leg.");

        static bool OpenGrid(Vector2I tile) => Math.Abs(tile.X) <= 16 && Math.Abs(tile.Y) <= 16;
        static string Format(IEnumerable<Vector2I> route) => string.Join(" ", route);
        return new { starts = starts.Select(tile => tile.ToString()), goal = goal.ToString(),
            human = people.Select(Format), ground = wildlife.Select(Format),
            foodStarts = foodStarts.Select(tile => tile.ToString()), forage = forage.Select(tile => tile.ToString()),
            chosenForage = foodChoices.Select(tile => tile.ToString()), alternateForage = otherMeal[^1].ToString(),
            distinctTraveledRoutes = varied.Count, preferredPerch = bird.Destination.ToString() };
    }

    private sealed class Track
    {
        internal string Population;
        internal string Context;
        internal int Tick;
        internal Vector2I Anchor;
        internal Trip Trip;
        internal int LastStep;
        internal readonly List<Vector2I> Recent = new(4);
    }

    private sealed record Trip(string Action, Vector2I Goal, List<Vector2I> Path);
    private sealed record Arrival(long Id, int Tick, List<Vector2I> Path);
    private readonly record struct SegmentUse(long Id, int Tick, int PeerTick);

    private sealed class Trips
    {
        public int Completed { get; set; }
        public int SharedGoal { get; set; }
        public int IdenticalRoute { get; set; }
        public int MergedFromDifferentStarts { get; set; }
    }

    private sealed class Totals
    {
        public int OccupantSamples { get; set; }
        public int SharedOccupantSamples { get; set; }
        public int PeakOccupants { get; set; }
        public int DestinationSamples { get; set; }
        public int SharedDestinationSamples { get; set; }
        public int PeakDestinationCount { get; set; }
        public string PeakDestination { get; set; }
        public int PeakSecond { get; set; }
        public string PeakActions { get; set; }
        public int Segments { get; set; }
        public int ReusedSegments { get; set; }
    }
}
