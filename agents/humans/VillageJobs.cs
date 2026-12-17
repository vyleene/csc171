using System;
using System.Collections.Generic;

namespace Kinfield.People;

// Primary jobs persist between actions. All trades can deliver supplies.
internal enum HumanWork { Foraging, Farming, Livestock, Materials, Construction, Provisioning, Medicine, Hauling, Blacksmith }

internal sealed class VillageJobs
{
    // Cover all five trades first, then favor food production.
    private static readonly HumanWork[] Rotation =
    [
        HumanWork.Foraging, HumanWork.Materials, HumanWork.Farming, HumanWork.Construction, HumanWork.Livestock,
        HumanWork.Farming, HumanWork.Foraging, HumanWork.Materials, HumanWork.Farming, HumanWork.Construction,
    ];

    private readonly List<HumanAgent> _adults = [];
    private int[] _assigned = new int[(int)HumanWork.Blacksmith + 1];
    private int[] _active = new int[(int)HumanWork.Blacksmith + 1];
    private readonly Dictionary<HumanAgent, HumanWork> _claims = [];
    [Historical(24)] private bool _smithy;
    internal void UpgradeJobSlots()
    {
        Array.Resize(ref _active, (int)HumanWork.Blacksmith + 1);
        Array.Resize(ref _assigned, _active.Length);
    }

    internal void OpenSmithy()
    {
        if (_smithy) return;
        _smithy = true;
        if (_adults.Count > 6) ChangePost(Rotation[6], HumanWork.Blacksmith);
    }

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
        6 when index == 6 && _smithy => HumanWork.Blacksmith,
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
            if (resident.Needs.Health < resident.TreatBelow)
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
        double best = 0;
        foreach (var other in _adults)
        {
            var current = other.Job.Value;
            if (other == adult || current == opening) continue;
            double gain = Fit(other, opening) + Fit(adult, current) - Fit(other, current) - Fit(adult, opening);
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
        double best = double.NegativeInfinity;
        foreach (var other in _adults)
        {
            if (other.Job != surplus) continue;
            double gain = Fit(other, vacancy) - Fit(other, surplus);
            if (gain > best)
            {
                best = gain;
                replacement = other;
            }
        }
        Place(replacement, vacancy);
    }

    internal static double Fit(HumanAgent adult, HumanWork job) => adult.Attributes.Aptitude(job);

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
