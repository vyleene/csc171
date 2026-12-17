# Uniform vs. simulated binary crossover in Kinfield

For comparisons within bounded SBX, see the [distribution index sensitivity results](./mutation.md#sbx-distribution-index-sensitivity).

## 64 traits: year 250 results

**SBX retained more genetic diversity and produced more births in all three paired worlds.** At generation 10, SBX retained 91.75% of founder diversity on average, compared with 85.71% for uniform. Fitness was 0.77% higher on average but fell in `cross-03`. Three seeds are too few to establish a general fitness advantage.

| Year 250 metric | Uniform | Bounded SBX (η = 10) | SBX − uniform |
|---|---:|---:|---:|
| Mean living fitness | 0.551904 | 0.556161 | +0.004257 |
| Mean G10 diversity | 12.1962 | 13.0644 | +0.8682 |
| Mean G10 retention (%) | 85.71 | 91.75 | +6.04 pp |
| Living humans | 944 | 1142 | +198 |
| Cumulative births | 1712 | 2053 | +341 |
| Newly expressed instances | 2127 | 2700 | +573 |
| Newly expressed per birth | 1.2424 | 1.3151 | +0.0727 |

Means weight the three worlds equally. Retention is 100 × G10 diversity / G1 diversity within each seed, then averaged; pp means percentage points. Population and birth counts are totals. The newly expressed rate divides total child–trait instances absent from both parents by total births.

| Seed | Operator | Living | Births | Fitness | Distinct child traits / 64 | G10 size / diversity | Retention |
|---|---|---:|---:|---:|---:|---:|---:|
| kinfield | Uniform | 351 | 644 | 0.556468 | 63 | 84 / 12.6611 | 92.89% |
| kinfield | SBX | 428 | 792 | 0.558368 | 64 | 107 / 13.1172 | 96.24% |
| cross-02 | Uniform | 363 | 650 | 0.539955 | 63 | 70 / 11.8324 | 81.94% |
| cross-02 | SBX | 370 | 669 | 0.556620 | 64 | 78 / 12.9889 | 89.95% |
| cross-03 | Uniform | 230 | 418 | 0.559290 | 60 | 38 / 12.0952 | 82.30% |
| cross-03 | SBX | 344 | 592 | 0.553495 | 64 | 65 / 13.0872 | 89.05% |

All six populations reached G11, but each G11 cohort had only 4–29 members. G10 was the last generation with at least 30 members in every run. SBX reached all 64 traits among children in every world; uniform reached 60–63. Larger cohorts provide more opportunities to observe rare traits.

On 2026-12-17 the [runner](../tests/crossover.gd) replayed the 64-trait experiment below from year zero through 270,000 fixed steps per world. All 42 checkpoint records through year 150 matched the previous logs exactly. The additional 100 years extend the same three seed pairs, not independent replications.

<details>
<summary>Year 250 cohort sizes and diversity by generation</summary>

Each cell is cohort size / diversity, including deceased members. Later births can change the size and diversity of a generation already present at year 150.

| Generation | kinfield uniform | kinfield SBX | cross-02 uniform | cross-02 SBX | cross-03 uniform | cross-03 SBX |
|---|---:|---:|---:|---:|---:|---:|
| G1 | 22 / 13.6300 | 22 / 13.6300 | 22 / 14.4401 | 22 / 14.4401 | 22 / 14.6967 | 22 / 14.6967 |
| G2 | 35 / 13.4448 | 34 / 12.9941 | 23 / 13.3344 | 24 / 14.6142 | 21 / 13.8023 | 27 / 15.1625 |
| G3 | 33 / 13.0669 | 49 / 12.7871 | 40 / 13.0210 | 34 / 14.2052 | 22 / 13.4769 | 30 / 12.6538 |
| G4 | 46 / 12.4022 | 61 / 13.1882 | 42 / 12.5098 | 50 / 13.1557 | 37 / 13.1734 | 43 / 14.0675 |
| G5 | 66 / 13.3716 | 73 / 13.5136 | 58 / 13.1054 | 68 / 13.6341 | 47 / 13.5211 | 58 / 14.4283 |
| G6 | 74 / 12.6141 | 88 / 13.6298 | 79 / 12.7291 | 88 / 13.6641 | 52 / 13.1790 | 81 / 14.2810 |
| G7 | 75 / 12.5820 | 102 / 13.3638 | 96 / 12.4994 | 101 / 13.3844 | 60 / 12.6876 | 91 / 13.9414 |
| G8 | 102 / 12.5239 | 122 / 13.4239 | 112 / 12.3090 | 100 / 13.3203 | 72 / 12.4836 | 93 / 13.6511 |
| G9 | 108 / 12.6666 | 129 / 12.9284 | 116 / 12.3442 | 97 / 13.3257 | 65 / 12.0853 | 100 / 13.6482 |
| G10 | 84 / 12.6611 | 107 / 13.1172 | 70 / 11.8324 | 78 / 12.9889 | 38 / 12.0952 | 65 / 13.0872 |
| G11 | 21 / 11.8358 | 27 / 12.2849 | 14 / 11.1790 | 29 / 12.5349 | 4 / 7.3340 | 4 / 8.6998 |

</details>

<details>
<summary>64-trait checkpoints from year 175 through year 250</summary>

| Seed | Year | Operator | Living | Births | Mean living fitness | Trait instances | Distinct | Newly expressed |
|---|---:|---|---:|---:|---:|---:|---:|---:|
| kinfield | 175 | Uniform | 249 | 349 | 0.551694 | 1090 | 63 | 486 |
| kinfield | 175 | SBX | 306 | 438 | 0.544879 | 1377 | 64 | 611 |
| cross-02 | 175 | Uniform | 240 | 331 | 0.541961 | 1220 | 61 | 430 |
| cross-02 | 175 | SBX | 256 | 349 | 0.553699 | 1355 | 63 | 447 |
| cross-03 | 175 | Uniform | 161 | 215 | 0.563786 | 824 | 55 | 272 |
| cross-03 | 175 | SBX | 224 | 300 | 0.535833 | 1081 | 64 | 398 |
| kinfield | 200 | Uniform | 276 | 433 | 0.557683 | 1376 | 63 | 587 |
| kinfield | 200 | SBX | 350 | 543 | 0.554068 | 1711 | 64 | 763 |
| cross-02 | 200 | Uniform | 269 | 409 | 0.555519 | 1507 | 63 | 530 |
| cross-02 | 200 | SBX | 308 | 468 | 0.536351 | 1777 | 64 | 585 |
| cross-03 | 200 | Uniform | 193 | 281 | 0.562855 | 1028 | 59 | 347 |
| cross-03 | 200 | SBX | 264 | 381 | 0.549612 | 1364 | 64 | 505 |
| kinfield | 225 | Uniform | 317 | 541 | 0.550832 | 1747 | 63 | 711 |
| kinfield | 225 | SBX | 395 | 669 | 0.553344 | 2129 | 64 | 925 |
| cross-02 | 225 | Uniform | 325 | 525 | 0.548779 | 1915 | 63 | 658 |
| cross-02 | 225 | SBX | 333 | 560 | 0.549350 | 2109 | 64 | 691 |
| cross-03 | 225 | Uniform | 214 | 355 | 0.546127 | 1238 | 59 | 428 |
| cross-03 | 225 | SBX | 309 | 492 | 0.538870 | 1757 | 64 | 658 |
| kinfield | 250 | Uniform | 351 | 644 | 0.556468 | 2112 | 63 | 837 |
| kinfield | 250 | SBX | 428 | 792 | 0.558368 | 2534 | 64 | 1068 |
| cross-02 | 250 | Uniform | 363 | 650 | 0.539955 | 2315 | 63 | 794 |
| cross-02 | 250 | SBX | 370 | 669 | 0.556620 | 2511 | 64 | 842 |
| cross-03 | 250 | Uniform | 230 | 418 | 0.559290 | 1428 | 60 | 496 |
| cross-03 | 250 | SBX | 344 | 592 | 0.553495 | 2095 | 64 | 790 |

</details>

## 64 traits: year 150 results

**SBX produced more births and higher sixth-generation diversity in every seed, but mean living fitness was nearly unchanged.** Fitness rose in two worlds and fell in `cross-03`, leaving a mean difference of just +0.000271 (+0.05%). All six populations survived. With three paired seeds, these results do not establish a fitness advantage.

| Metric | Uniform | Bounded SBX (η = 10) | SBX − uniform |
|---|---:|---:|---:|
| Mean living fitness | 0.537966 | 0.538237 | +0.000271 |
| Mean G6 diversity (gene points) | 12.8039 | 13.5973 | +0.7934 |
| Living humans | 546 | 643 | +97 |
| Cumulative births | 689 | 817 | +128 |
| Newly expressed trait instances | 914 | 1,116 | +202 |
| Newly expressed instances per birth | 1.3266 | 1.3660 | +0.0394 |

The two means weight each seed equally. Counts are totals across worlds. A newly expressed instance is a child expressing a trait neither parent expressed; one child can contribute several. Dividing by births shows a **3.0% increase per birth**, much smaller than the 22.1% increase in total instances. Fitness includes age, productivity and current condition, not just inherited scores.

### Paired results at year 150

| Seed | Operator | Living | Births | Fitness | Distinct child traits / 64 | Newly expressed per birth | G6 size / diversity |
|---|---|---:|---:|---:|---:|---:|---:|
| kinfield | Uniform | 211 | 271 | 0.540457 | 63 | 1.3653 | 63 / 12.5827 |
| kinfield | SBX | 253 | 333 | 0.544348 | 64 | 1.4144 | 80 / 13.5686 |
| cross-02 | Uniform | 193 | 243 | 0.541112 | 61 | 1.2922 | 61 / 12.5384 |
| cross-02 | SBX | 209 | 259 | 0.549680 | 63 | 1.3089 | 67 / 13.5578 |
| cross-03 | Uniform | 142 | 175 | 0.532330 | 54 | 1.3143 | 37 / 13.2907 |
| cross-03 | SBX | 181 | 225 | 0.520684 | 64 | 1.3600 | 50 / 13.6656 |

G6 is the last generation with at least 30 members in all six runs. Diversity averages the 12 within-generation population standard deviations of the final balanced gene scores, including deceased cohort members. SBX reached all 64 traits among children in two worlds, versus none under uniform.

### Run conditions

On 2026-12-17, both operators ran on the same working tree based on `66c225f` with the expanded [trait catalog](../agents/humans/HumanTraits.cs) (Git blob `e2d7cf53`). The [headless runner](../tests/crossover.gd) used Godot 4.7.2 .NET Debug, 22 founders per 128 × 128 world, 162,000 steps at 30 Hz and the same selection, mutation and repair settings described below. All three pairs matched at year zero, including founder diversity. The genetics suite passed all 128 threshold checks and the SBX checks.

The earlier 32-trait pilot showed a larger fitness difference (+0.009071). Other simulation code also changed between runs, so the difference between pilots cannot be attributed to trait count alone.

<details>
<summary>64-trait checkpoints every 25 years (both operators)</summary>

Counts of trait instances, distinct traits and newly expressed instances are cumulative across all births, excluding founders.

| Seed | Year | Operator | Living | Births | Mean living fitness | Trait instances | Distinct | Newly expressed |
|---|---:|---|---:|---:|---:|---:|---:|---:|
| kinfield | 0 | Uniform | 22 | 0 | 0.481864 | 0 | 0 | 0 |
| kinfield | 0 | SBX | 22 | 0 | 0.481864 | 0 | 0 | 0 |
| kinfield | 25 | Uniform | 41 | 19 | 0.516711 | 55 | 38 | 31 |
| kinfield | 25 | SBX | 44 | 22 | 0.506312 | 57 | 36 | 25 |
| kinfield | 50 | Uniform | 74 | 52 | 0.528845 | 142 | 55 | 69 |
| kinfield | 50 | SBX | 73 | 52 | 0.533948 | 154 | 52 | 76 |
| kinfield | 75 | Uniform | 91 | 90 | 0.506563 | 259 | 61 | 129 |
| kinfield | 75 | SBX | 114 | 113 | 0.490972 | 335 | 63 | 168 |
| kinfield | 100 | Uniform | 136 | 140 | 0.535486 | 403 | 62 | 196 |
| kinfield | 100 | SBX | 164 | 168 | 0.539302 | 514 | 63 | 251 |
| kinfield | 125 | Uniform | 165 | 196 | 0.541593 | 599 | 62 | 276 |
| kinfield | 125 | SBX | 219 | 248 | 0.543751 | 779 | 63 | 346 |
| kinfield | 150 | Uniform | 211 | 271 | 0.540457 | 823 | 63 | 370 |
| kinfield | 150 | SBX | 253 | 333 | 0.544348 | 1051 | 64 | 471 |
| cross-02 | 0 | Uniform | 22 | 0 | 0.482475 | 0 | 0 | 0 |
| cross-02 | 0 | SBX | 22 | 0 | 0.482475 | 0 | 0 | 0 |
| cross-02 | 25 | Uniform | 40 | 18 | 0.516776 | 56 | 37 | 17 |
| cross-02 | 25 | SBX | 35 | 13 | 0.532088 | 46 | 32 | 16 |
| cross-02 | 50 | Uniform | 65 | 43 | 0.538615 | 147 | 45 | 62 |
| cross-02 | 50 | SBX | 63 | 41 | 0.543475 | 164 | 52 | 69 |
| cross-02 | 75 | Uniform | 76 | 76 | 0.495486 | 257 | 52 | 119 |
| cross-02 | 75 | SBX | 73 | 74 | 0.485838 | 314 | 55 | 119 |
| cross-02 | 100 | Uniform | 113 | 117 | 0.533450 | 413 | 54 | 171 |
| cross-02 | 100 | SBX | 127 | 131 | 0.511962 | 552 | 55 | 173 |
| cross-02 | 125 | Uniform | 148 | 173 | 0.531829 | 622 | 58 | 230 |
| cross-02 | 125 | SBX | 170 | 192 | 0.531114 | 796 | 59 | 253 |
| cross-02 | 150 | Uniform | 193 | 243 | 0.541112 | 905 | 61 | 314 |
| cross-02 | 150 | SBX | 209 | 259 | 0.549680 | 1031 | 63 | 339 |
| cross-03 | 0 | Uniform | 22 | 0 | 0.482555 | 0 | 0 | 0 |
| cross-03 | 0 | SBX | 22 | 0 | 0.482555 | 0 | 0 | 0 |
| cross-03 | 25 | Uniform | 38 | 16 | 0.513408 | 54 | 36 | 22 |
| cross-03 | 25 | SBX | 37 | 15 | 0.511595 | 51 | 36 | 19 |
| cross-03 | 50 | Uniform | 51 | 29 | 0.561668 | 107 | 46 | 40 |
| cross-03 | 50 | SBX | 56 | 34 | 0.555485 | 126 | 50 | 42 |
| cross-03 | 75 | Uniform | 50 | 50 | 0.510294 | 187 | 49 | 62 |
| cross-03 | 75 | SBX | 63 | 63 | 0.496178 | 222 | 56 | 75 |
| cross-03 | 100 | Uniform | 78 | 78 | 0.547465 | 308 | 51 | 113 |
| cross-03 | 100 | SBX | 95 | 95 | 0.544547 | 350 | 63 | 132 |
| cross-03 | 125 | Uniform | 102 | 121 | 0.519710 | 480 | 53 | 179 |
| cross-03 | 125 | SBX | 126 | 147 | 0.527066 | 540 | 63 | 196 |
| cross-03 | 150 | Uniform | 142 | 175 | 0.532330 | 676 | 54 | 230 |
| cross-03 | 150 | SBX | 181 | 225 | 0.520684 | 816 | 64 | 306 |

</details>

## Earlier 32-trait pilot

**Bounded SBX produced slightly higher mean living fitness in all three worlds at year 150.** The largest difference came from `cross-03`, which also accounted for the entire net population gain. All six populations survived. These three paired runs support further testing, not a conclusion that SBX is generally superior.

| Year 150 metric | Uniform | SBX (η = 10) | SBX − uniform |
|---|---:|---:|---:|
| Mean living fitness | 0.535053 | 0.544124 | +0.009071 |
| Mean G6 diversity (gene points) | 12.2260 | 13.0940 | +0.8680 |
| Living humans | 504 | 528 | +24 |
| Cumulative births | 617 | 654 | +37 |
| Newly expressed trait instances | 208 | 258 | +50 |
| Newly expressed instances per birth | 0.3371 | 0.3945 | +0.0574 |

Fitness and G6 diversity weight each world equally. Counts are totals; the trait rate divides total new instances by total births. G6 is the last generation with at least 30 members in every run. Fitness includes age and current condition, so it measures the living population at the checkpoint, not inherited ability alone.

### Paired differences at year 150 (SBX − uniform)

| Seed | Fitness | G6 diversity | Living | Births | Newly expressed per birth |
|---|---:|---:|---:|---:|---:|
| kinfield | +0.001402 | −0.0599 | −1 | +4 | +0.0461 |
| cross-02 | +0.004522 | +0.7769 | −18 | −22 | +0.0005 |
| cross-03 | +0.021288 | +1.8870 | +43 | +55 | +0.1872 |

SBX increased G6 diversity in two worlds, but not in `kinfield`. In `cross-02`, fitness rose while births fell by 22. This was the earlier 32-trait pilot; bounded SBX is now the gameplay default.

### Headless simulation

Run on 2026-12-16 with Godot 4.7.2 .NET (Debug, working tree based on `66c225f`). The [runner](../tests/crossover.gd) generated fresh 128 × 128 worlds with 22 founders each, default environmental settings and no player intervention. Each world advanced 162,000 steps at 1/30 second per step (36 seconds per simulated year). All nine uniform checkpoint rows through year 50 matched the original run exactly. No existing save was loaded or modified.

Under uniform crossover, the [inheritance routine](../agents/humans/HumanGenetics.cs) independently copies each of 12 scores from either parent with equal probability. Each score has a 1/12 chance of a signed 1–10 point mutation. Scores are clipped to 0–100 and [balanced](../agents/humans/HumanAttributes.cs) to total 600. The [fitter pair](../agents/humans/HumanFamilies.cs) wins a non-tied tournament 60% of the time. The following historical tables use the 32-trait catalog.

The SBX arm applies bounded simulated binary crossover to all 12 genes before mutation. A fair coin chooses the lower or upper side via the same parental choice as uniform. For unequal scores, the operator samples the chosen side with distribution index 10, accounting for the distance to 0 or 100, then rounds to the nearest integer (ties to even). Equal scores pass through unchanged. SBX uses a separate seeded random stream, so matching birth seeds retain the same mutation draws and repair shuffle. Later matings can differ as the simulations diverge.

The [benchmark](../tests/crossover.gd) uses SBX by default and can opt a world into uniform crossover. Its parent mask identifies the sampled side, not exact gene ancestry. No lineage shares are compared. Year-zero rows, including G1 diversity, matched across operators for each seed.

### Uniform checkpoints

| Seed | Year | Living | Births | Mean living fitness | Child trait instances | Distinct child traits | Newly expressed |
|---|---:|---:|---:|---:|---:|---:|---:|
| kinfield | 0 | 22 | 0 | 0.481864 | 0 | 0 | 0 |
| kinfield | 25 | 37 | 15 | 0.514406 | 30 | 17 | 5 |
| kinfield | 50 | 57 | 35 | 0.548337 | 87 | 21 | 18 |
| kinfield | 75 | 70 | 70 | 0.483135 | 170 | 23 | 25 |
| kinfield | 100 | 110 | 110 | 0.532287 | 249 | 25 | 40 |
| kinfield | 125 | 151 | 173 | 0.525733 | 379 | 25 | 68 |
| kinfield | 150 | 203 | 245 | 0.542694 | 524 | 27 | 93 |
| cross-02 | 0 | 22 | 0 | 0.482475 | 0 | 0 | 0 |
| cross-02 | 25 | 40 | 18 | 0.509999 | 42 | 19 | 11 |
| cross-02 | 50 | 58 | 36 | 0.549059 | 88 | 21 | 21 |
| cross-02 | 75 | 70 | 71 | 0.477877 | 162 | 25 | 30 |
| cross-02 | 100 | 108 | 109 | 0.533269 | 266 | 25 | 51 |
| cross-02 | 125 | 158 | 177 | 0.525458 | 435 | 27 | 75 |
| cross-02 | 150 | 202 | 244 | 0.542929 | 589 | 28 | 90 |
| cross-03 | 0 | 22 | 0 | 0.482555 | 0 | 0 | 0 |
| cross-03 | 25 | 29 | 7 | 0.558904 | 12 | 7 | 1 |
| cross-03 | 50 | 43 | 21 | 0.582599 | 42 | 15 | 2 |
| cross-03 | 75 | 38 | 37 | 0.517982 | 59 | 16 | 3 |
| cross-03 | 100 | 55 | 55 | 0.554789 | 87 | 17 | 4 |
| cross-03 | 125 | 67 | 86 | 0.510076 | 128 | 19 | 13 |
| cross-03 | 150 | 99 | 128 | 0.519537 | 194 | 21 | 25 |

Fitness averages living humans of all ages, including founders. Births and child traits are cumulative and exclude founders. Each child contributes one instance per expressed trait; distinct traits count each name once per world. “Newly expressed” counts child–trait pairs where neither parent expressed the trait, not children or mutations. Crossover, mutation and budget repair can all affect threshold crossings.

### Uniform diversity at year 50

Each cell shows **cohort size / diversity**. [Diversity](../world/entities/WorldHumans.cs) is the average of the 12 within-generation population standard deviations, in gene points, using final balanced scores for all cohort members. G1 contains only founders.

| Seed | G1 | G2 | G3 |
|---|---:|---:|---:|
| kinfield | 22 / 13.6300 | 24 / 14.0104 | 11 / 12.7408 |
| cross-02 | 22 / 14.4401 | 23 / 14.0612 | 13 / 12.8515 |
| cross-03 | 22 / 14.6967 | 20 / 12.8496 | 1 / 0.0000 |

At year 50, the highest-fitness world, `cross-03`, also had the fewest births. Age contributes to fitness, so a world with fewer young children can score higher without better inheritance. Its single G3 member gives zero spread by definition, not evidence of convergence.

### Uniform diversity at year 150

Cohort size / diversity, including those who died before year 150. A dash means the generation was not reached.

| Generation | kinfield | cross-02 | cross-03 |
|---|---:|---:|---:|
| G1 | 22 / 13.6300 | 22 / 14.4401 | 22 / 14.6967 |
| G2 | 24 / 14.0104 | 23 / 14.0612 | 20 / 12.8496 |
| G3 | 35 / 13.9157 | 40 / 14.4974 | 15 / 11.3983 |
| G4 | 50 / 12.8698 | 52 / 14.1935 | 18 / 9.8766 |
| G5 | 60 / 13.0326 | 69 / 13.7847 | 22 / 11.1851 |
| G6 | 60 / 12.6526 | 54 / 13.2719 | 30 / 10.7536 |
| G7 | 16 / 12.5212 | 6 / 10.1811 | 18 / 10.2951 |
| G8 | — | — | 5 / 6.5376 |

Only `cross-03` reached G8, with just five members. For a more balanced comparison, G6 had 30–60 members in every world. Its diversity ranged from 10.7536 to 13.2719, below the founder value in all three worlds.

### SBX checkpoints

| Seed | Year | Living | Births | Mean living fitness | Child trait instances | Distinct child traits | Newly expressed |
|---|---:|---:|---:|---:|---:|---:|---:|
| kinfield | 0 | 22 | 0 | 0.481864 | 0 | 0 | 0 |
| kinfield | 25 | 40 | 18 | 0.505467 | 36 | 19 | 7 |
| kinfield | 50 | 61 | 39 | 0.547292 | 78 | 21 | 14 |
| kinfield | 75 | 83 | 83 | 0.479053 | 158 | 23 | 32 |
| kinfield | 100 | 114 | 115 | 0.544948 | 214 | 27 | 47 |
| kinfield | 125 | 151 | 174 | 0.535310 | 310 | 28 | 68 |
| kinfield | 150 | 202 | 249 | 0.544096 | 445 | 28 | 106 |
| cross-02 | 0 | 22 | 0 | 0.482475 | 0 | 0 | 0 |
| cross-02 | 25 | 40 | 18 | 0.506996 | 35 | 20 | 8 |
| cross-02 | 50 | 57 | 35 | 0.547973 | 73 | 20 | 12 |
| cross-02 | 75 | 67 | 67 | 0.482043 | 128 | 23 | 18 |
| cross-02 | 100 | 104 | 104 | 0.530913 | 206 | 23 | 32 |
| cross-02 | 125 | 147 | 166 | 0.522443 | 339 | 25 | 51 |
| cross-02 | 150 | 184 | 222 | 0.547451 | 471 | 27 | 82 |
| cross-03 | 0 | 22 | 0 | 0.482555 | 0 | 0 | 0 |
| cross-03 | 25 | 33 | 11 | 0.535098 | 18 | 10 | 1 |
| cross-03 | 50 | 53 | 31 | 0.553642 | 68 | 21 | 10 |
| cross-03 | 75 | 58 | 57 | 0.501099 | 119 | 22 | 17 |
| cross-03 | 100 | 90 | 90 | 0.537616 | 177 | 23 | 28 |
| cross-03 | 125 | 110 | 131 | 0.529879 | 256 | 25 | 47 |
| cross-03 | 150 | 142 | 183 | 0.540825 | 364 | 26 | 70 |

### SBX diversity at year 150

Cohort size / diversity, using the same definition as uniform. No SBX world reached G8.

| Generation | kinfield | cross-02 | cross-03 |
|---|---:|---:|---:|
| G1 | 22 / 13.6300 | 22 / 14.4401 | 22 / 14.6967 |
| G2 | 24 / 13.7119 | 23 / 13.8966 | 26 / 12.9991 |
| G3 | 42 / 12.9434 | 35 / 13.5064 | 31 / 12.8639 |
| G4 | 53 / 12.8627 | 40 / 13.3799 | 29 / 12.5043 |
| G5 | 72 / 11.9408 | 49 / 14.4311 | 47 / 12.3058 |
| G6 | 52 / 12.5927 | 58 / 14.0488 | 38 / 12.6406 |
| G7 | 6 / 9.1707 | 17 / 14.3375 | 12 / 11.0972 |

## Reproduce the comparison

These commands use the catalog in the current checkout (now 64 traits). Run from the project root using the .NET build of Godot:

```powershell
dotnet build
godot_console --headless --log-file .godot/uniform-check.log --script res://tests/genetics.gd
godot_console --headless --log-file .godot/uniform-world.log --script res://tests/crossover.gd -- --uniform
godot_console --headless --log-file .godot/sbx-world.log --script res://tests/crossover.gd -- --sbx
```

The runner defaults to all three seeds and reports every 25 years through year 250. For one seed, use `-- --uniform cross-02` for uniform or `-- --sbx cross-02` for SBX.

The historical uniform [genetics checks](../tests/GeneticsChecks.cs) passed. The current stress test runs SBX instead and recorded 3,163 clipped scores; the following numbers describe the original uniform run. Across 100,000 synthetic children (1.2 million gene draws), 50.032% of draws were paternal and 8.318% attempted mutation. Of attempted mutations, 50.07% were positive. The test deliberately uses opposite 0/100 parents every tenth case; its 5,112 clipped scores are not a world clipping rate.

The SBX checks covered all integer parent pairs at five draw values, boundary behavior, extrapolation, replay, mutation steps and the repaired budget. With 1,000 matched synthetic parent pairs, 996 final chromosomes differed between operators. Snapshot and continuation checks also passed.
