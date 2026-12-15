using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Godot;
using Kinfield.Entities;
using Kinfield.People;
using static Kinfield.People.FamilyObservation;

namespace Kinfield.Chunks;

// One attempt owns its directory. Observation never consumes simulation randomness.
internal sealed class StudyRecorder : IDisposable
{
    internal const int Year = 2160;
    private readonly string _dir;
    private readonly HumanEnvironment _env;
    private readonly Dictionary<string, object> _manifest;
    private readonly Dictionary<string, StreamWriter> _files = [];
    private readonly Dictionary<string, int> _actions = [], _settlements = [];
    private readonly Dictionary<int, int> _events = [];
    private readonly Stopwatch _timer = new();
    private int _event, _check, _ledgerCursor, _alive;
    private long _personTicks, _tick;
    private long? _extinction;
    private readonly Dictionary<long, PopulationLedger.Event> _entries = [], _deaths = [];
    private readonly bool _logged;
    private static readonly JsonSerializerOptions Json = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    internal StudyRecorder(string directory, HumanEnvironment env, Dictionary<string, object> manifest, string trace)
    {
        _env = env;
        _dir = directory;
        _manifest = manifest;
        _logged = trace != "off";
        _env.DetailedChecks = trace == "full";
    }

    internal static string Hash(byte[] data) => Convert.ToHexString(SHA256.HashData(data));
    private static string Fingerprint(object data) => Hash(JsonSerializer.SerializeToUtf8Bytes(data, Json));
    private static int[] Skills(HumanAgent h) => Enum.GetValues<HumanSkill>().Select(s => h.Skills[s]).ToArray();
    private static int[] Scores(HumanAttributes a) => [a.Curiosity, a.Endurance, a.Strength, a.Intelligence,
        a.Sociability, a.Generosity, a.Courage, a.Diligence, a.Recall, a.Vitality, a.Dexterity, a.Empathy];
    private static ulong[] States(HumanTrait flags) => HumanGenetics.TraitLoci.Select(l => (ulong)(flags & l)).ToArray();
    private static long Tick(double seconds) => (long)Math.Round(seconds * 60);

    internal void Start()
    {
        Manifest("running");
        foreach (string name in new[] { "census", "people", "events", "checks", "candidates", "settlements", "actions" })
            _files[name] = new(Path.Combine(_dir, name + ".jsonl"));
        _files["frames"] = new(Path.Combine(_dir, "frames.csv"));
        _files["frames"].WriteLine("tick,living,interval_us");
        var founders = _env.Humans;
        if (founders.Count != 22 || founders.Any(h => h.Life.Age != HumanLife.AdultAge || h.Female != (h.Id % 2 == 0)
            || Skills(h).Any(x => x != 0))) throw new InvalidDataException("Unexpected founder setup.");
        var initial = founders.Select(h => new
        {
            age = h.Life.Age, attributes = Scores(h.Attributes), fatigue = h.Needs.Fatigue, h.Female,
            health = h.Needs.Health, hp = h.Needs.HP.Current, hunger = h.Needs.Hunger, h.Id,
            h.PopulationId, skills = Skills(h), tile = Cell(h.Motion.Tile), traits = (ulong)h.Traits,
        }).ToArray();
        File.WriteAllBytes(Path.Combine(_dir, "founders.json"), JsonSerializer.SerializeToUtf8Bytes(initial, Json));
        _manifest["founderHash"] = Fingerprint(initial);
        _manifest["catalog"] =
            HumanTraits.Catalog.Select(t => new { t.Name, bit = t.Icon, opposite = (ulong)t.Opposite,
            rarity = t.Rarity.ToString() }).ToArray();
        _manifest["catalogHash"] = Fingerprint(_manifest["catalog"]);
        _manifest["loci"] = HumanGenetics.TraitLoci.Select(l => (ulong)l).ToArray();
        _manifest["scores"] = typeof(HumanAttributes).GetProperties().Select(p => p.Name).ToArray();
        _manifest["skills"] = Enum.GetNames<HumanSkill>();
        if (_logged)
        {
            _env.RecordOpportunity = Opportunity;
            _env.RecordBirth = Birth;
            _env.RecordOutcome = (kind, status) =>
            {
                string key = $"{status}.{kind}";
                _actions[key] = _actions.GetValueOrDefault(key) + 1;
            };
            _env.RecordFamilyEvent = (kind, _, _) => _settlements[kind] = _settlements.GetValueOrDefault(kind) + 1;
        }
        UpdateLedger();
        Census();
        Manifest("running");
        _timer.Start();
    }

