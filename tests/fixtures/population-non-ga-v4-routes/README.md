# Village travel and departure timing

[Phase 4 travel follow-up](../../../docs/human-population-and-reproduction-plan.md) compares two visit rules under both twelve-founder layouts. It keeps the same 256 × 256 maps, 60 Hz, 7,200 simulated seconds, food and bed requirements, two greetings and ancestry rules. Each pair of runs starts with identical founder IDs, coordinates, sexes, attributes, trait masks, initial skills and initial animal ledger entries.

| Stage in the exports | families | layout | Meeting choice |
|---|---|---|---|
| `meetings` | meetings | compact | Stockpile |
| `routes` | routes | compact | Stockpile or vacant shelter entrance |
| `groups` | meetings | groups | Stockpile |
| `routes-groups` | routes | groups | Stockpile or vacant shelter entrance |

## Reproduction

From the repository root in PowerShell 7, use Godot 4.7.2 .NET, .NET SDK 10.0.405 and Node 24. Use a new output directory. Each reference ledger is compared with the [saved founder placement results](../population-non-ga-v4-groups/summary.csv). A row with `replay=true` runs its entire world a second time without the family observer and compares all events and human profiles.

```powershell
dotnet build -p:Optimize=true
if ($LASTEXITCODE) { throw 'Build failed' }
$fixture = 'tests/fixtures/population-non-ga-v4-routes'
$out = '.godot/route-comparison'
New-Item -ItemType Directory -Path $out -ErrorAction Stop
foreach ($row in Import-Csv "$fixture/summary.csv") {
    $base = "$out/$($row.stage)12-$($row.seed)"
    $layout = if ($row.stage -like '*groups') { 'groups' } else { 'compact' }
    $rules = if ($row.stage -like 'routes*') { 'routes' } else { 'meetings' }
    godot_console --headless --log-file "$base.log" res://tests/EcosystemCheck.tscn -- `
        seed=$($row.seed) founders=12 size=256 seconds=7200 hz=60 families=$rules layout=$layout `
        csv="$base.csv" diagnostics="$base.json" verify=$($row.replay)
    if ($LASTEXITCODE) { throw "Failed $base" }
}
./tests/verify_population_baseline.ps1 -Path (Get-ChildItem "$out/*.json").FullName
node "$fixture/measure.cjs" $out $out
if ($LASTEXITCODE) { throw 'Measurement failed' }
foreach ($name in 'summary.csv','visits.csv','locations.csv','constraints.csv') {
    if (Compare-Object (Get-Content "$fixture/$name") (Get-Content "$out/$name") -SyncWindow 0) {
        throw "Different $name"
    }
}
```

## Interpretation

- [summary.csv](summary.csv) contains a row for every stage and seed. Arrival requires the guest to be within two tiles of the meeting site at a valid scan. A meeting additionally requires guest and host to be within four tiles of one another. Neither event grants a greeting. A move requires two real greetings, compatibility, both adults free to visit, no competing household or guardian commitment, food and a reachable unreserved bed.
- `newHostPairs` counts distinct mover–host pairs first passing every family check at or after their move. `newMoverPairs` counts distinct pairs first passing all checks after either participant moved, including pairs with the host. `uniquePairs` counts every distinct feasible pair. Temporal order alone cannot establish causation. The [population plan](../../../docs/human-population-and-reproduction-plan.md) defines viability, depth, recent births, readiness, ancestry representation and multi-pair litters.
- [visits.csv](visits.csv) identifies each invitation by stage, seed, guest and start time. Coordinates use two space-separated integers. The recorded destination is the stockpile at invitation. A shelter flag means a different entrance was chosen. Step counts at invitation come from safe path searches capped at 18 steps. A diagonal is one step. The departure estimate uses distance including diagonal length, the current step in progress and the approach within one tile on both axes. The actual route can vary with traffic, danger and steering. An unreachable target has a null step count in the raw trace.
- `busy` means either adult had an activity other than idle, roam or no current task when invited. `hungry`, `tired` and `danger` flag any sample before arrival with guest hunger at least 0.40, guest fatigue at least 0.46 or a threat to either adult. `hungryMisses` and `tiredMisses` count those flags among visits with no recorded arrival. Overlapping observations include activities after travel was interrupted. They cannot identify the precise reason for each missed visit.
- [locations.csv](locations.csv) splits compatible adult pairs at seconds 1,400, 3,600 and 7,200 into same village, different villages, or at least one unsettled adult. `inRange` is the subset of different-village pairs where at least one adult is within 18 tiles of the other stockpile by straight-line distance. This is only a preliminary filter. Each pair is counted once and totals are checked against an independent [pedigree calculation](../population-non-ga-v4-meetings/pedigree.cjs).
- [constraints.csv](constraints.csv) records where each successful single-pair litter lost its last alternative, using the [same check order](../population-non-ga-v4-groups/README.md) as the previous experiment. Counts exclude unsuccessful family observations. The columns from `AdultPairs` to `FeasiblePairs` plus `multi` sum to the number of litters.

The raw JSON retains `AdultLocations` for individual adults and their compatible partners, and `Visits[].Travel` for both travelers at invitation, at the first group scan at least five seconds after the last sample, and at closure. Times are in simulated seconds. Blank arrival or meeting fields mean the event was never observed. `barrier` reports the furthest step reached at a single scan, and `outcome` distinguishes a completed move, invalidation, expiry or an invitation still open at the cutoff.

