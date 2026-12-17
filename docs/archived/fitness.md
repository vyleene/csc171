# Fitness weights after the lifespan change

## Does hunger at tournament time distort selection?

**Yes, the timing of hunger can change the selected pair.** Across 3,286 two-pair tournaments in the ten baseline worlds, replacing only current hunger with its one-year exponentially weighted average changed 150 rankings (4.56%). With the original random draws, 24 tournaments (0.73%) would have selected the other pair. This measures sensitivity to hunger among eligible candidates, not whether the original choices were wrong.

**Keep current efficiency and instantaneous condition as the default for now.** A history-based ranking is reasonable if the design goal is to reward sustained condition rather than readiness twice. However, the 90-world experiment found no clear improvement in long-run adult condition or net output. The proposed combination of adult-only efficiency and smoothed condition raised mean condition by 0.00025 and lowered net output by 0.01962 per adult-year; both paired intervals included zero.

### Same candidates, same draw

For each baseline tournament, the [observer](../agents/humans/HumanFamilies.cs) rescored the same four candidate slots without advancing the random generator. All rows below hold age and efficiency fixed. The first four alternatives change condition as a whole. The last is a diagnostic, not a separate simulation: it replaces only hunger, leaving current health and fatigue untouched.

| Alternative | Ranking changes | Share | Different pair selected | Share |
|---|---:|---:|---:|---:|
| Lifetime | 263 | 8.00% | 47 | 1.43% |
| Rolling | 289 | 8.79% | 57 | 1.73% |
| EWMA | 262 | 7.97% | 50 | 1.52% |
| Hybrid | 200 | 6.09% | 39 | 1.19% |
| Hunger only | 150 | 4.56% | 24 | 0.73% |

The 60/40 rule explains why most ranking changes do not change the winner. Reversing an unequal ranking moves the first pair’s win threshold from 0.60 to 0.40 or vice versa. Only draws between those thresholds switch the winner. A rank change also includes entering or leaving a tie. These are one-decision comparisons, not counts of different children over a divergent 250-year history.

**Eligibility still uses current needs.** Adults require at least 75% health, less than 60% fatigue, and hunger below 60% (68% in groups of four or fewer), among other requirements. An otherwise healthy person who misses that cutoff never enters the tournament. Neither the 0.73% figure nor smoothing the ranking addresses those exclusions.

### Population outcomes

Each row combines ten matched 250-year worlds. The primary condition measure is the mean **instantaneous** condition across adult observations in years 150–250, even when the ranking uses history. The productivity measure is net value per adult-year over the same period. Hunger and the original efficiency index use the same adult observations. Common fitness, living population, cumulative births and G9 retention are measured at year 250. Living and births are totals; other columns average ten world means equally.

| Rule | Adult condition | Hunger | Net/adult-year | Efficiency index | Common fitness | Living | Births | G9 retention |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| A · Instant | 0.772778 | 0.25932 | 1.2777 | 0.52873 | 0.550508 | 3726 | 6573 | 90.37% |
| B · Lifetime | 0.772638 | 0.25888 | 1.2595 | 0.52811 | 0.550873 | 3773 | 6646 | 91.62% |
| C · Rolling | 0.772058 | 0.25929 | 1.2647 | 0.52798 | 0.552150 | 3783 | 6687 | 90.70% |
| D · EWMA | 0.772537 | 0.25899 | 1.2543 | 0.52752 | 0.553957 | 3689 | 6563 | 92.12% |
| E · Hybrid | 0.772560 | 0.25896 | 1.2611 | 0.52787 | 0.553491 | 3771 | 6644 | 91.76% |
| F · Adult | 0.772920 | 0.25885 | 1.2656 | 0.52779 | 0.548819 | 3774 | 6667 | 89.29% |
| G · Rolling net | 0.773084 | 0.25927 | 1.2486 | 0.52754 | 0.550725 | 3664 | 6572 | 91.54% |
| H · EWMA net | 0.773052 | 0.25877 | 1.2598 | 0.52762 | 0.550028 | 3674 | 6605 | 88.76% |
| I · Adult + EWMA | 0.773027 | 0.25861 | 1.2581 | 0.52846 | 0.553476 | 3764 | 6618 | 90.25% |

- **Condition (A–E):** Instantaneous condition led by only 0.00014 over lifetime averaging. EWMA improved condition in seven seeds but declined enough in three to lower the average. It had the highest G9 retention, a secondary outcome.
- **Efficiency (F–H):** Holding instantaneous condition fixed, none improved average net output. Adult-only efficiency produced more net value in two worlds, tied in one and produced less in seven.
- **Combined candidate (I):** The common fitness score rose from 0.550508 to 0.553476, but that score includes age and is not a direct productivity measure. Output fell in seven worlds.

### How the methods differ

All rules use the same 40/40/20 weights, fixed 90-year age reference, two-pair 60/40 selection, bounded SBX (η = 10), 64 traits, mutation and balancing. Only the scores used to rank eligible pairs vary.