    private void Write(string name, object data) => _files[name].WriteLine(JsonSerializer.Serialize(data, Json));

    private void Opportunity(FamilyObservation check)
    {
        _check++;
        var v = check.Village;
        Write("checks", new
        {
            check = _check, tick = _tick + 1, time = _env.Time,
            village = v == null ? null : Cell(v.FoundingSite), residents = check.Members.Length,
            beds = v?.Beds ?? 0, spare = (v?.Beds ?? 0) - check.Members.Length,
            check.Cooldown, check.Remaining, check.ReadyWomen, check.ReadyMen, check.Failed,
            eligible = check.Candidates.Count, check.Total, check.Draw, check.Mother, check.Father, check.Probability,
            eventId = check.Mother.HasValue ? _event + 1 : (int?)null,
        });
        if (_env.DetailedChecks) Write("candidates", new { check = _check, detail = check.Detail() });
    }

    private void Birth(HumanAgent mother, HumanAgent father, int choices, double probability, int count)
    {
        int[] children = Enumerable.Range(_env.Humans.Count, count).ToArray();
        _event++;
        foreach (int child in children) _events.Add(child, _event);
        Write("events", new { eventId = _event, tick = _tick + 1, check = _check, mother = mother.Id,
            father = father.Id, children, choices, probability });
    }

    private void UpdateLedger()
    {
        var ledger = _env.Ledger.Events;
        while (_ledgerCursor < ledger.Count)
        {
            var e = ledger[_ledgerCursor++];
            if (e.Species != HumanEntityProfile.Name) continue;
            if (e.Kind == "death") { _deaths.Add(e.Id, e); _alive--; }
            else { _entries.Add(e.Id, e); _alive++; }
        }
        if (_alive == 0) _extinction ??= _tick;
    }

    internal void AfterTick(long tick)
    {
        if (tick != _tick + 1) throw new InvalidOperationException("Study tick gap.");
        _tick = tick;
        _personTicks += _alive;
        UpdateLedger();
        if (tick % Year == 0) Census();
    }

    internal void Frame(long microseconds) =>
        _files["frames"].WriteLine(FormattableString.Invariant($"{_tick},{_alive},{microseconds}"));

    private void Census()
    {
        int year = (int)(_tick / Year);
        var people = _env.Humans;
        var living = people.Where(h => h.Death == HumanDeath.None).ToArray();
        if (living.Length != _alive || people.Count != _entries.Count) throw new InvalidDataException("Ledger mismatch.");
        var villages = living.Where(h => h.Village != null).GroupBy(h => h.Village).Select(group =>
        {
            var v = group.Key;
            return new
            {
                site = Cell(v.FoundingSite), members = group.Select(h => h.Id), depots = v.Depots.Count,
                sharedFood = v.Shared.Food, householdFood = v.Homes.Sum(home => home.Stored.Food),
                homes = v.Homes.Count(home => home.Complete), beds = v.Beds,
                occupied = group.Count(h => h.Home is { Complete: true } && v.Homes.Contains(h.Home)),
            };
        }).ToArray();
        Write("settlements", new { year, tick = _tick, count = villages.Length, villages,
            changes = _logged ? _settlements : null });
        if (_logged) Write("actions", new { year, tick = _tick, personTicks = _personTicks, counts = _actions });
        Write("census", new
        {
            year, tick = _tick, living = _alive, births = people.Count - 22, deaths = _deaths.Count,
            deathCauses = _deaths.Values.GroupBy(e => e.Detail).ToDictionary(g => g.Key, g => g.Count()),
            extinctionTick = _extinction, personTicks = _personTicks, villages = villages.Length,
            sharedFood = villages.Sum(v => v.sharedFood), householdFood = villages.Sum(v => v.householdFood),
            beds = villages.Sum(v => v.beds), occupied = villages.Sum(v => v.occupied), homes = villages.Sum(v => v.homes),
            carriers = HumanTraits.Catalog.Select(d => living.Count(h => h.Traits.Has(d.Trait))),
            stateHash = Fingerprint(living.Select(h => new { h.Id, h.Needs.Health, h.Needs.Hunger, h.Needs.Fatigue,
                h.Motion.Position.X, h.Motion.Position.Y, skills = Skills(h), action = h.Action?.ToString(),
                village = h.Village == null ? null : Cell(h.Village.FoundingSite) })),
        });
        _personTicks = 0;
        _actions.Clear();
        _settlements.Clear();
        foreach (var file in _files.Values) file.Flush();
    }

