# Compare completed EcosystemCheck exports against the fixtures for their simulation version.
[CmdletBinding()]
param([Parameter(Mandatory, Position = 0)][string[]]$Path)

Set-StrictMode -Version Latest
$ErrorActionPreference = 'Stop'
$loadedVersion = $null
$attributes = 'curiosity','endurance','strength','intelligence','sociability','generosity',
              'courage','diligence','recall','vitality','dexterity','empathy'

function Assert-BaselineValue($Actual, $Expected, $Field) {
    if ([string]$Actual -cne [string]$Expected) {
        throw "$file ($Field) expected '$Expected', got '$Actual'."
    }
}

function Format-SimulationTime($Time) {
    if ($null -ne $Time) {
        ([double]$Time).ToString('0.######', [Globalization.CultureInfo]::InvariantCulture)
    }
}

function Test-Profile($Person, $Expected, $Scores) {
    $id = $Person.Id
    Assert-BaselineValue $Person.Sex $Expected.sex "sex #$id"
    Assert-BaselineValue $Person.Mask $Expected.mask "trait mask #$id"
    $actual = foreach ($name in $attributes) { $Person.Attributes.$name }
    Assert-BaselineValue ($actual -join ' ') $Scores "attributes #$id"
    foreach ($skill in 'Gathering','Woodcraft','Farming','Construction','Husbandry') {
        Assert-BaselineValue $Person.InitialSkills.$skill 0 "initial $skill #$id"
    }
}