| Rule | Condition used in selection | Efficiency used in selection |
|---|---|---|
| A | Current health, satiety and remaining energy combined by geometric mean | Current cumulative score |
| B | Mean of all sampled condition values since observation began | Current |
| C | Mean condition over the last simulated year | Current |
| D | Exponentially weighted moving average (EWMA), one-year half-life | Current |
| E | 80% D plus 20% A | Current |
| F | Current | Adult net value divided by observed adult years plus one |
| G | Current | Net value over the trailing year |
| H | Current | EWMA of annualized net increments, one-year half-life |
| I | D | Adult-only as in F |

A–E ran first. The highest mean adult condition determined which condition method to use in F–H. A won, so those comparisons used current condition. I tested the originally proposed combination separately. Selection and evaluation used the same ten seeds; this is an exploratory comparison, not an independent confirmation.

The [measurement fixture](../tests/HistoryChecks.cs) samples every ten simulation steps (108 times per year). Historical scores use the last completed sample. Lifetime starts at generation of the world for founders and at birth for others. Rolling condition averages available samples during warm-up. EWMA condition and hunger start at the first sample; the net rate starts at zero. The EWMA update weight is `1 − 0.5^(1/108)`. Rolling net sums available increments during its first year. All efficiency variants use the original transformation `0.5 + 0.5 × rate / (4 + |rate|)`. Rolling and EWMA net do not include the cumulative rule’s extra neutral year, so the comparison changes smoothing as well as the history window.

Net output credits each sampled change in the simulation’s net value to the agent’s stage at the end of the interval. Agents who die before a sample do not contribute that interval. G9 is the last generation with at least 30 members in all runs (minimum 65); one G10 cohort had only 18. Retention is the cohort’s diversity divided by founder diversity within that world.

<details>
<summary>Paired estimates against A, ten matched seeds</summary>

Differences are alternative minus A. Each interval is the mean paired difference ± 2.262 × its standard error (nine degrees of freedom). Counts are higher/equal/lower. Intervals are exploratory and not adjusted for multiple comparisons.

| Rule | Δ condition | 95% interval | H/E/L | Δ net/adult-year | 95% interval | H/E/L |
|---|---:|---:|---:|---:|---:|---:|
| B · Lifetime | -0.00014 | -0.00146 to 0.00118 | 4/0/6 | -0.01820 | -0.07826 to 0.04185 | 2/0/8 |
| C · Rolling | -0.00072 | -0.00241 to 0.00097 | 5/0/5 | -0.01302 | -0.06117 to 0.03513 | 4/0/6 |
| D · EWMA | -0.00024 | -0.00155 to 0.00107 | 7/0/3 | -0.02338 | -0.08126 to 0.03450 | 3/0/7 |
| E · Hybrid | -0.00022 | -0.00139 to 0.00095 | 4/1/5 | -0.01657 | -0.07394 to 0.04081 | 2/1/7 |
| F · Adult | +0.00014 | -0.00081 to 0.00110 | 4/1/5 | -0.01204 | -0.03579 to 0.01171 | 2/1/7 |
| G · Rolling net | +0.00031 | -0.00093 to 0.00154 | 5/0/5 | -0.02909 | -0.07314 to 0.01495 | 5/0/5 |
| H · EWMA net | +0.00027 | -0.00084 to 0.00139 | 7/0/3 | -0.01785 | -0.04841 to 0.01272 | 3/0/7 |
| I · Adult + EWMA | +0.00025 | -0.00121 to 0.00171 | 5/0/5 | -0.01962 | -0.06119 to 0.02196 | 3/0/7 |

</details>

<details>
<summary>Hunger and EWMA comparisons by baseline seed, plus paired outcome differences</summary>

The first four count columns after contests show changes relative to the same baseline decisions. The last three columns compare outcomes of separately simulated worlds.

| Seed | Contests | Hunger ranks | Hunger winners | EWMA ranks | EWMA winners | D − A condition | F − A net/year | I − A net/year |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| kinfield | 314 | 18 | 4 | 24 | 4 | -0.00265 | +0.01226 | +0.02193 |
| cross-02 | 141 | 5 | 0 | 11 | 2 | +0.00031 | -0.03734 | -0.03734 |
| cross-03 | 222 | 9 | 1 | 23 | 1 | +0.00148 | 0.00000 | -0.04977 |
| cross-04 | 478 | 17 | 2 | 37 | 8 | -0.00220 | -0.03031 | -0.06037 |
| cross-05 | 360 | 16 | 3 | 32 | 5 | -0.00324 | +0.06910 | +0.11789 |
| cross-06 | 356 | 21 | 6 | 22 | 8 | +0.00222 | -0.04243 | -0.05430 |
| cross-07 | 482 | 15 | 1 | 33 | 6 | +0.00078 | -0.03153 | -0.04357 |
| cross-08 | 399 | 25 | 4 | 32 | 6 | +0.00032 | -0.02190 | -0.06679 |
| cross-09 | 276 | 11 | 3 | 22 | 6 | +0.00013 | -0.02704 | -0.04902 |
| cross-10 | 258 | 13 | 0 | 26 | 4 | +0.00044 | -0.01121 | +0.02519 |