    private object Transmission(HumanAgent h)
    {
        var r = h.Inheritance;
        if (r == null) return null;
        var a = h.Parents[0];
        var b = h.Parents[1];
        var maternal = Scores(a.Attributes);
        var paternal = Scores(b.Attributes);
        var before = (a.Traits & ~r.FatherTraits) | (b.Traits & r.FatherTraits);
        return new
        {
            fatherScores = r.FatherAttributes, mutationMask = r.MutatedAttributes, steps = r.Steps ?? new sbyte[12],
            scoresBefore = maternal.Select((x, i) => (r.FatherAttributes & (1 << i)) == 0 ? x : paternal[i]),
            fatherTraits = (ulong)r.FatherTraits, redrawMask = (ulong)r.Rerolled, statesBefore = States(before),
        };
    }

    internal void Complete()
    {
        _timer.Stop();
        if (_tick != (int)_manifest["years"] * Year) throw new InvalidDataException("Wrong study horizon.");
        foreach (var h in _env.Humans)
        {
            var entry = _entries[h.PopulationId];
            bool dead = _deaths.TryGetValue(h.PopulationId, out var death);
            Write("people", new
            {
                h.Id, h.PopulationId, h.Female, origin = h.Origin.ToString(), h.Generation,
                entryTick = Tick(entry.Time), tile = Cell(entry.Tile), deathTick = dead ? Tick(death.Time) : (long?)null,
                cause = dead ? death.Detail : null, parents = h.Parents.Select(p => p.Id),
                eventId = _events.TryGetValue(h.Id, out int id) ? id : (int?)null,
                h.ProfileSeed, scores = Scores(h.Attributes), traits = (ulong)h.Traits, states = States(h.Traits),
                transmission = Transmission(h), skillsAtEnd = Skills(h),
            });
        }
        using var text = new StringWriter();
        _env.Ledger.WriteCsv(text);
        _manifest["ledgerHash"] = Hash(Encoding.UTF8.GetBytes(text.ToString()));
        foreach (var file in _files.Values) file.Dispose();
        _manifest["checksums"] = Directory.GetFiles(_dir).Where(f => Path.GetFileName(f) != "manifest.json")
            .ToDictionary(Path.GetFileName, f => { using var stream = File.OpenRead(f); return Convert.ToHexString(SHA256.HashData(stream)); });
        Manifest("complete");
    }

    internal void Fail(Exception error)
    {
        _manifest["error"] = error.ToString();
        Manifest("failed");
    }

    private void Manifest(string status)
    {
        _manifest["status"] = status;
        _manifest["lastTick"] = _tick;
        _manifest["runtimeSeconds"] = _timer.Elapsed.TotalSeconds;
        using var process = Process.GetCurrentProcess();
        _manifest["peakWorkingSetBytes"] = process.PeakWorkingSet64;
        File.WriteAllText(Path.Combine(_dir, "manifest.json"), JsonSerializer.Serialize(_manifest, Json));
    }

    public void Dispose()
    {
        _env.RecordOpportunity = null;
        _env.RecordBirth = null;
        _env.RecordOutcome = null;
        _env.RecordFamilyEvent = null;
        _env.DetailedChecks = false;
        foreach (var file in _files.Values) file.Dispose();
    }
}
