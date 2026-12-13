# Coordinated village visits

These [Phase 4 follow-up runs](../../../docs/human-population-and-reproduction-plan.md) compare the gameplay setting `families=exchange` with the headless experiment `families=meetings`. All worlds use the capacity rules. The twelve-founder experiment has no matching twelve-founder exchange control.

## Reproduce

Use Windows, Godot 4.7.2 .NET, .NET SDK 10.0.405 and PowerShell 7 from the repository root. Node 24 can regenerate the tables. Use a fresh output directory. The default loop runs sequentially.

```powershell
dotnet build -p:Optimize=true
if ($LASTEXITCODE) { throw 'Build failed' }
$fixture = 'tests/fixtures/population-non-ga-v4-meetings'
$out = '.godot/meeting-check'
New-Item -ItemType Directory -Path $out -ErrorAction Stop
foreach ($row in Import-Csv "$fixture/summary.csv") {
    $base = "$out/$($row.stage)$($row.founders)-$($row.seed)"
    godot_console --headless --log-file "$base.log" res://tests/EcosystemCheck.tscn -- `
        seed=$($row.seed) founders=$($row.founders) families=$($row.stage) size=256 seconds=7200 hz=60 `
        csv="$base.csv" diagnostics="$base.json" verify=$($row.replay)
    if ($LASTEXITCODE) { throw "Failed $base" }
}
./tests/verify_population_baseline.ps1 -Path (Get-ChildItem "$out/*.json").FullName
node "$fixture/measure.cjs" $out $out
if ($LASTEXITCODE) { throw 'Measurements failed' }
foreach ($name in 'visits.csv','summary.csv') {
    if (Compare-Object (Get-Content "$fixture/$name") (Get-Content "$out/$name") -SyncWindow 0) {
        throw "Different $name"
    }
}
```

The archive includes the original CSV and JSON for each row. The eight old worlds that issued any invitations were rerun with visit tracing. The other twelve use the saved exports. The `replay` column records the primary export's own observer check. For separate replay checks rerun with `verify=true` under a `replay` subdirectory with the same base name. [measure.cjs](measure.cjs) also checks these against the corresponding primary profiles, visit records, family events, checks and lifecycle hashes.

## Interpret the results

- [summary.csv](summary.csv) uses one row per configuration and seed. `multi` counts litters with at least two feasible pairs. `uniquePairs` counts pairs first passing all checks. `depth` starts at zero for founders. `recentBirths`, `ready`, `compatible` and `viable` use the population plan's Phase 5 definitions.
- At second 3,600, `living` counts living descendants, excluding founders. `lines` counts founders represented in those descendants. Each child receives half of each parent's pedigree weights. Normalize the sum over living descendants to shares, then take the reciprocal of their sum of squares for `effective`. Equal shares give the number of represented lines. Both measures are zero with no living descendants. `linesAtEnd` is the raw count at second 7,200. This is a pedigree estimate. The Non-GA model draws fresh characteristics.
- At each snapshot, `adults` counts living adults aged 756 to under 2,160 seconds. `opposite` counts female–male adult combinations within that world. `possible` independently excludes direct relatives and pairs sharing a parent or grandparent within two generations on both sides. These upper bounds ignore village, distance, housing, health, cooldown, care and greetings.
- [visits.csv](visits.csv) records the invitation, first observed arrival, first meeting with the host at the destination and end time in simulated seconds. Blank times mean unobserved. Joining on stage, founders, seed, guest and start distinguishes repeat invitations. `initial` and `greetings` count greetings before and through the visit.
- `barrier` identifies the furthest step reached at any single group scan. Travel means the visitor never came within two tiles of the stockpile at a valid scan. HostAway means they arrived but never came within four tiles of the host there. The remaining checks cover two greetings, each person's availability, kinship and commitments, and food plus accessible housing. A barrier alone cannot identify the cause of a delay. `outcome` distinguishes expiry, invalidation, completed moves and visits still open at the cutoff.
- `newPair` indicates that the mover and host first became feasible together at or after the move. `laterChildren` counts their subsequent children. These observations do not establish causation.