</details>

### Reproduce the history experiment

The [headless runner](../tests/history.gd) takes condition, efficiency and seed. All 90 worlds survived. The 900 checkpoints passed roster, cohort and rank-count checks. Founder chromosomes matched the previous controls; all 100 baseline checkpoints reproduced the earlier living counts, births and fitness. The observer is debug-only and the game defaults are unchanged.

```powershell
dotnet build -p:Optimize=true
$seeds = @('kinfield') + (2..10 | ForEach-Object { 'cross-{0:D2}' -f $_ })
$rules = 'instant current','lifetime current','rolling current','ewma current','hybrid current',
         'instant adult','instant rolling','instant ewma','ewma adult'
$priorProcessorCount = $env:DOTNET_PROCESSOR_COUNT
try {
    $env:DOTNET_PROCESSOR_COUNT = '1'
    foreach ($rule in $rules) {
        $condition, $efficiency = $rule.Split(' ')
        foreach ($seedName in $seeds) {
            godot_console --headless --log-file ".godot/hist-$condition-$efficiency-$seedName.log" --script res://tests/history.gd -- $condition $efficiency $seedName
        }
    }
} finally {
    $env:DOTNET_PROCESSOR_COUNT = $priorProcessorCount
}
```


## Ten-seed follow-up: 0/80/20 versus 40/40/20

**Keep 40/40/20 for now.** On seven new seeds, switching from 40/40/20 to 0/80/20 did not reliably improve adult efficiency, G10 diversity or population growth. The clearest positive result for 0/80/20 was a small increase in the common score averaged over years 150–250, in six of seven new worlds. This does not establish that agents became more productive.

Both rules keep condition at 20%. The alternative moves all 40 percentage points from age to efficiency. It removes the explicit age term from **parent ranking only**. Lifespan, eligibility and the common evaluation score remain unchanged.

### Did the pilot results repeat?

The original three seeds motivated this comparison. The seven new seeds (`cross-04` through `cross-10`) provide the independent check. Each difference below is **0/80/20 minus 40/40/20 per world**, then averaged across paired seeds. Higher/equal/lower counts refer to the seven new pairs. Retention changes are in percentage points.

| Outcome | Pilot Δ (3) | New Δ (7) | Approx. 95% interval for new Δ | Higher/equal/lower | All Δ (10) |
|---|---:|---:|---:|---:|---:|
| Living humans | +41.0 | +6.0 | -21.2 to 33.2 | 4/0/3 | +16.5 |
| Cumulative births | +53.0 | +19.0 | -14.9 to 52.9 | 5/0/2 | +29.2 |
| G10 diversity | +0.098 | +0.002 | -0.673 to 0.676 | 4/0/3 | +0.031 |
| G10 retention (pp change) | +0.69 | +0.01 | -4.92 to 4.93 | 4/0/3 | +0.21 |
| Common score | -0.002182 | +0.003559 | -0.008660 to 0.015778 | 4/0/3 | +0.001837 |
| Late common score | -0.000167 | +0.002622 | 0.000123 to 0.005121 | 6/0/1 | +0.001785 |
| Adult efficiency | +0.00083 | -0.00031 | -0.00442 to 0.00381 | 3/0/4 | +0.00003 |
| Late adult efficiency | +0.00082 | +0.00024 | -0.00082 to 0.00129 | 3/0/4 | +0.00041 |
| Adult condition | -0.00503 | +0.00313 | -0.00995 to 0.01621 | 4/0/3 | +0.00068 |
| Late adult condition | -0.00328 | +0.00356 | -0.00374 to 0.01086 | 5/0/2 | +0.00151 |
| Living age (years) | -0.37 | +0.92 | -1.81 to 3.65 | 4/0/3 | +0.53 |
| Age at parenthood (years) | +0.04 | +0.20 | -0.33 to 0.73 | 6/0/1 | +0.15 |
| Assigned lifespan (years) | +0.33 | +0.02 | -0.53 to 0.58 | 2/0/5 | +0.11 |
| Observed lifespan (years) | +0.51 | +0.42 | -0.17 to 1.01 | 4/2/1 | +0.45 |
| Mean living generation | -0.027 | -0.098 | -0.291 to 0.095 | 3/0/4 | -0.077 |
| G10 Vitality − G1 | -1.80 | -1.31 | -2.74 to 0.12 | 1/0/6 | -1.46 |
| G10 Endurance − G1 | +0.11 | -0.38 | -3.85 to 3.09 | 4/0/3 | -0.23 |

