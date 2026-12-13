using System;
using System.Collections.Generic;

namespace Kinfield.People;

// Primary jobs persist between actions. All trades can deliver supplies.
internal enum HumanWork { Foraging, Farming, Livestock, Materials, Construction, Hauling }

internal sealed class VillageJobs
{
    // Cover all five trades first, then favor food production.
    private static readonly HumanWork[] Rotation =
    [
        HumanWork.Foraging, HumanWork.Materials, HumanWork.Farming, HumanWork.Construction, HumanWork.Livestock,
        HumanWork.Farming, HumanWork.Foraging, HumanWork.Materials, HumanWork.Farming, HumanWork.Construction,
    ];

    private readonly List<HumanAgent> _adults = [];
    private readonly int[] _assigned = new int[(int)HumanWork.Hauling + 1];
    private readonly int[] _active = new int[(int)HumanWork.Hauling + 1];
    private readonly Dictionary<HumanAgent, HumanWork> _claims = [];

    internal int Assigned(HumanWork job) => _assigned[(int)job];
    internal HumanWork? ClaimedBy(HumanAgent adult) =>
        _claims.TryGetValue(adult, out var task) ? task : null;

    internal void Join(HumanAgent adult)
    {
        var opening = Rotation[_adults.Count % Rotation.Length];
        _assigned[(int)opening]++;
        // At most one incumbent changes jobs, and only if total aptitude improves.
        HumanAgent swap = null;
        int best = 0;
        foreach (var other in _adults)
        {
            var current = other.Job.Value;
            if (current == opening) continue;
            int gain = Fit(other, opening) + Fit(adult, current) - Fit(other, current) - Fit(adult, opening);
            if (gain > best)
            {
                best = gain;
                swap = other;
            }
        }
        adult.Job = swap?.Job ?? opening;
        if (swap != null) swap.Job = opening;
        _adults.Add(adult);
    }

    internal void Leave(HumanAgent adult)
    {
        if (_claims.TryGetValue(adult, out var task)) Release(task, adult);
        if (adult.Job is not { } vacancy || !_adults.Remove(adult)) return;
        adult.Job = null;
        var surplus = Rotation[_adults.Count % Rotation.Length];
        _assigned[(int)surplus]--;
        if (surplus == vacancy) return;
        HumanAgent replacement = null;
        int best = int.MinValue;
        foreach (var other in _adults)
        {
            if (other.Job != surplus) continue;
            int gain = Fit(other, vacancy) - Fit(other, surplus);
            if (gain > best)
            {
                best = gain;
                replacement = other;
            }
        }
        replacement.Job = vacancy;
    }

    private static int Fit(HumanAgent adult, HumanWork job)
    {
        var a = adult.Attributes;
        var s = adult.Skills;
        return job switch
        {
            HumanWork.Foraging => a.Curiosity + a.Courage + 2 * s[HumanSkill.Gathering]
                + (adult.Traits.Has(HumanTrait.BerryNose) ? 35 : 0),
            HumanWork.Farming => a.Diligence + a.Endurance + 2 * s[HumanSkill.Farming]
                + (adult.Traits.Has(HumanTrait.GreenThumb) ? 50 : 0)
                + (adult.Traits.Has(HumanTrait.SeedSaver) ? 25 : 0)
                + (adult.Traits.Has(HumanTrait.Rainmaker) ? 25 : 0),
            HumanWork.Livestock => a.Diligence + a.Courage + 2 * s[HumanSkill.Husbandry]
                + (adult.Traits.Has(HumanTrait.BeastFriend) ? 50 : 0),
            HumanWork.Materials => a.Strength + a.Endurance + s[HumanSkill.Woodcraft] + s[HumanSkill.Gathering],
            HumanWork.Construction => a.Strength + a.Intelligence + 2 * s[HumanSkill.Construction],
            _ => throw new ArgumentOutOfRangeException(nameof(job)),
        };
    }

    // Leave a fallback slot even in settlements too small to staff every trade.
    internal bool Open(HumanWork task)
    {
        int slots = task == HumanWork.Hauling ? (_adults.Count + 4) / 5 : Assigned(task);
        return _active[(int)task] < Math.Max(1, slots);
    }

    internal bool Claim(HumanWork task, HumanAgent agent)
    {
        if (!Open(task) || !_claims.TryAdd(agent, task)) return false;
        _active[(int)task]++;
        return true;
    }

    internal bool Release(HumanWork task, HumanAgent agent)
    {
        if (!_claims.TryGetValue(agent, out var held) || held != task) return false;
        _claims.Remove(agent);
        _active[(int)task]--;
        return true;
    }
}
