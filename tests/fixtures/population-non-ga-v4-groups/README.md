# Three groups of four founders

The [population plan](../../../docs/human-population-and-reproduction-plan.md) compares the existing twelve-founder `families=meetings` runs with `layout=groups`. Both layouts use the same health, housing, ancestry, contact and migration rules. The gameplay default remains four founders with compact placement and `families=exchange`.

## Run the comparison

Use PowerShell 7 from the project root with Godot 4.7.2 .NET, .NET SDK 10.0.405 and Node 24. Use a fresh output directory. Each grouped run repeats the full simulation without the family observer. The compact references were originally run with observation only.

```powershell
dotnet build -p:Optimize=true
if ($LASTEXITCODE) { throw 'Build failed' }
$fixture = 'tests/fixtures/population-non-ga-v4-groups'
$out = '.godot/group-comparison'
New-Item -ItemType Directory -Path $out -ErrorAction Stop
foreach ($row in Import-Csv "$fixture/summary.csv") {
    $base = "$out/$($row.stage)12-$($row.seed)"
    $layout = if ($row.stage -eq 'groups') { 'groups' } else { 'compact' }
    godot_console --headless --log-file "$base.log" res://tests/EcosystemCheck.tscn -- `
        seed=$($row.seed) founders=12 families=meetings layout=$layout size=256 seconds=7200 hz=60 `
        csv="$base.csv" diagnostics="$base.json" verify=$($row.replay)
    if ($LASTEXITCODE) { throw "Failed $base" }
}
./tests/verify_population_baseline.ps1 -Path (Get-ChildItem "$out/*.json").FullName
node "$fixture/measure.cjs" $out $out
if ($LASTEXITCODE) { throw 'Measurements failed' }
foreach ($name in 'summary.csv','founders.csv','constraints.csv','second-half.csv') {
    if (Compare-Object (Get-Content "$fixture/$name") (Get-Content "$out/$name") -SyncWindow 0) {
        throw "Different $name"
    }
}
```

The [placement test](../../HumanWorldCheck.cs) checks initial profiles and hunger against the compact layout on each seed. It also verifies walkability, forage, threat clearance, group spacing, routes between anchors and the absence of assigned homes or villages. [WorldHumans](../../../world/entities/WorldHumans.cs) chooses sites before drawing profiles. A map with no suitable arrangement fails explicitly so it cannot silently add a compact result to the grouped trial.

## Read the tables

The stage `meetings` identifies compact reference exports and `groups` identifies grouped exports. The [measurement script](measure.cjs) checks the lifecycle CSV against each JSON hash, the controls against the previous fixture, and both layouts for identical founder profiles and initial wildlife records. It verifies observed litter totals and capacity before writing the tables.

- [summary.csv](summary.csv) has one row per seed and layout. Fields ending in `1400` use times strictly before second 1,400. `parents1400` counts original founders who had a child. `birthSites1400` counts distinct village founding coordinates with births, including sites reused by successive households. `moves1400` counts all completed village moves in the interval. For grouped starts only, `groupsSettled1400` counts groups where two original members founded a settlement together. `groupsParenting1400` counts groups where two original members had a child together. These events need not involve the same people or site.
- At second 3,600, `lines3600` and `effective3600` use the [same pedigree calculation](../population-non-ga-v4-meetings/pedigree.cjs) as the previous trial. `opposite3600` counts female–male adult pairs. `possible3600` and `possible7200` exclude direct relatives and shared parents or grandparents within two generations on both sides. These are upper bounds ignoring village membership, distance and other constraints.
- `uniquePairs` counts pairs passing all family checks at least once. `multi` counts litters with at least two feasible pairs at that check. `depth` starts at zero. `alive`, `lines7200` and `compatible` describe survivors, represented lines and compatible same-village adults at the end. `recentBirths` counts children in the last 756 seconds. `ready` counts feasible pairs at the last sample. `viable` requires a feasible pair in the last 756 seconds and a compatible adult pair in the same village at the end.
- [founders.csv](founders.csv) lists original IDs, initial coordinates, group assignment, first child time in seconds, child counts and each founder's share of ancestry in living descendants at second 3,600. Blank first-child times mean the founder never became a parent. Group numbers refer only to initial placement.
- [constraints.csv](constraints.csv) assigns each single-pair litter to the first check that left fewer than two possible pairs. `AdultPairs` means the village started with a single female–male adult combination. `Proximity` checks distance between parents. `Home` checks their proximity to a completed shelter. `FeasiblePairs` is the final birth-tile check. These counts depend on check order and exclude checks with no litter. Each row sums to the litter count when `multi` is included.
- [second-half.csv](second-half.csv) reports family observations from second 3,600 through the end. Each observation is assigned to the first check leaving **zero** candidates or to `passed` if a litter occurred. A sample with no occupied village counts under `AdultPairs`. Visits and moves are counted by their own event times. `noArrival` counts invitations in that interval without an observed arrival by the cutoff. `lastBirth` is the last birth time across the full run.