- **Growth:** The median new world gained two living people and ten births. The seven worlds together gained 42 living people, but `cross-09` alone gained 67. Excluding it as a sensitivity check changes the mean population difference from +6.0 to −4.2. It remains in all reported tables.
- **Genetic diversity:** Mean retention was 89.17% versus 89.18% on the new seeds. Individual changes ranged from −8.60 to +5.64 points. The pilot’s consistent advantage did not repeat. Vitality rose less under 0/80/20 in six of seven new worlds, but both rules still averaged a gain from G1.
- **Productivity and condition:** Doubling efficiency’s weight did not consistently raise adult efficiency. The average change was −0.00031 at year 250 and +0.00024 across the last five checkpoints. Condition also varied by seed.
- **Score and age:** The late score rose by 0.002622 on average and by 0.001921 without `cross-09`. The year-250 score rose in just four new worlds. Living agents were 0.92 years older on average, which matters because the common score still rewards age. The late result is exploratory, not a direct measure of productivity.
- **Lifespan and turnover:** The new worlds averaged 0.42 years longer observed lives and 0.20 years older parents under 0/80/20. Both intervals include zero. Removing the age term did not clearly accelerate generation turnover.

### Absolute means per world

Unlike the original pilot totals below, living population and births here are **means per world**. Late values average five checkpoints (150, 175, 200, 225 and 250) within each run. All other outcomes use year 250 or the stated birth cohort.

| Outcome | New: 40/40/20 | New: 0/80/20 | All: 40/40/20 | All: 0/80/20 |
|---|---:|---:|---:|---:|
| Living humans | 391.7 | 397.7 | 372.6 | 389.1 |
| Cumulative births | 680.3 | 699.3 | 657.3 | 686.5 |
| G10 diversity | 12.142 | 12.144 | 12.451 | 12.481 |
| G10 retention (%) | 89.17 | 89.18 | 90.16 | 90.37 |
| Common score | 0.548084 | 0.551643 | 0.550508 | 0.552345 |
| Late common score | 0.544800 | 0.547422 | 0.546315 | 0.548100 |
| Adult efficiency | 0.52738 | 0.52707 | 0.52693 | 0.52696 |
| Late adult efficiency | 0.52888 | 0.52911 | 0.52876 | 0.52917 |
| Adult condition | 0.77047 | 0.77360 | 0.77267 | 0.77336 |
| Late adult condition | 0.77107 | 0.77463 | 0.77272 | 0.77423 |
| Living age (years) | 41.53 | 42.45 | 42.08 | 42.61 |
| Age at parenthood (years) | 37.05 | 37.25 | 36.86 | 37.01 |
| Assigned lifespan (years) | 91.57 | 91.59 | 91.34 | 91.46 |
| Observed lifespan (years) | 90.78 | 91.21 | 90.59 | 91.04 |
| Mean living generation | 8.643 | 8.544 | 8.749 | 8.672 |
| G10 Vitality − G1 | 2.15 | 0.85 | 2.54 | 1.08 |
| G10 Endurance − G1 | 2.51 | 2.13 | 1.38 | 1.15 |

<details>
<summary>Paired differences by seed at year 250</summary>

The first three rows are the original pilot. Cohort sizes are shown as baseline / no age, not differences.

| Seed | Δ living | Δ births | Δ retention (pp) | Δ adult efficiency | Δ adult condition | Δ score | Δ observed years | G10 sizes |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| kinfield | +75 | +74 | +0.42 | +0.00066 | +0.01254 | -0.008804 | +0.28 | 82 / 90 |
| cross-02 | +1 | +1 | +1.48 | -0.00069 | -0.00736 | +0.001206 | 0.00 | 101 / 87 |
| cross-03 | +47 | +84 | +0.16 | +0.00252 | -0.02028 | +0.001053 | +1.26 | 77 / 67 |
| cross-04 | -16 | -15 | +2.42 | -0.00317 | +0.00299 | +0.002778 | 0.00 | 94 / 90 |
| cross-05 | -2 | +2 | -3.54 | +0.00028 | -0.00070 | -0.002034 | 0.00 | 80 / 89 |
| cross-06 | +2 | +50 | +5.64 | +0.00887 | +0.00282 | -0.012289 | +0.11 | 90 / 101 |
| cross-07 | -24 | -23 | -8.60 | +0.00097 | -0.00580 | +0.000284 | +1.26 | 109 / 82 |
| cross-08 | +8 | +29 | +5.09 | -0.00264 | +0.01617 | -0.006693 | +0.44 | 49 / 49 |
| cross-09 | +67 | +80 | -3.61 | -0.00415 | -0.01841 | +0.023620 | +1.36 | 62 / 57 |
| cross-10 | +7 | +10 | +2.65 | -0.00232 | +0.02486 | +0.019245 | -0.22 | 65 / 54 |

</details>

<details>
<summary>Mean differences at each checkpoint, seven new pairs</summary>

| Year | Δ living | Δ births | Δ common score | Δ adult efficiency | Δ adult condition |
|---|---:|---:|---:|---:|---:|
| 0 | 0.0 | 0.0 | 0.00000 | 0.00000 | 0.00000 |
| 25 | +0.3 | +0.3 | -0.00063 | +0.00064 | -0.00361 |
| 50 | -1.3 | -1.3 | +0.00400 | -0.00156 | +0.00637 |
| 75 | -2.0 | -2.3 | +0.00256 | +0.00039 | +0.00699 |
| 100 | +2.4 | +2.0 | -0.00234 | +0.00344 | +0.00191 |
| 125 | +6.9 | +6.9 | -0.00410 | -0.00148 | +0.01124 |
| 150 | +12.7 | +10.7 | +0.00128 | +0.00198 | +0.01116 |
| 175 | +18.0 | +17.7 | +0.00049 | +0.00120 | +0.01215 |
| 200 | +17.6 | +19.3 | +0.00193 | -0.00055 | -0.00179 |
| 225 | +12.7 | +18.0 | +0.00585 | -0.00114 | -0.00685 |
| 250 | +6.0 | +19.0 | +0.00356 | -0.00031 | +0.00313 |

