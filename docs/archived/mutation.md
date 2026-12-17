# SBX distribution index, mutation magnitude and mutation rate

## SBX distribution index sensitivity

**η = 2 increased G9 diversity retention by 29.07 percentage points over η = 10, and η = 5 increased it by 8.83 points.** Both gains appeared in all ten seeds. Neither setting clearly improved late fitness or productivity. The gameplay default remains η = 10.

[Raw SBX sweep and validation logs](./sbx-eta-data.zip)

### Main sweep: 50 worlds at the 10-point mutation cap

The [planned experiment](./experiments.md#4-sbx-distribution-index-sensitivity) used ten matched seeds (`ga-01`–`ga-10`) at each η. All 50 populations survived. Living population and cumulative births are totals; other columns are equally weighted world means. Late fitness is the annual common score averaged from years 150 through 250. Net output covers the last 100 years. A newly expressed trait is one that neither parent expressed; a birth can contribute several.

| η | G9 diversity | G9 retention | Living | Births | Late fitness | Net/adult-year | New traits/birth | Traits present / 64 | Traits/person |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 2 | 16.5634 | 120.99% | 3540 | 6200 | 0.546753 | 1.2589 | 1.959 | 64.0 | 4.770 |
| 5 | 13.8123 | 100.75% | 3678 | 6652 | 0.546231 | 1.2807 | 1.457 | 63.0 | 3.605 |
| 10 | 12.5988 | 91.92% | 3607 | 6580 | 0.546713 | 1.2670 | 1.252 | 62.6 | 3.196 |
| 20 | 11.6903 | 85.14% | 3519 | 6483 | 0.546335 | 1.2292 | 1.164 | 60.9 | 2.880 |
| 50 | 11.8655 | 86.56% | 3705 | 6633 | 0.547021 | 1.2475 | 1.204 | 61.5 | 3.036 |

Both η = 2 and η = 5 beat η = 10 on diversity and newly expressed traits in **every seed**. Following the plan, η = 2 advanced to confirmation because its median retention gain was larger (+28.82 vs +8.27 percentage points). Its smallest gain was +16.38 points. It produced 38 fewer births per world on average, with a wide interval spanning gains and losses. η = 5 stayed closest to founder-level variation. Neither high index preserved diversity as well as η = 10 on average.

![G1 to G10 genetic diversity by SBX distribution index](./images/sbx-eta.svg)

G9 retention is 100 × G9 diversity / G1 diversity within each world. Diversity averages the population standard deviations of all 12 balanced scores over a generation, including deceased people. More than 100% means the scores are more dispersed than the founders’, not that more ancestral DNA survived. Differences below are alternative minus η = 10 within each seed. Intervals are paired t intervals, not adjusted for multiple comparisons. All G9 cohorts had at least 67 members, so the 30-member sensitivity analysis gives identical results.

| η | Pairs | Mean Δ (pp) | Median Δ (pp) | 95% interval | Higher/equal/lower |
|---|---:|---:|---:|---:|---:|
| 2 | 10 | +29.07 | +28.82 | 23.89 to 34.24 | 10/0/0 |
| 5 | 10 | +8.83 | +8.27 | 4.73 to 12.93 | 10/0/0 |
| 20 | 10 | -6.78 | -8.61 | -11.55 to -2.01 | 2/0/8 |
| 50 | 10 | -5.37 | -5.28 | -9.22 to -1.51 | 1/0/9 |

<details>
<summary>G9 cohort sizes, retention and paired differences by seed</summary>

| Seed | η 2: n / retention | η 5 | η 10 | η 20 | η 50 | Δ 2 (pp) | Δ 5 | Δ 20 | Δ 50 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| ga-01 | 100 / 133.23% | 108 / 105.35% | 101 / 99.79% | 89 / 86.16% | 110 / 82.78% | +33.44 | +5.56 | -13.63 | -17.01 |
| ga-02 | 101 / 104.08% | 140 / 96.20% | 93 / 87.69% | 93 / 91.73% | 89 / 82.35% | +16.38 | +8.51 | +4.04 | -5.34 |
| ga-03 | 67 / 121.00% | 69 / 102.07% | 103 / 81.81% | 115 / 78.51% | 86 / 86.78% | +39.19 | +20.26 | -3.30 | +4.96 |
| ga-04 | 109 / 127.75% | 110 / 107.04% | 103 / 99.02% | 109 / 86.96% | 125 / 92.55% | +28.73 | +8.02 | -12.06 | -6.47 |
| ga-05 | 99 / 115.90% | 134 / 99.29% | 107 / 94.86% | 134 / 81.60% | 138 / 89.65% | +21.04 | +4.43 | -13.26 | -5.22 |
| ga-06 | 107 / 116.83% | 106 / 97.98% | 112 / 87.92% | 131 / 77.37% | 112 / 81.01% | +28.91 | +10.06 | -10.55 | -6.91 |
| ga-07 | 139 / 124.07% | 115 / 91.75% | 113 / 91.66% | 134 / 85.09% | 131 / 88.73% | +32.41 | +0.09 | -6.57 | -2.93 |
| ga-08 | 115 / 111.00% | 124 / 99.15% | 119 / 85.82% | 106 / 90.56% | 114 / 78.80% | +25.18 | +13.33 | +4.74 | -7.02 |
| ga-09 | 104 / 119.39% | 109 / 97.43% | 96 / 92.70% | 87 / 83.35% | 87 / 89.77% | +26.70 | +4.74 | -9.35 | -2.92 |
| ga-10 | 103 / 136.63% | 116 / 111.24% | 97 / 97.95% | 119 / 90.08% | 117 / 93.14% | +38.68 | +13.29 | -7.87 | -4.81 |

</details>

<details>
<summary>Secondary paired differences per world [95% interval] and generation data</summary>

| η | Living | Births | Late fitness | Net/adult-year | New traits/birth |
|---|---:|---:|---:|---:|---:|
| 2 | -6.7 [-55.3, 41.9] | -38.0 [-122.8, 46.8] | +0.00004 [-0.00608, 0.00616] | -0.0081 [-0.0824, 0.0662] | +0.707 [0.620, 0.794] |
| 5 | +7.1 [-52.1, 66.3] | +7.2 [-85.9, 100.3] | -0.00048 [-0.00375, 0.00279] | +0.0137 [-0.0171, 0.0445] | +0.205 [0.068, 0.341] |
| 20 | -8.8 [-34.9, 17.3] | -9.7 [-45.1, 25.7] | -0.00038 [-0.00206, 0.00131] | -0.0378 [-0.0925, 0.0169] | -0.088 [-0.225, 0.049] |
| 50 | +9.8 [-23.2, 42.8] | +5.3 [-39.1, 49.7] | +0.00031 [-0.00294, 0.00355] | -0.0194 [-0.0578, 0.0190] | -0.048 [-0.135, 0.040] |

Each cell below is mean diversity / contributing worlds.

| Generation | η 2 | η 5 | η 10 | η 20 | η 50 |
|---|---:|---:|---:|---:|---:|
| G1 | 13.723 / 10 | 13.723 / 10 | 13.723 / 10 | 13.723 / 10 | 13.723 / 10 |
| G2 | 14.128 / 10 | 13.465 / 10 | 13.187 / 10 | 13.216 / 10 | 13.111 / 10 |
| G3 | 14.773 / 10 | 13.495 / 10 | 13.066 / 10 | 12.722 / 10 | 12.843 / 10 |
| G4 | 15.086 / 10 | 13.620 / 10 | 13.076 / 10 | 12.329 / 10 | 12.649 / 10 |
| G5 | 15.656 / 10 | 13.686 / 10 | 12.845 / 10 | 12.216 / 10 | 12.343 / 10 |
| G6 | 15.938 / 10 | 13.731 / 10 | 12.627 / 10 | 11.958 / 10 | 12.375 / 10 |
| G7 | 16.312 / 10 | 13.702 / 10 | 12.610 / 10 | 12.014 / 10 | 12.174 / 10 |
| G8 | 16.458 / 10 | 13.901 / 10 | 12.600 / 10 | 11.871 / 10 | 11.980 / 10 |
| G9 | 16.563 / 10 | 13.812 / 10 | 12.599 / 10 | 11.690 / 10 | 11.866 / 10 |
| G10 | 16.993 / 10 | 13.785 / 10 | 12.291 / 10 | 11.392 / 10 | 11.887 / 10 |

</details>

### What η changes before mutation

The [operator checks](../tests/MutationChecks.Eta.cs) replayed 100,000 matched generated parent pairs at each setting. For unequal parental scores, anchor distance is the absolute difference between rounded SBX output and the selected parent’s score. Parent match counts either parent; outside means strictly outside their interval. Boundary counts 0 or 100. These four metrics are measured before mutation. Repair is the mean absolute adjustment from clipped post-mutation score to final score, not a subtraction from anchor distance.

| η | Parental gap | Positions | Anchor distance | Parent match | Outside | Boundary | Repair |
|---|---|---:|---:|---:|---:|---:|---:|
| 2 | All unequal | 1176560 | 2.71345 | 27.891% | 36.468% | 0.037% | 2.7113 |
| 5 | All unequal | 1176560 | 1.35405 | 42.717% | 29.325% | 0.016% | 2.4826 |
| 10 | All unequal | 1176560 | 0.69612 | 58.314% | 21.415% | 0.011% | 2.4044 |
| 20 | All unequal | 1176560 | 0.31561 | 75.325% | 12.740% | 0.013% | 2.3784 |
| 50 | All unequal | 1176560 | 0.07693 | 92.728% | 3.778% | 0.018% | 2.3699 |

For parents 1–5 points apart, η = 10 rounded back to a parental score 95.84% of the time, versus 67.20% at η = 2. With gaps of at least 21 points, η = 2 moved 4.84 points from the anchor on average, versus 1.39 at η = 10. Lowering η therefore has the largest absolute effect when parents already differ substantially.

<details>
<summary>Operator measurements by parental score gap</summary>

| η | Gap | Positions | Anchor distance | Parent match | Outside | Boundary | Repair |
|---|---|---:|---:|---:|---:|---:|---:|
| 2 | 1–5 | 231766 | 0.47987 | 67.200% | 19.351% | 0.000% | 2.5900 |
| 2 | 6–20 | 567157 | 2.21351 | 23.770% | 38.626% | 0.006% | 2.6462 |
| 2 | 21+ | 377637 | 4.83511 | 9.954% | 43.731% | 0.107% | 2.8837 |
| 5 | 1–5 | 231766 | 0.15842 | 85.755% | 8.798% | 0.000% | 2.3702 |
| 5 | 6–20 | 567157 | 1.02051 | 41.227% | 30.176% | 0.001% | 2.4159 |
| 5 | 21+ | 377637 | 2.58875 | 18.542% | 40.644% | 0.049% | 2.6517 |
| 10 | 1–5 | 231766 | 0.04256 | 95.837% | 2.720% | 0.000% | 2.2948 |
| 10 | 6–20 | 567157 | 0.49826 | 61.049% | 20.279% | 0.001% | 2.3399 |
| 10 | 21+ | 377637 | 1.39438 | 31.177% | 34.595% | 0.034% | 2.5686 |
| 20 | 1–5 | 231766 | 0.00454 | 99.547% | 0.340% | 0.000% | 2.2702 |
| 20 | 6–20 | 567157 | 0.19427 | 81.902% | 9.605% | 0.001% | 2.3145 |
| 20 | 21+ | 377637 | 0.68876 | 50.582% | 25.059% | 0.038% | 2.5409 |
| 50 | 1–5 | 231766 | 0.00001 | 99.999% | 0.001% | 0.000% | 2.2617 |
| 50 | 6–20 | 567157 | 0.02414 | 97.594% | 1.331% | 0.001% | 2.3065 |
| 50 | 21+ | 377637 | 0.20341 | 80.958% | 9.770% | 0.056% | 2.5318 |

</details>

### Confirmation: ten new seeds, two mutation caps

**η = 2 increased G9 diversity and newly expressed traits in all ten fresh seeds at both caps.** At the current 10-point cap, the mean gain over η = 10 was 28.53 percentage points (median +29.78). At the 20-point cap it was 25.45 points (median +23.92). The difference between those gains was inconclusive. All 40 populations survived and the smallest G9 cohort had 78 members.

| η | Mutation cap | G9 diversity | Retention | Living | Births | Late fitness | Net/adult-year | New traits/birth |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| 10 | 10 | 12.4405 | 88.76% | 3726 | 6736 | 0.545356 | 1.2758 | 1.221 |
| 2 | 10 | 16.4594 | 117.29% | 3743 | 6853 | 0.546851 | 1.2752 | 1.840 |
| 10 | 20 | 14.0315 | 100.03% | 3687 | 6688 | 0.548596 | 1.2607 | 1.489 |
| 2 | 20 | 17.5903 | 125.48% | 3951 | 7049 | 0.546555 | 1.2808 | 2.027 |

**Decision:** For more variation and new trait combinations, use η = 2 with the original 10-point cap as the first candidate. There is no clear fitness or productivity benefit and no need to change both parameters to achieve the diversity gain. If the goal is specifically to maintain founder-level spread rather than increase it, η = 10 with the 20-point cap was closest to 100% on these seeds. The experiment did not change gameplay defaults.

The first two columns below compare η = 2 minus η = 10 within each seed. The interaction is the 20-point effect minus the 10-point effect within that same seed. Values are means [paired 95% intervals]. All ten pairs qualified for both full and minimum-size analyses.

| Outcome | Cap 10 | Cap 20 | Interaction |
|---|---:|---:|---:|
| G9 retention (pp) | +28.53 [22.78, 34.27] | +25.45 [19.60, 31.31] | -3.08 [-10.88, 4.73] |
| Late fitness | +0.00149 [-0.00298, 0.00597] | -0.00204 [-0.00672, 0.00264] | -0.00354 [-0.00849, 0.00142] |
| Net/adult-year | -0.0006 [-0.0533, 0.0520] | +0.0200 [-0.0314, 0.0715] | +0.0206 [-0.0377, 0.0790] |
| Births | +11.7 [-35.9, 59.3] | +36.1 [-5.4, 77.6] | +24.4 [-47.3, 96.1] |
| Living | +1.7 [-35.1, 38.5] | +26.4 [-7.0, 59.8] | +24.7 [-28.9, 78.3] |
| New traits/birth | +0.619 [0.483, 0.754] | +0.538 [0.434, 0.643] | -0.080 [-0.257, 0.096] |

<details>
<summary>Confirmation: G9 cohort size / retention and within-seed differences</summary>

| Seed | η 10, cap 10 | η 2, cap 10 | η 10, cap 20 | η 2, cap 20 | Δ cap 10 (pp) | Δ cap 20 (pp) |
|---|---:|---:|---:|---:|---:|---:|
| ga-11 | 127 / 92.28% | 78 / 116.12% | 114 / 97.76% | 115 / 123.54% | +23.84 | +25.79 |
| ga-12 | 79 / 82.76% | 115 / 114.07% | 82 / 98.11% | 93 / 126.61% | +31.31 | +28.50 |
| ga-13 | 114 / 80.04% | 128 / 108.02% | 139 / 96.17% | 122 / 115.95% | +27.98 | +19.78 |
| ga-14 | 121 / 89.96% | 109 / 116.52% | 117 / 99.01% | 110 / 141.27% | +26.56 | +42.26 |
| ga-15 | 135 / 94.39% | 115 / 124.04% | 108 / 103.24% | 106 / 125.30% | +29.65 | +22.06 |
| ga-16 | 133 / 87.54% | 133 / 119.11% | 115 / 99.40% | 112 / 131.05% | +31.56 | +31.65 |
| ga-17 | 104 / 104.37% | 117 / 115.35% | 92 / 109.17% | 112 / 126.85% | +10.98 | +17.68 |
| ga-18 | 122 / 86.44% | 106 / 116.44% | 102 / 104.69% | 148 / 119.25% | +30.01 | +14.56 |
| ga-19 | 86 / 87.23% | 86 / 117.15% | 82 / 94.89% | 90 / 125.98% | +29.92 | +31.09 |
| ga-20 | 134 / 82.58% | 121 / 126.08% | 119 / 97.87% | 121 / 119.04% | +43.49 | +21.17 |

</details>

### Reproduce the SBX experiments

[Confirmation logs](./sbx-confirm-data.zip) · [Main sweep logs](./sbx-eta-data.zip) · [Runner](../tests/mutation.gd) · [Checker](../tests/measure_mutation.gd)

Worlds used 22 founders, 128 × 128 terrain, the current 64 traits and lifespan rules, 40/40/20 fitness, two-pair 60/40 selection and a fixed 1/12 per-gene mutation rate. Each world ran for 270,000 steps at 30 Hz. Across both studies the checker verified founder scores, positions and inventory within seeds, 22,500 annual population and trait records, 900 cohort checkpoints and year-150 parent links. All ten fresh η = 10, cap-10 controls in the main sweep reproduced the [archived magnitude controls](./mutation-magnitude-data.zip) on all original fields. The controls are replays, not extra seeds.

The synthetic checks passed for 500,000 offspring, including matching anchor draws, mutation steps, budget shuffles and η = 10 replay. Equal inputs passed through unchanged. Reflection and bound tests covered all integer parental score pairs. The [operator](../agents/humans/HumanGenetics.cs) uses η + 1 for both the bounded spread and inverse transform. Only debug runs override η. Godot 4.7.2 .NET, optimized Debug build on the working tree based on `4abd1ef`, assembly SHA-256 `0B4802359B0AA34EC3BEB15C85BB02C5C2D0AE29F862CB6DDA1C7DCD9D2ADCBC`.

```powershell
dotnet build -p:Optimize=true
$prior = $env:DOTNET_PROCESSOR_COUNT
try {
    $env:DOTNET_PROCESSOR_COUNT = '1'
    godot_console --headless --log-file .godot/eta-validation.log --script res://tests/mutation.gd -- --validate-eta
    foreach ($i in 1..10) {
        $seedName = 'ga-{0:D2}' -f $i
        foreach ($eta in 10, 2, 5, 20, 50) {
            godot_console --headless --log-file ".godot/eta-$eta-$seedName.log" --script res://tests/mutation.gd -- 12 $seedName 10 $eta
        }
    }
    godot_console --headless --log-file .godot/measure-eta.log --script res://tests/measure_mutation.gd -- --eta
    foreach ($i in 11..20) {
        $seedName = 'ga-{0:D2}' -f $i
        foreach ($eta in 10, 2) {
            foreach ($cap in 10, 20) {
                godot_console --headless --log-file ".godot/confirm-$eta-$cap-$seedName.log" --script res://tests/mutation.gd -- 12 $seedName $cap $eta
            }
        }
    }
    godot_console --headless --log-file .godot/measure-confirm.log --script res://tests/measure_mutation.gd -- --confirm
} finally {
    $env:DOTNET_PROCESSOR_COUNT = $prior
}
```

## Mutation magnitude at a fixed 1/12 rate

**A 20-point cap preserved the most genetic diversity.** Compared with the 10-point default, G9 retention rose from 91.92% to 100.82%, a mean gain of **8.90 percentage points** (paired 95% interval: +2.58 to +15.22). Eight of ten seeds improved. There was no clear improvement in late fitness, population or net output. Keep the current default while confirming 10 versus 20 on new seeds; if the goal is to preserve founder-level variation, 20 is the strongest candidate tested.

The experiment varied the **maximum absolute step**, not the probability of mutation. On a hit, draw an integer uniformly from 1 through the cap and independently choose its sign. A cap of 1 means exactly ±1; a cap of 20 means ±1 through ±20, not always ±20. The expected absolute steps were 1, 3, 5.5, 8 and 10.5 points respectively.

### Year 250 outcomes

All 50 worlds survived. Living population and births are totals over ten worlds; the other columns are equally weighted world means. Late fitness averages annual common scores from years 150–250. Net output covers the final 100 years. New traits/birth counts child–trait instances absent from both parents, not new trait definitions or confirmed effects of individual mutations.

| Cap | G9 diversity | G9 retention | Living | Births | Late fitness | Net/adult-year | New traits/birth | Traits present / 64 | Traits/person |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 1 | 11.7397 | 85.75% | 3660 | 6533 | 0.546372 | 1.2740 | 1.128 | 61.1 | 2.981 |
| 5 | 11.8963 | 86.77% | 3677 | 6600 | 0.546274 | 1.2779 | 1.155 | 61.8 | 2.902 |
| 10 | 12.5988 | 91.92% | 3607 | 6580 | 0.546713 | 1.2670 | 1.252 | 62.6 | 3.196 |
| 15 | 12.9402 | 94.42% | 3419 | 6273 | 0.547711 | 1.2435 | 1.377 | 62.0 | 3.397 |
| 20 | 13.8048 | 100.82% | 3765 | 6753 | 0.547566 | 1.2585 | 1.448 | 62.8 | 3.596 |

- **1 and 5:** Each reduced G9 retention in eight seeds relative to 10. Neither consistently improved fitness.
- **15:** New traits per birth increased in all ten seeds, but the retention interval included zero. Population and births fell in seven seeds.
- **20:** New traits per birth rose in nine seeds, averaging 1.448 versus 1.252. Five seeds exceeded 100% retention, meaning G9 was more variable than G1, not that original gene values were preserved. The biggest gain was in `ga-03` (+25.69 points); the largest loss was in `ga-09` (−5.43).
- **Rate versus magnitude:** In the [rate experiment](#mutation-rate-at-a-fixed-10-point-cap), doubling the probability with the 10-point cap raised mean retention by 1.75 points. Doubling the cap at the default probability raised it by 8.90 points. The experiments shared seeds and controls; they did not test raising both together.

### Paired differences from the 10-point default

G9 retention is 100 × G9 diversity / G1 diversity within a world. Diversity averages the population standard deviations of the 12 genes across all members of a generation, including deceased agents. Every G9 cohort had at least 62 members, so the 30-member sensitivity check includes the same ten pairs. Intervals use the paired mean ± 2.262 standard errors (nine degrees of freedom), without adjustment for multiple comparisons.

| Cap | Mean Δ (pp) | Median Δ (pp) | 95% interval (pp) | Higher/equal/lower |
|---|---:|---:|---:|---:|
| 1 | -6.17 | -8.66 | -11.49 to -0.85 | 2/0/8 |
| 5 | -5.15 | -4.70 | -9.29 to -1.01 | 2/0/8 |
| 15 | +2.50 | +2.93 | -0.45 to 5.45 | 6/0/4 |
| 20 | +8.90 | +9.89 | 2.58 to 15.22 | 8/0/2 |

Mean differences per world [95% interval]:

| Cap | Living | Births | Late fitness | Net/adult-year | New traits/birth |
|---|---:|---:|---:|---:|---:|
| 1 | +5.3 [-23.8, 34.4] | -4.7 [-64.8, 55.4] | -0.00034 [-0.00399, 0.00331] | +0.0071 [-0.0442, 0.0583] | -0.124 [-0.162, -0.085] |
| 5 | +7.0 [-43.6, 57.6] | +2.0 [-78.3, 82.3] | -0.00044 [-0.00264, 0.00176] | +0.0109 [-0.0427, 0.0645] | -0.096 [-0.217, 0.024] |
| 15 | -18.8 [-65.6, 28.0] | -30.7 [-102.2, 40.8] | +0.00100 [-0.00292, 0.00491] | -0.0235 [-0.0793, 0.0323] | +0.125 [0.096, 0.154] |
| 20 | +15.8 [-19.3, 50.9] | +17.3 [-50.8, 85.4] | +0.00085 [-0.00264, 0.00434] | -0.0085 [-0.0700, 0.0531] | +0.196 [0.072, 0.320] |

![Genetic diversity by generation for five mutation magnitudes](./images/mutation-magnitude.svg)

<details>
<summary>G9 cohort sizes, retention and paired differences by seed</summary>

| Seed | 1: n / retention | 5 | 10 | 15 | 20 | Δ 1 (pp) | Δ 5 | Δ 15 | Δ 20 |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| ga-01 | 103 / 88.42% | 108 / 88.65% | 101 / 99.79% | 82 / 95.11% | 101 / 96.64% | -11.37 | -11.14 | -4.68 | -3.15 |
| ga-02 | 83 / 75.21% | 94 / 82.63% | 93 / 87.69% | 87 / 87.53% | 133 / 97.76% | -12.48 | -5.07 | -0.16 | +10.07 |
| ga-03 | 129 / 86.56% | 62 / 84.77% | 103 / 81.81% | 99 / 80.54% | 119 / 107.50% | +4.75 | +2.96 | -1.27 | +25.69 |
| ga-04 | 91 / 86.11% | 133 / 86.06% | 103 / 99.02% | 81 / 108.22% | 117 / 112.00% | -12.91 | -12.96 | +9.20 | +12.98 |
| ga-05 | 115 / 82.07% | 144 / 90.53% | 107 / 94.86% | 146 / 98.12% | 114 / 105.62% | -12.79 | -4.34 | +3.26 | +10.76 |
| ga-06 | 145 / 86.51% | 119 / 75.51% | 112 / 87.92% | 102 / 94.13% | 147 / 97.63% | -1.40 | -12.40 | +6.21 | +9.71 |
| ga-07 | 114 / 91.41% | 144 / 90.68% | 113 / 91.66% | 111 / 95.93% | 109 / 106.36% | -0.25 | -0.98 | +4.27 | +14.70 |
| ga-08 | 127 / 79.87% | 104 / 88.14% | 119 / 85.82% | 109 / 88.42% | 124 / 94.27% | -5.95 | +2.32 | +2.60 | +8.44 |
| ga-09 | 101 / 79.07% | 98 / 90.21% | 96 / 92.70% | 102 / 92.50% | 92 / 87.26% | -13.62 | -2.49 | -0.19 | -5.43 |
| ga-10 | 113 / 102.24% | 92 / 90.51% | 97 / 97.95% | 110 / 103.71% | 131 / 103.13% | +4.29 | -7.44 | +5.77 | +5.18 |

</details>

<details>
<summary>Mean diversity in gene points / contributing worlds</summary>

| Generation | 1 | 5 | 10 | 15 | 20 |
|---|---:|---:|---:|---:|---:|
| G1 | 13.723 / 10 | 13.723 / 10 | 13.723 / 10 | 13.723 / 10 | 13.723 / 10 |
| G2 | 13.021 / 10 | 13.103 / 10 | 13.187 / 10 | 13.344 / 10 | 13.635 / 10 |
| G3 | 12.797 / 10 | 12.891 / 10 | 13.066 / 10 | 13.340 / 10 | 13.563 / 10 |
| G4 | 12.315 / 10 | 12.632 / 10 | 13.076 / 10 | 13.012 / 10 | 13.510 / 10 |
| G5 | 12.135 / 10 | 12.428 / 10 | 12.845 / 10 | 12.939 / 10 | 13.553 / 10 |
| G6 | 12.182 / 10 | 12.252 / 10 | 12.627 / 10 | 13.105 / 10 | 13.432 / 10 |
| G7 | 11.940 / 10 | 12.015 / 10 | 12.610 / 10 | 12.933 / 10 | 13.485 / 10 |
| G8 | 11.936 / 10 | 11.883 / 10 | 12.600 / 10 | 13.092 / 10 | 13.732 / 10 |
| G9 | 11.740 / 10 | 11.896 / 10 | 12.599 / 10 | 12.940 / 10 | 13.805 / 10 |
| G10 | 11.509 / 10 | 11.675 / 10 | 12.291 / 10 | 13.070 / 10 | 13.567 / 10 |

</details>

### Magnitude audit

Mean absolute steps are per attempt. Clipping is applied before the 600-point repair. Changed and repaired are counts of gene positions, and a position can appear in both columns.

| Cap | Attempts | Per gene | Mean step | After clipping | Clipped | Changed | Repaired |
|---|---:|---:|---:|---:|---:|---:|---:|
| 1 | 6636 | 8.465% | 1.000 | 1.000 | 0 | 6636 | 66315 |
| 5 | 6716 | 8.480% | 2.982 | 2.981 | 1 | 6716 | 67185 |
| 10 | 6728 | 8.521% | 5.473 | 5.470 | 4 | 6728 | 67884 |
| 15 | 6356 | 8.444% | 7.950 | 7.935 | 14 | 6355 | 65614 |
| 20 | 6835 | 8.435% | 10.419 | 10.380 | 40 | 6832 | 70043 |

Only 40 of 6,835 attempts at cap 20 were clipped (0.59%); three produced no change before repair. The larger diversity spread was not accompanied by frequent saturation at 0 or 100.

The [synthetic check](../tests/MutationChecks.cs) used 100,000 matched parent pairs per cap. Each cap produced the same 99,820 attempts and 49,975 positive steps. Checks covered the anchor masks, SBX scores, hit locations and signs, deterministic replay, step bounds and means, clipping, repair shuffle and final budgets. Actual worlds can have different attempt counts because different people reproduce.

### Reproduce the magnitude sweep

[Raw magnitude results (ZIP)](./mutation-magnitude-data.zip) contain 50 world logs and the validation log. The [checker](../tests/measure_mutation.gd) verified starting chromosomes, positions and supplies, 12,500 annual records, 500 checkpoints and year-150 parent links. All ten cap-10 runs matched every original field of the corresponding rate-control logs, including yearly trait counts, cohort spreads and pedigree links. The repeated controls are not additional independent seeds.

The same world generation, lifespan, SBX, selection and fitness settings as the rate study were used. The only new treatment was a debug-only step cap. Optimized Debug build on the working tree based on `4abd1ef`, assembly SHA-256 `FD9A22877A05488B5092AED623BA490B45613C86492CF98C34D30E32DA3498E1`.

```powershell
dotnet build -p:Optimize=true
$prior = $env:DOTNET_PROCESSOR_COUNT
try {
    $env:DOTNET_PROCESSOR_COUNT = '1'
    godot_console --headless --log-file .godot/magnitude-validation.log --script res://tests/mutation.gd -- --validate-magnitude
    foreach ($i in 1..10) {
        $seedName = 'ga-{0:D2}' -f $i
        foreach ($cap in 10, 1, 5, 15, 20) {
            godot_console --headless --log-file ".godot/magnitude-$cap-$seedName.log" --script res://tests/mutation.gd -- 12 $seedName $cap
        }
    }
    godot_console --headless --log-file .godot/measure-magnitude.log --script res://tests/measure_mutation.gd -- --magnitude
} finally {
    $env:DOTNET_PROCESSOR_COUNT = $prior
}
```

## Mutation rate at a fixed 10-point cap

**Keep 1/12 per gene as the gameplay default. Test 1/6 on fresh seeds next.** Doubling the rate increased G9 diversity retention by 1.75 percentage points on average, but only six of ten seeds improved. The paired 95% interval (−1.16 to +4.66 points) includes no change. The stronger finding was population growth: 1/6 produced more births and more living humans in nine of ten seeds, without a clear gain in late fitness or net output per adult-year.

All 40 worlds survived 250 years. The [predefined comparison](./experiments.md#3-mutation-rate-and-genetic-diversity) used ten matched seeds per rate. These are ten independent seed comparisons, not 40 independent comparisons or thousands of independent births.

## Results at year 250

| Per-gene rate | G9 diversity | G9 retention | Living | Births | Late fitness | Net/adult-year | New traits/birth | Traits present / 64 | Traits/person |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| 0 | 11.2523 | 82.06% | 3476 | 6346 | 0.550169 | 1.2187 | 1.109 | 56.4 | 3.142 |
| 1/24 | 11.4936 | 83.68% | 3450 | 6059 | 0.546174 | 1.2857 | 1.186 | 57.0 | 3.158 |
| 1/12 | 12.5988 | 91.92% | 3607 | 6580 | 0.546713 | 1.2670 | 1.252 | 62.6 | 3.196 |
| 1/6 | 12.8342 | 93.67% | 3909 | 6909 | 0.547140 | 1.2567 | 1.318 | 63.2 | 3.256 |

Living population and cumulative births are totals. Other columns average the ten world values equally. Late fitness averages the [common 40/40/20 score](./fitness.md) of living agents at each integer year from 150 through 250, then averages the 101 samples within each world. Net output uses adult observations during the last 100 years. A new trait is expressed by a child but neither parent; one birth can contribute several. The last two columns describe living agents only.

- **No mutation:** G9 retention was lower than default in nine seeds. The difference persisted when small cohorts were excluded. The highest late fitness did not coincide with the highest productivity: net output was below default in eight seeds. The age-weighted score is not a direct productivity measure.
- **1/24:** Retention was lower in seven seeds. The mean deficit shrank from 8.24 to 3.23 points after excluding one small cohort. The data do not establish a precise penalty for halving the rate.
- **1/6:** The ten populations together had 302 more living agents and 329 more births than default. The mean number of newly expressed traits per birth rose from 1.252 to 1.318. Net output rose in five seeds and fell in five. This is a candidate for confirmation, not an established optimum.

## Primary outcome: G9 retention

Diversity is the mean of the 12 within-generation population standard deviations, in gene points, including deceased members. For each seed, retention is 100 × G9 diversity / G1 diversity. A value above 100% means G9 was more variable than the founders. Differences below are alternative minus default, in percentage points.

| Rate | Pairs | Mean Δ | Median Δ | Paired 95% interval | Higher/equal/lower | Pairs ≥30 | Mean Δ ≥30 |
|---|---:|---:|---:|---:|---:|---:|---:|
| 0 | 10 | -9.86 | -6.05 | -17.73 to -2.00 | 1/0/9 | 9 | -7.19 |
| 1/24 | 10 | -8.24 | -4.62 | -20.52 to 4.03 | 3/0/7 | 9 | -3.23 |
| 1/6 | 10 | +1.75 | +1.54 | -1.16 to 4.66 | 6/0/4 | 10 | +1.75 |

The sensitivity check requires at least 30 G9 members in both paired worlds. Only `ga-05` was excluded for 0 and 1/24: both worlds ended with 28 living humans, but their G9 cohorts contained only seven and four people respectively. The corresponding restricted intervals were −12.93 to −1.45 points for zero and −8.60 to +2.14 for 1/24. All high-rate pairs qualified. No missing generation was counted as zero.

| Seed | 0: n / retention | 1/24 | 1/12 | 1/6 | Δ 0 | Δ 1/24 | Δ 1/6 |
|---|---:|---:|---:|---:|---:|---:|---:|
| ga-01 | 120 / 85.76% | 84 / 90.26% | 101 / 99.79% | 101 / 97.55% | -14.03 | -9.54 | -2.24 |
| ga-02 | 90 / 81.63% | 93 / 77.92% | 93 / 87.69% | 107 / 92.48% | -6.06 | -9.77 | +4.79 |
| ga-03 | 98 / 88.09% | 107 / 89.33% | 103 / 81.81% | 136 / 89.79% | +6.28 | +7.52 | +7.98 |
| ga-04 | 132 / 84.52% | 107 / 85.91% | 103 / 99.02% | 138 / 97.90% | -14.50 | -13.11 | -1.12 |
| ga-05 | 7 / 60.97% | 4 / 41.52% | 107 / 94.86% | 139 / 101.41% | -33.89 | -53.34 | +6.55 |
| ga-06 | 138 / 83.26% | 126 / 84.23% | 112 / 87.92% | 126 / 89.77% | -4.66 | -3.69 | +1.85 |
| ga-07 | 122 / 88.41% | 156 / 90.79% | 113 / 91.66% | 122 / 91.56% | -3.25 | -0.87 | -0.10 |
| ga-08 | 130 / 79.78% | 109 / 90.58% | 119 / 85.82% | 157 / 87.04% | -6.04 | +4.76 | +1.22 |
| ga-09 | 92 / 74.14% | 108 / 87.13% | 96 / 92.70% | 87 / 87.62% | -18.56 | -5.56 | -5.08 |
| ga-10 | 126 / 94.03% | 125 / 99.13% | 97 / 97.95% | 123 / 101.62% | -3.92 | +1.19 | +3.67 |

## Diversity through G10

![Mean gene-score diversity from G1 through G10 by mutation probability](./images/mutation-diversity.svg)

Each cell gives mean diversity / contributing worlds. The zero and low rates each lost one contributing world at G10, so their G9-to-G10 change also reflects sample composition.

| Generation | None | 1/24 | 1/12 | 1/6 |
|---|---:|---:|---:|---:|
| G1 | 13.723 / 10 | 13.723 / 10 | 13.723 / 10 | 13.723 / 10 |
| G2 | 13.053 / 10 | 13.158 / 10 | 13.187 / 10 | 13.309 / 10 |
| G3 | 12.572 / 10 | 12.928 / 10 | 13.066 / 10 | 13.169 / 10 |
| G4 | 12.220 / 10 | 12.238 / 10 | 13.076 / 10 | 12.940 / 10 |
| G5 | 12.096 / 10 | 12.154 / 10 | 12.845 / 10 | 12.900 / 10 |
| G6 | 11.811 / 10 | 12.182 / 10 | 12.627 / 10 | 12.869 / 10 |
| G7 | 11.583 / 10 | 12.083 / 10 | 12.610 / 10 | 12.881 / 10 |
| G8 | 11.316 / 10 | 11.844 / 10 | 12.600 / 10 | 12.950 / 10 |
| G9 | 11.252 / 10 | 11.494 / 10 | 12.599 / 10 | 12.834 / 10 |
| G10 | 11.280 / 9 | 11.882 / 9 | 12.291 / 10 | 12.861 / 10 |

## Secondary outcomes

Mean paired differences per world [95% interval]. Each interval is the paired mean ± the two-sided Student t critical value times the sample standard deviation of seed differences divided by √n. Intervals are exploratory and not adjusted for multiple comparisons.

| Rate vs 1/12 | Living | Births | Late fitness | Net/adult-year |
|---|---:|---:|---:|---:|
| 0 | -13.1 [-98.5, 72.3] | -23.4 [-182.8, 136.0] | +0.00346 [0.00026, 0.00665] | -0.0482 [-0.0987, 0.0022] |
| 1/24 | -15.7 [-111.3, 79.9] | -52.1 [-220.6, 116.4] | -0.00054 [-0.00553, 0.00445] | +0.0187 [-0.0446, 0.0820] |
| 1/6 | +30.2 [16.2, 44.2] | +32.9 [7.7, 58.1] | +0.00043 [-0.00195, 0.00281] | -0.0103 [-0.0790, 0.0583] |

## Mutation audit

These are cumulative counts from actual births. An attempt draws a signed step. A clipped step may still change the score. “Changed” counts differences from the pre-mutation SBX score after clipping but before budget repair. “Repaired” counts positions changed by the separate 600-point balancing step, whether mutated or not.

| Rate | Attempts | Observed per gene | Attempts/birth | Clipped | Changed | Repaired |
|---|---:|---:|---:|---:|---:|---:|
| 0 | 0 | 0.000% | 0.000 | 0 | 0 | 64550 |
| 1/24 | 3055 | 4.202% | 0.504 | 5 | 3055 | 62581 |
| 1/12 | 6728 | 8.521% | 1.022 | 4 | 6728 | 67884 |
| 1/6 | 14071 | 16.972% | 2.037 | 10 | 14071 | 71570 |

The separate synthetic check used the same 100,000 parent pairs at each rate (1.2 million gene positions per rate), including opposite 0/100 parents in 10% of cases. Its clipping rate is not representative of world births.

| Rate | Attempts | Positive | Clipped | Changed | Repaired |
|---|---:|---:|---:|---:|---:|
| 0 | 0 | 0 | 0 | 0 | 1,042,956 |
| 1/24 | 49,745 | 24,937 | 1,578 | 49,473 | 1,043,940 |
| 1/12 | 99,820 | 49,975 | 3,163 | 99,274 | 1,045,422 |
| 1/6 | 199,661 | 99,718 | 6,393 | 198,558 | 1,047,510 |

The [validation fixture](../tests/MutationChecks.cs) checked attempt and sign rates, step bounds, replay, crossover scores, anchor masks, repair order and final budgets. The [inheritance routine](../agents/humans/HumanGenetics.cs) consumes the original default draws even when suppressing an attempt. Extra high-rate steps use a separate seeded stream. This nests attempts and preserves the repair shuffle for matched birth seeds; actual parent combinations can diverge as worlds evolve.

## Reproduction and data

[Raw results (ZIP)](./mutation-data.zip) include 40 run logs and the validation log. Each world records initial founder scores, positions and supplies; 250 annual population, fitness and trait-count samples in catalog order; ten 25-year cohort checkpoints; and the year-150 parent links. The [summary checker](../tests/measure_mutation.gd) verified matched starting records, all 10,000 annual population and carrier-count records, 400 checkpoints and the year-150 pedigree links.

Godot 4.7.2 .NET, SDK 10.0.405, optimized Debug build on working tree based on `4abd1ef` with the local lifespan, SBX and experiment changes. Simulation assembly SHA-256: `F6D1504A3AFE980B27D8D5FC9AC3BED6F176ABCBE53AE5A880CAB0142B611B06`. Each 128 × 128 world started with 22 founders. The [runner](../tests/mutation.gd) used 270,000 fixed steps at 30 Hz, 36 seconds/year, bounded SBX (η = 10), 64 traits, two-pair 60/40 selection, 40/40/20 fitness, and signed 1–10 steps. Net output credits sampled net-value changes every ten steps to agents alive and adult at the interval end. No gameplay save was used.

Run from the project root in PowerShell. The first argument is the denominator; 0 disables mutation. To recheck archived logs without simulation, extract them into an empty project build-cache directory at `.godot/` and run just the last Godot command.

```powershell
dotnet build -p:Optimize=true
$prior = $env:DOTNET_PROCESSOR_COUNT
try {
    $env:DOTNET_PROCESSOR_COUNT = '1'
    godot_console --headless --log-file .godot/mutation-validation.log --script res://tests/mutation.gd -- --validate
    foreach ($i in 1..10) {
        $seedName = 'ga-{0:D2}' -f $i
        foreach ($d in 12, 0, 24, 6) {
            godot_console --headless --log-file ".godot/mutation-$d-$seedName.log" --script res://tests/mutation.gd -- $d $seedName
        }
    }
    godot_console --headless --log-file .godot/measure-mutation.log --script res://tests/measure_mutation.gd
} finally {
    $env:DOTNET_PROCESSOR_COUNT = $prior
}
```
