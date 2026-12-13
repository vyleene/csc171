#Requires -Version 7.2
param(
    [ValidateSet('Single','Smoke','Tuning','Reference','Development','Validation','Sizes','Endurance')]
    [string]$Set = 'Single',
    [string]$Seed = 'kinfield',
    [ValidateSet(4,8,12)][int]$Founders = 8,
    [ValidateSet('NonGA','RandomSelection','Inheritance','LinearGA','GA')][string]$Genetics = 'NonGA',
    [ValidateSet('exchange','meetings','routes')][string]$Families = 'exchange',
    [ValidateSet('compact','groups')][string]$Layout = 'compact',
    [ValidateSet('Standard','Always','AtCapacity','BaseCapacity')][string]$Reserve = 'Standard',
    [switch]$LegacyWork,
    [switch]$PassThru,
    [ValidateRange(1,12)][int]$Jobs = 5
)
$ErrorActionPreference = 'Stop'
Set-Location "$PSScriptRoot/.."
$ref = Import-Csv docs/simulation-reference-3fc6501.csv
if ($Set -eq 'Reference' -and !$PSBoundParameters.ContainsKey('Founders')) { $Founders = 4 }
$villageJobs = !$LegacyWork -and $Set -ne 'Reference'
$baseline = $Genetics -eq 'NonGA' -and !$villageJobs -and $Founders -eq 4 -and $Families -eq 'exchange' -and $Layout -eq 'compact' -and $Reserve -eq 'Standard'
if ($Set -eq 'Reference' -and !$baseline) { throw 'Reference requires NonGA, four compact founders, Exchange and standard housing' }
if ($Layout -eq 'groups' -and ($Founders -ne 12 -or $Families -eq 'exchange')) { throw 'Groups require 12 founders with meetings or routes' }
$rows = @(switch ($Set) {
    Single { [pscustomobject]@{seed=$Seed; size=256; seconds=7200} }
    Smoke { [pscustomobject]@{seed=$Seed; size=256; seconds=1800} }
    Tuning { $ref | Where-Object size -eq 256 | ForEach-Object { [pscustomobject]@{seed=$_.seed; size=256; seconds=1800} } }
    Reference { $ref }
    Development { $ref | Where-Object size -eq 256 }
    Sizes { $ref | Where-Object size -ne 256 }
    Validation { 1..10 | ForEach-Object { [pscustomobject]@{seed=('kinfield-validation-{0:d2}' -f $_); size=256; seconds=7200} } }
    Endurance { $ref | Where-Object size -eq 256 | ForEach-Object { $_.seconds=14400; $_ } }
})
$policy = $Reserve.ToLowerInvariant()
$dir = (New-Item -ItemType Directory -Path ".godot/stability/$Set-$Genetics-$Founders-$Families-$Layout-$policy-$(Get-Date -Format yyyyMMdd-HHmmss-fff)" -Force).FullName
Write-Host "Results in $dir"
dotnet build -c Debug -p:Optimize=true | Out-Host
if ($LASTEXITCODE) { throw 'Build failed' }
@{revision=git rev-parse HEAD; sdk=dotnet --version; build='Debug Optimize=true'; founders=$Founders; genetics=$Genetics; families=$Families; layout=$Layout; reserve=$Reserve; set=$Set; jobs=$Jobs; villageJobs=$villageJobs; runs=$rows} | ConvertTo-Json -Depth 5 | Set-Content "$dir/manifest.json"
$results = $rows | ForEach-Object -Parallel {
    $row = $_
    $prefix = "$using:dir/$($row.size)-$([array]::IndexOf($using:rows,$row))"
    $hash = $null
    $argsList = @('--headless','--log-file',"$prefix.log",'res://tests/EcosystemCheck.tscn','--',
        "seed=$($row.seed)","size=$($row.size)","seconds=$($row.seconds)",'hz=60',"founders=$using:Founders","genetics=$using:Genetics",
        "families=$using:Families","layout=$using:Layout","reserve=$using:Reserve","villageJobs=$using:villageJobs",
        "legacyTraits=$(-not $using:villageJobs)", "diagnostics=$prefix.json","csv=$prefix.csv",'verify=true')
    godot_console @argsList *> "$prefix.out"
    $ok = !$LASTEXITCODE -and (Test-Path "$prefix.json") -and (Test-Path "$prefix.csv") -and
        !(Select-String 'ERROR:' "$prefix.out") -and (Select-String 'Ecosystem lifecycle and census checks passed.' "$prefix.out" -SimpleMatch)
    if ($ok) {
        $hash = (Get-FileHash "$prefix.csv").Hash.ToLowerInvariant()
        $expected = $using:ref | Where-Object { $_.seed -ceq $row.seed -and $_.size -eq $row.size -and $_.seconds -eq $row.seconds }
        if ($using:baseline -and $expected -and $hash -ne $expected.sha256) { $ok = $false }
    }
    Write-Host "$($row.seed) $($row.size) success=$ok"
    [pscustomobject]@{seed=$row.seed; size=$row.size; success=$ok; sha256=$hash; trace="$prefix.json"}
} -ThrottleLimit $Jobs
$results | Export-Csv "$dir/status.csv" -NoTypeInformation
if (@($results).Count -ne @($rows).Count -or $results.Where({!$_.success}).Count) { throw "Incomplete or failed run in $dir" }
node tests/summarize.cjs $dir | Out-Host
if ($LASTEXITCODE) { throw "Summary verification failed in $dir" }
if ($PassThru) { $dir }