</details>

### Design and verification

The [fitness runner](../tests/fitness.gd) used the same 250-year settings as the pilot: attribute-dependent lifespan, 22 founders, 64 traits, bounded SBX (η = 10), 1/12 mutation probability and two-pair 60/40 tournaments. The [fixture](../tests/FitnessChecks.cs) scores both populations with the gameplay 40/40/20 formula using the fixed 90-year reference.

The extension ran 14 new worlds and replayed the three pilot no-age worlds to capture completed lives. The three existing baseline runs with completed-life data supplied the other controls. Replays do not add independent seeds. All 20 populations survived. Founder chromosomes matched within each pair, all 220 checkpoints passed cohort and gene-budget checks, and all 66 original pilot checkpoints matched on their original fields. G10 included at least 49 people in every run.

Observed lifespan covers 3,804 completed lives across both rules, using non-founder births with recorded birth time at or before year 125. In the `cross-06` no-age run, the strict time cutoff included 211 people versus 212 births in the year-125 step snapshot. The analysis uses the recorded-time cutoff throughout.

Intervals use the mean paired difference ± 2.447 × the sample standard deviation of the seven differences divided by √7 (paired t interval, six degrees of freedom). These are descriptive uncertainty estimates for a small seed sample, not adjusted for the number of outcomes examined. The combined ten-seed means include the pilot that motivated the follow-up.

To reproduce all ten pairs from the project root:

```powershell
dotnet build
$seeds = @('kinfield') + (2..10 | ForEach-Object { 'cross-{0:D2}' -f $_ })
foreach ($seedName in $seeds) {
    foreach ($arm in 'baseline','no-age') {
        godot_console --headless --log-file ".godot/noage-study-$arm-$seedName.log" --script res://tests/fitness.gd -- $arm $seedName
    }
}
```

## Original three-seed pilot


**Keep 40% age, 40% efficiency, 20% condition and the 90-year reference for now.** The baseline had the highest mean score at year 250, but its lead over the efficiency-heavy rule was only 0.000140. Removing age from selection produced more births, more living humans and greater G10 diversity in all three seeds. That makes it the most useful alternative to retest if growth and diversity matter more than the current score.

This pilot used 18 fresh worlds: six rules × three matched seeds × 250 years. All survived. Each rule changed only how competing parent pairs were ranked. **Every population was evaluated with the same baseline formula**, not with the rule that selected its parents. That makes scores comparable, but the baseline score still rewards age and is not an independent measure of evolutionary success.

## Follow-up: divide age by each person's maximum age?

**Retain the fixed 90-year reference.** Individual normalization produced a younger population and 70 more living people, but the common score fell in every seed and mean G10 diversity retention fell by 1.84 percentage points. Actual lifespan changed little. These three seed pairs do not establish that shorter-lived agents generally reproduce more.

Nine fresh 250-year runs varied only the denominator of the age term used to rank prospective parents. All used 40/40/20 weights, bounded SBX, two contestants and a 60/40 draw. All nine populations survived. As in the original study, the common score uses 90 years for everyone. The fixed-reference runs reproduced all 66 earlier checkpoint records on the original metrics.

| Selection denominator | Common score | Late mean | Living | Births | G10 diversity | G10 retention |
|---|---:|---:|---:|---:|---:|---:|
| 90 years | 0.556163 | 0.549849 | 984 | 1,811 | 13.1703 | 92.47% |
| 120 years | 0.554705 | 0.547712 | 1,053 | 1,874 | 13.0628 | 91.68% |
| Individual maximum | 0.547989 | 0.547221 | 1,054 | 1,868 | 12.9230 | 90.62% |

| Denominator | Living age | Parent age | Living generation | Assigned limit, all births | G10 Δ Vitality | G10 Δ Endurance |
|---|---:|---:|---:|---:|---:|---:|
| 90 years | 43.36 | 36.42 | 9.00 | 90.81 | +3.44 | −1.24 |
| 120 years | 43.03 | 36.43 | 8.97 | 90.95 | +3.01 | −1.73 |
| Individual maximum | 41.33 | 36.20 | 9.19 | 90.44 | −0.80 | −0.68 |

The common score rewards age. With individual normalization, the living population averaged 2.03 years younger than baseline, while adult efficiency (0.5270 vs 0.5259) and condition (0.7829 vs 0.7778) were slightly higher. The lower common score is not evidence of worse health. Parents were only 0.21 years younger on average; all three rules reached G11, G12 and G11 respectively in the same seed order below.