foreach ($file in $Path) {
    $run = Get-Content -LiteralPath $file -Raw | ConvertFrom-Json
    $stage = switch -CaseSensitive ($run.SimulationVersion) {
        'non-ga-v4-visits' { 'visits' }
        'non-ga-v4-kinship' { 'kinship' }
        'non-ga-v4-meetings' { 'meetings' }
        'non-ga-v4-groups' { 'groups' }
        'non-ga-v4-routes' { 'routes' }
        'non-ga-v4-routes-groups' { 'routes-groups' }
        'non-ga-v4' { 'exchange' }
    }
    if ($stage -and ($stage -ne 'exchange' -or $run.Founders -ne 4)) {
        $folder = switch ($stage) {
            'meetings' { 'population-non-ga-v4-meetings' }
            'groups' { 'population-non-ga-v4-groups' }
            'routes' { 'population-non-ga-v4-routes' }
            'routes-groups' { 'population-non-ga-v4-routes' }
            default { 'population-non-ga-v4' }
        }
        $experiments = Import-Csv (Join-Path $PSScriptRoot "fixtures/$folder/summary.csv")
        $trial = @($experiments | Where-Object {
            $_.stage -eq $stage -and $_.founders -eq $run.Founders -and $_.seed -ceq $run.Seed -and
            $_.size -eq $run.Width -and $_.size -eq $run.Height -and $_.seconds -eq $run.Seconds -and $run.Hz -eq 60
        })
        Assert-BaselineValue $trial.Count 1 'family experiment'
        Assert-BaselineValue $run.LifecycleSha256 $trial[0].sha256 'lifecycle SHA-256'
        Write-Output "$file matched the $stage lifecycle hash."
        continue
    }
    if ($run.SimulationVersion -ceq 'non-ga-v2' -and $run.Founders -in 8,12) {
        $experiments = Import-Csv (Join-Path $PSScriptRoot 'fixtures/population-non-ga-v3/summary.csv')
        $trial = @($experiments | Where-Object {
            $_.housing -eq 'legacy' -and $_.founders -eq $run.Founders -and $_.seed -ceq $run.Seed -and
            $_.size -eq $run.Width -and $_.size -eq $run.Height -and $_.seconds -eq $run.Seconds -and $run.Hz -eq 60
        })
        Assert-BaselineValue $trial.Count 1 'founder experiment'
        Assert-BaselineValue $run.LifecycleSha256 $trial[0].sha256 'lifecycle SHA-256'
        Write-Output "$file matched the $($run.Founders)-founder lifecycle hash."
        continue
    }
    if ($loadedVersion -cne $run.SimulationVersion) {
        $loadedVersion = $run.SimulationVersion
        $directory = switch -CaseSensitive ($loadedVersion) {
            'non-ga-v1' { 'population-17e4928' }
            'non-ga-v2' { 'population-non-ga-v2' }
            'non-ga-v3' { 'population-non-ga-v3' }
            'non-ga-v4' { 'population-non-ga-v4' }
            default { throw "$file has unsupported simulation version '$loadedVersion'." }
        }
        $fixtures = Join-Path $PSScriptRoot "fixtures/$directory"
        $runs = Import-Csv (Join-Path $fixtures 'summary.csv')
        if ($loadedVersion -ceq 'non-ga-v3') {
            $runs = $runs | Where-Object housing -eq 'capacity'
        }
        if ($loadedVersion -ceq 'non-ga-v4') {
            $runs = $runs | Where-Object { $_.stage -eq 'exchange' -and $_.founders -eq 4 }
        }
        $profiles = Import-Csv (Join-Path $fixtures 'humans.csv')
        $placements = Import-Csv (Join-Path $fixtures 'placement-probe.csv')
        $litters = Import-Csv (Join-Path $fixtures 'litters.csv')
    }
    $match = @($runs | Where-Object {
        $_.seed -ceq $run.Seed -and $_.size -eq $run.Width -and $_.size -eq $run.Height -and
        $_.seconds -eq $run.Seconds -and $run.Hz -eq 60
    })
    Assert-BaselineValue $match.Count 1 "matching $loadedVersion configuration"
    Assert-BaselineValue $run.Founders 4 'founder setting'
    Assert-BaselineValue $run.LifecycleSha256 $match[0].sha256 'lifecycle SHA-256'
    if ($run.Width -ne 256) {
        Write-Output "$file matched the $loadedVersion lifecycle hash (size check only)."
        continue
    }

    $people = @($profiles | Where-Object seed -CEQ $run.Seed)
    Assert-BaselineValue $run.Humans.Count $people.Count 'human count'
    for ($i = 0; $i -lt $people.Count; $i++) {
        $person = $run.Humans[$i]
        $expected = $people[$i]
        foreach ($field in 'Id','Origin','Mother','Father','Depth','Death') {
            Assert-BaselineValue $person.$field $expected.$field "$field for human #$($expected.id)"
        }
        foreach ($field in 'Time','End') {
            Assert-BaselineValue (Format-SimulationTime $person.$field) $expected.$field "$field #$($person.Id)"
        }
        $scores = foreach ($name in $attributes) { $expected.$name }
        Test-Profile $person $expected ($scores -join ' ')
    }

    $probes = @($placements | Where-Object seed -CEQ $run.Seed)
    Assert-BaselineValue $run.PlacementProbe.Count $probes.Count 'placement count'
    for ($i = 0; $i -lt $probes.Count; $i++) {
        $person = $run.PlacementProbe[$i]
        Assert-BaselineValue $person.Id $probes[$i].probeId 'placement ID'
        Assert-BaselineValue $person.Origin 'Placement' 'placement origin'
        Test-Profile $person $probes[$i] $probes[$i].attributes
    }

    $expectedLitters = @($litters | Where-Object seed -CEQ $run.Seed)
    $births = @($run.FamilyChecks | Where-Object LitterSize -GT 0)
    Assert-BaselineValue $births.Count $expectedLitters.Count 'litter count'
    for ($i = 0; $i -lt $births.Count; $i++) {
        $check = $births[$i]
        $expected = $expectedLitters[$i]
        foreach ($field in 'Mother','Father','FeasiblePairs') {
            Assert-BaselineValue $check.$field $expected.$field "$field for litter $i"
        }
        Assert-BaselineValue (Format-SimulationTime $check.Time) $expected.time "time for litter $i"
        Assert-BaselineValue $check.LitterSize $expected.size "size for litter $i"
        Assert-BaselineValue ($check.Beds - $check.Members) $expected.spareBeds "spare beds for litter $i"
    }
    Write-Output "$file matched $loadedVersion. Humans $($people.Count), placements $($probes.Count), litters $($births.Count)."
}
