#Requires -Version 7.2
param(
    [ValidateSet('Smoke','Tuning','Development','Validation','Endurance')]
    [string]$Set = 'Smoke',
    [string]$Seed = '42',
    [ValidateRange(1,12)][int]$Jobs = 5
)
$ErrorActionPreference = 'Stop'
Set-Location "$PSScriptRoot/.."
if ($Set -ne 'Smoke' -and $PSBoundParameters.ContainsKey('Seed')) {
    throw 'Use -Seed only with Smoke. The other sets have fixed seeds.'
}
$modes = if ($Set -eq 'Tuning') { 'LinearGA','GA' } else { 'NonGA','RandomSelection','Inheritance','GA' }
$directories = foreach ($mode in $modes) {
    & "$PSScriptRoot/stability.ps1" -Set $Set -Seed $Seed -Genetics $mode -Jobs $Jobs -PassThru
}
node tests/ga-report.cjs @directories
if ($LASTEXITCODE) { throw 'GA comparison failed' }