### Did shorter-lived agents gain a reproductive advantage?

At equal age, efficiency and condition, dividing by a smaller maximum age gives a higher selection score. To check realized outcomes, the [fixture](../tests/FitnessChecks.cs) followed all non-founder births through year 125 to death. By year 250, all had passed even the 120-year upper bound. The two rightmost columns give mean lifetime direct children per person, including childless agents, grouped by **assigned limit**, not actual age at death. Counts are pooled; means give each seed equal weight.

| Denominator | Completed lives | Assigned limit (years) | Age at death (years) | Children, limit < 90 | Children, limit ≥ 90 |
|---|---:|---:|---:|---:|---:|
| 90 years | 542 | 90.81 | 90.15 | 2.861 | 2.897 |
| 120 years | 540 | 90.85 | 90.24 | 2.836 | 2.889 |
| Individual maximum | 535 | 90.62 | 90.04 | 2.872 | 2.764 |

Under individual normalization the shorter-limit group averaged 0.108 more children. But compared with fixed 90, the gap widened in favor of that group only in `cross-03`, was unchanged in `cross-02`, and moved the other way in `kinfield`. The groups also differ in genes and time eligible to reproduce. This is a descriptive comparison, not an isolated effect of lifespan.

| Seed | Score, 90 → individual | Living, 90 → individual | G10 retention, 90 → individual | Children gap (<90 minus ≥90), 90 → individual |
|---|---:|---:|---:|---:|
| kinfield | 0.569416 → 0.561229 | 338 → 411 | 95.58% → 89.32% | −0.010 → −0.095 |
| cross-02 | 0.543690 → 0.543363 | 335 → 341 | 92.71% → 91.43% | +0.076 → +0.076 |
| cross-03 | 0.555385 → 0.539376 | 311 → 302 | 89.10% → 91.12% | −0.175 → +0.342 |

## Original weight experiment: year 250 results

Living population and births are totals. Other values are unweighted means across the three seeds. Δ is the within-seed score difference from baseline, averaged before rounding. Late mean uses the five checkpoints from years 150 through 250, not five independent replicates.

| Selection rule | Common score | Δ vs baseline | Late mean | Living | Births | G10 diversity | G10 retention |
|---|---:|---:|---:|---:|---:|---:|---:|
| Baseline | 0.556163 | 0.000000 | 0.549849 | 984 | 1811 | 13.1703 | 92.47% |
| No age | 0.553982 | -0.002182 | 0.549682 | 1107 | 1970 | 13.2684 | 93.15% |
| Efficiency | 0.556023 | -0.000140 | 0.549513 | 1093 | 1952 | 12.7962 | 89.92% |
| Age | 0.549127 | -0.007036 | 0.546231 | 1089 | 1927 | 13.1881 | 92.60% |
| Condition | 0.549464 | -0.006699 | 0.547981 | 1011 | 1820 | 12.9557 | 90.97% |
| 120-year reference | 0.554705 | -0.001458 | 0.547712 | 1053 | 1874 | 13.0628 | 91.68% |

- **No age:** 123 more living humans and 159 more births than baseline. Retention rose by 0.68 percentage points. Its late mean was just 0.000167 lower. Year-250 scores rose in two seeds, but the decline in `kinfield` outweighed those gains.
- **Efficiency:** Near the baseline on score, but G10 retention dropped to 82.63% in `cross-03`. Giving efficiency more weight did not improve mean adult efficiency.
- **Age and 120-year reference:** Both matched the baseline endpoint in two seeds. Their mean differences came from `kinfield` alone. This is weak evidence for changing either age weight or reference.
- **Condition:** Adult condition rose from 0.7778 to 0.7823, but the population was younger and its common score fell. A lower score does not necessarily mean worse health.

## Selection rules

| Rule | Age | Efficiency | Condition | Age reference | Runner argument |
|---|---:|---:|---:|---:|---|
| Baseline | 40% | 40% | 20% | 90 | `baseline` |
| No age | 0% | 80% | 20% | 90 (unused) | `no-age` |
| Efficiency | 20% | 60% | 20% | 90 | `efficiency` |
| Age | 60% | 20% | 20% | 90 | `age` |
| Condition | 20% | 40% | 40% | 90 | `condition` |
| 120-year reference | 40% | 40% | 20% | 120 | `reference120` |

The [common score](../agents/humans/HumanGenetics.cs) is `0.4 × min(age in years / 90, 1) + 0.4 × efficiency + 0.2 × condition`. Efficiency scores net production per observed year with a neutral prior. Condition is the geometric mean of health, satiety and remaining energy. The [tournament](../agents/humans/HumanFamilies.cs) compares the geometric means of the two partners’ selection scores. Moving weight off age also moves weight onto another component; this is not an isolated test of age alone.

**The age reference is not a lifespan limit.** [Base lifespan](../agents/humans/HumanAttributes.cs) is 65 + 0.35 × Vitality + 0.15 × Endurance years. [Long-Lived and Short-Lived](../agents/humans/HumanAgent.cs) add or subtract five years. Elderhood starts at two-thirds of the individual limit. Even at the maximum of 120 years, an agent becomes an elder at 80. Only adults compete, so neither reference clips eligible parents. Using 120 instead of 90 reduces the age contribution to ranking by 25%; it does not extend anyone’s life.

