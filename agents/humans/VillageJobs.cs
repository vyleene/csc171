using System;
using System.Collections.Generic;

namespace Kinfield.People;

// Primary jobs persist between actions. All trades can deliver supplies.
internal enum HumanWork { Foraging, Farming, Livestock, Materials, Construction, Provisioning, Medicine, Hauling }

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
    private bool _hasHomes;
    private bool _needsMedic;
    private double _releaseMedicsAt;
    private double _nextReview;
    private int _farmSlots;
    private int _provisionSlots;
    internal int FarmPlotTarget { get; private set; } = HumanFarms.StarterPlots;
    internal bool LargeVillage => FarmPlotTarget > HumanFarms.StarterPlots;

    // Only flex duplicate posts. A small village keeps all five core trades.
    private HumanWork Post(int index) => (index % Rotation.Length) switch
    {
        5 when _hasHomes => HumanWork.Provisioning,
        7 when _needsMedic => HumanWork.Medicine,
        var slot => Rotation[slot],
    };

    internal void Review(ReadOnlySpan<HumanAgent> members, bool hasHomes, bool shortOnFood, int waiting, double now)
    {
        // Count dependents too. During shortages let other trades help cover
        // two plots per worker without changing anyone's primary job.
        FarmPlotTarget = HumanFarms.PlotTarget(members.Length);
        _farmSlots = shortOnFood && LargeVillage ? (FarmPlotTarget + 1) / 2 : 0;
        if (_adults.Count == 0 || now < _nextReview) return;
        _nextReview = now + 3;
        foreach (var resident in members)
            if (resident.Needs.Health < HumanAgent.TreatBelow)
            {
                // Keep the post through recovery and the next round of care.
                _releaseMedicsAt = now + 60;
                break;
            }
        // Temporary help for empty households, capped at one runner per five adults.
        _provisionSlots = LargeVillage ? Math.Min((waiting + 1) / 2, (_adults.Count + 4) / 5) : 0;
        bool need = now < _releaseMedicsAt;
        if (_hasHomes == hasHomes && _needsMedic == need) return;
        for (int i = 5; i < _adults.Count; i += Rotation.Length)
        {
            if (_hasHomes != hasHomes)
                ChangePost(Post(i), hasHomes ? HumanWork.Provisioning : Rotation[5]);
            if (_needsMedic != need && i + 2 < _adults.Count)
                ChangePost(Post(i + 2), need ? HumanWork.Medicine : Rotation[7]);
        }
        _hasHomes = hasHomes;
        _needsMedic = need;
    }

    internal int Assigned(HumanWork job) => _assigned[(int)job];
    internal bool HasWoodcutter => _adults.Exists(adult => adult.Inventory.HasAxe);
    internal HumanWork? ClaimedBy(HumanAgent adult) =>
        _claims.TryGetValue(adult, out var task) ? task : null;

    internal void Join(HumanAgent adult)
    {
        var opening = Post(_adults.Count);
        _assigned[(int)opening]++;
        Place(adult, opening);
        _adults.Add(adult);
    }

    private void Place(HumanAgent adult, HumanWork opening)
    {
        // At most one incumbent changes jobs, and only if total aptitude improves.
        HumanAgent swap = null;
        int best = 0;
        foreach (var other in _adults)
        {
            var current = other.Job.Value;
            if (other == adult || current == opening) continue;
            int gain = Fit(other, opening) + Fit(adult, current) - Fit(other, current) - Fit(adult, opening);
            if (gain > best)
            {
                best = gain;
                swap = other;
            }
        }
        adult.Job = swap?.Job ?? opening;
        if (swap != null) swap.Job = opening;
    }

    internal void Leave(HumanAgent adult)
    {
        if (_claims.TryGetValue(adult, out var task)) Release(task, adult);
        if (adult.Job is not { } vacancy || !_adults.Remove(adult)) return;
        adult.Job = null;
        var surplus = Post(_adults.Count);
        _assigned[(int)vacancy]--;
        if (surplus != vacancy) ChangePost(surplus, vacancy);
    }

    private void ChangePost(HumanWork surplus, HumanWork vacancy)
    {
        _assigned[(int)surplus]--;
        _assigned[(int)vacancy]++;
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
        Place(replacement, vacancy);
    }

    internal static string FitHint(HumanTrait trait) => trait switch
    {
        HumanTrait.BerryNose or HumanTrait.Tracker => " Foraging fit +35.",
        HumanTrait.GreenThumb => " Farming fit +50.",
        HumanTrait.SeedSaver or HumanTrait.Rainmaker => " Farming fit +25.",
        HumanTrait.BeastFriend => " Livestock fit +50.",
        HumanTrait.Woodworker or HumanTrait.Prospector => " Materials fit +35.",
        HumanTrait.MasterBuilder => " Construction fit +50.",
        HumanTrait.PackRat => " Provisioning fit +35.",
        HumanTrait.Quartermaster => " Provisioning fit +50.",
        HumanTrait.Kindhearted => " Medicine fit +35.",
        HumanTrait.Herbalist => " Medicine fit +50.",
        _ => "",
    };

    internal static int Fit(HumanAgent adult, HumanWork job)
    {
        var a = adult.Attributes;
        var s = adult.Skills;
        return job switch
        {
            HumanWork.Foraging => a.Curiosity + a.Courage + s[HumanSkill.Gathering] + s[HumanSkill.Hunting]
                + (adult.Traits.Has(HumanTrait.BerryNose) ? 35 : 0)
                + (adult.Traits.Has(HumanTrait.Tracker) ? 35 : 0),
            HumanWork.Farming => a.Diligence + a.Endurance + 2 * s[HumanSkill.Farming]
                + (adult.Traits.Has(HumanTrait.GreenThumb) ? 50 : 0)
                + (adult.Traits.Has(HumanTrait.SeedSaver) ? 25 : 0)
                + (adult.Traits.Has(HumanTrait.Rainmaker) ? 25 : 0),
            HumanWork.Livestock => a.Diligence + a.Courage + 2 * s[HumanSkill.Husbandry]
                + (adult.Traits.Has(HumanTrait.BeastFriend) ? 50 : 0),
            HumanWork.Materials => a.Strength + a.Endurance + s[HumanSkill.Woodcraft] + s[HumanSkill.Gathering]
                + (adult.Traits.Has(HumanTrait.Woodworker) ? 35 : 0)
                + (adult.Traits.Has(HumanTrait.Prospector) ? 35 : 0),
            HumanWork.Construction => a.Strength + a.Intelligence + 2 * s[HumanSkill.Construction]
                + (adult.Traits.Has(HumanTrait.MasterBuilder) ? 50 : 0),
            HumanWork.Provisioning => a.Endurance + a.Generosity + 2 * s[HumanSkill.Provisioning]
                + (adult.Traits.Has(HumanTrait.PackRat) ? 35 : 0)
                + (adult.Traits.Has(HumanTrait.Quartermaster) ? 50 : 0),
            HumanWork.Medicine => a.Empathy + a.Intelligence + 2 * s[HumanSkill.Medicine]
                + (adult.Traits.Has(HumanTrait.Kindhearted) ? 35 : 0)
                + (adult.Traits.Has(HumanTrait.Herbalist) ? 50 : 0),
            _ => throw new ArgumentOutOfRangeException(nameof(job)),
        };
    }

    // Leave a fallback slot even in settlements too small to staff every trade.
    internal bool Open(HumanWork task)
    {
        int slots = task == HumanWork.Hauling ? (_adults.Count + 4) / 5 : Assigned(task);
        if (task == HumanWork.Farming) slots = Math.Max(slots, _farmSlots);
        if (task == HumanWork.Provisioning && LargeVillage) slots = Math.Max(slots, _provisionSlots);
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