## Age, turnover and inherited scores

| Rule | Living age | Adult efficiency | Adult condition | Parent age | Offspring age limit | Living generation | Δ Vitality | Δ Endurance |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| Baseline | 43.36 | 0.5259 | 0.7778 | 36.42 | 90.81 | 9.00 | 3.44 | -1.24 |
| No age | 42.99 | 0.5267 | 0.7728 | 36.45 | 91.14 | 8.97 | 1.64 | -1.13 |
| Efficiency | 43.49 | 0.5244 | 0.7756 | 36.66 | 91.46 | 8.86 | 3.69 | -1.66 |
| Age | 41.75 | 0.5262 | 0.7812 | 36.33 | 90.58 | 9.04 | 1.31 | -1.47 |
| Condition | 41.84 | 0.5282 | 0.7823 | 36.34 | 90.93 | 9.04 | 1.25 | 0.20 |
| 120-year reference | 43.03 | 0.5257 | 0.7837 | 36.43 | 90.95 | 8.97 | 3.01 | -1.73 |

Ages are in years. Adult metrics exclude children and elders. Parent age averages both parents at each birth, counting siblings separately. Offspring age limit is the mean assigned maximum age across all births, not age at death. Living generation is the average generation number of survivors, with founders numbered G1. Gene changes compare G10 with the same seed’s G1, including deceased cohort members.

**Were lifespan genes favored?** Under baseline, Vitality gained 3.44 points on average, but 9.19 points in `kinfield` and only 0.06 and 1.08 in the other worlds. Endurance lost 1.24 points on average. Empathy gained more than either (+5.55). These results do not show a consistent advantage for both lifespan genes.

**Did turnover slow?** Mean parent age varied only from 36.33 to 36.66 across rules, with no consistent increase under greater age weight. For historical context, the [earlier 60% SBX baseline](./selection.md) recorded 2,053 births versus 1,811 now. Yet the mean generation number across the entire roster (including founders and deaths) rose from 6.79 to 6.98. Fewer births did not mean fewer generations. All six new rules used attribute-dependent lifespans; the historical comparison does not isolate lifespan as a cause.

## Paired outcomes

G10 was the latest generation with at least 30 members in every world (minimum 40). Diversity is the average of the 12 within-cohort population standard deviations of balanced gene scores. Retention is G10 diversity divided by G1 diversity within each seed. The final column is the highest generation reached, even if small.

| Rule | Seed | Common score | Δ score | Living | Births | G10 size / diversity | Retention | Δ Vitality | Δ Endurance | Last G |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Baseline | kinfield | 0.569416 | 0.000000 | 338 | 682 | 82 / 13.0280 | 95.58% | 9.19 | -2.72 | 11 |
| Baseline | cross-02 | 0.543690 | 0.000000 | 335 | 599 | 101 / 13.3880 | 92.71% | 0.06 | -1.53 | 12 |
| Baseline | cross-03 | 0.555385 | 0.000000 | 311 | 530 | 77 / 13.0949 | 89.10% | 1.08 | 0.53 | 11 |
| No age | kinfield | 0.560612 | -0.008804 | 413 | 756 | 90 / 13.0852 | 96.00% | 5.68 | -2.28 | 12 |
| No age | cross-02 | 0.544895 | 0.001206 | 336 | 600 | 87 / 13.6021 | 94.20% | -0.32 | -0.82 | 12 |
| No age | cross-03 | 0.556438 | 0.001053 | 358 | 614 | 67 / 13.1180 | 89.26% | -0.44 | -0.30 | 11 |
| Efficiency | kinfield | 0.563547 | -0.005869 | 406 | 744 | 93 / 13.0512 | 95.75% | 9.65 | -3.55 | 11 |
| Efficiency | cross-02 | 0.544056 | 0.000366 | 336 | 600 | 97 / 13.1935 | 91.37% | 0.62 | -1.05 | 12 |
| Efficiency | cross-03 | 0.560468 | 0.005083 | 351 | 608 | 40 / 12.1438 | 82.63% | 0.78 | -0.38 | 11 |
| Age | kinfield | 0.548307 | -0.021108 | 443 | 798 | 115 / 13.0813 | 95.97% | 2.79 | -3.40 | 12 |
| Age | cross-02 | 0.543690 | 0.000000 | 335 | 599 | 101 / 13.3880 | 92.71% | 0.06 | -1.53 | 12 |
| Age | cross-03 | 0.555385 | 0.000000 | 311 | 530 | 77 / 13.0949 | 89.10% | 1.08 | 0.53 | 11 |
| Condition | kinfield | 0.560602 | -0.008813 | 375 | 717 | 73 / 12.8099 | 93.98% | 5.22 | -2.78 | 11 |
| Condition | cross-02 | 0.544439 | 0.000749 | 335 | 599 | 97 / 13.3928 | 92.75% | -0.48 | -0.94 | 12 |
| Condition | cross-03 | 0.543351 | -0.012033 | 301 | 504 | 79 / 12.6643 | 86.17% | -0.99 | 4.30 | 11 |
| 120-year reference | kinfield | 0.565041 | -0.004375 | 407 | 745 | 95 / 12.7055 | 93.22% | 7.88 | -4.18 | 11 |
| 120-year reference | cross-02 | 0.543690 | 0.000000 | 335 | 599 | 101 / 13.3880 | 92.71% | 0.06 | -1.53 | 12 |
| 120-year reference | cross-03 | 0.555385 | 0.000000 | 311 | 530 | 77 / 13.0949 | 89.10% | 1.08 | 0.53 | 11 |

<details>
<summary>Every 25 years: mean common score / total living population</summary>

| Year | Baseline | No age | Efficiency | Age | Condition | 120-year reference |
|---|---|---|---|---|---|---|
| 0 | 0.48230 / 66 | 0.48230 / 66 | 0.48230 / 66 | 0.48230 / 66 | 0.48230 / 66 | 0.48230 / 66 |
| 25 | 0.51667 / 116 | 0.51148 / 121 | 0.51148 / 121 | 0.51667 / 116 | 0.51667 / 116 | 0.51667 / 116 |
| 50 | 0.54163 / 190 | 0.54079 / 193 | 0.54079 / 193 | 0.54163 / 190 | 0.54163 / 190 | 0.54163 / 190 |
| 75 | 0.50935 / 244 | 0.50967 / 250 | 0.50967 / 250 | 0.50935 / 244 | 0.50935 / 244 | 0.50935 / 244 |
| 100 | 0.53161 / 351 | 0.53314 / 361 | 0.53314 / 361 | 0.53161 / 351 | 0.53317 / 348 | 0.53161 / 351 |
| 125 | 0.53182 / 468 | 0.52752 / 496 | 0.52752 / 496 | 0.53182 / 468 | 0.53340 / 460 | 0.53234 / 466 |
| 150 | 0.54467 / 581 | 0.54569 / 621 | 0.54569 / 621 | 0.54467 / 581 | 0.54606 / 559 | 0.54500 / 578 |
| 175 | 0.54553 / 701 | 0.54531 / 743 | 0.54311 / 744 | 0.54564 / 703 | 0.54354 / 677 | 0.54235 / 704 |
| 200 | 0.55414 / 796 | 0.55207 / 870 | 0.55319 / 872 | 0.54800 / 835 | 0.55213 / 782 | 0.54822 / 832 |
| 225 | 0.54874 / 892 | 0.55136 / 975 | 0.54956 / 972 | 0.54371 / 950 | 0.54870 / 887 | 0.54829 / 928 |
| 250 | 0.55616 / 984 | 0.55398 / 1107 | 0.55602 / 1093 | 0.54913 / 1089 | 0.54946 / 1011 | 0.55471 / 1053 |

</details>

## Controls and verification

The [runner](../tests/fitness.gd) and [measurement code](../tests/FitnessChecks.cs) used Godot 4.7.2 .NET Debug, 128 × 128 worlds, 22 founders, 64 unchanged traits, bounded SBX (η = 10), mutation probability 1/12 per gene, ±1–10 steps, 600-point repair, and two-pair 60/40 tournaments. Each world ran 270,000 steps at 30 Hz, with 36 seconds per year. There was no player intervention. Gameplay defaults were not changed.

Founder chromosomes matched across all six rules within each seed. All 198 checkpoints passed roster, cohort, gene-budget and age checks where applicable. The baseline scoring implementation matched the gameplay formula for every living agent at each baseline checkpoint. The genetics suite passed. Tournament wins below are pooled over non-tied contests; endpoint wins and ties compare three seed pairs, not individual agents.

| Rule | Contests | Fitter wins | Observed rate | Seeds above baseline | Equal |
|---|---:|---:|---:|---:|---:|
| Baseline | 677 | 399 | 58.94% | 0 | 3 |
| No age | 796 | 472 | 59.30% | 2 | 0 |
| Efficiency | 799 | 465 | 58.20% | 2 | 0 |
| Age | 715 | 428 | 59.86% | 0 | 2 |
| Condition | 657 | 399 | 60.73% | 1 | 0 |
| 120-year reference | 666 | 404 | 60.66% | 0 | 2 |

## Reproduce the three-seed pilot and normalization comparison

From the project root in PowerShell:

```powershell
dotnet build
# For the normalization follow-up alone, use 'baseline','reference120','individual'.
foreach ($arm in 'baseline','no-age','efficiency','age','condition','reference120','individual') {
    foreach ($seedName in 'kinfield','cross-02','cross-03') {
        godot_console --headless --log-file ".godot/fit-$arm-$seedName.log" --script res://tests/fitness.gd -- $arm $seedName
    }
}
```

Each log contains the founder chromosomes and 11 JSON metrics records. The three seeds are the independent replicates; more matched seeds are needed before treating small differences as reliable.
