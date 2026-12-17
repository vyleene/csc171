# Trait thresholds and diversity under SBX

The [selection pressure experiment](./selection.md) holds the current thresholds fixed and compares six fitter-pair win probabilities over 250 years.

**Keep the current thresholds for now.** At year 250 they retained the most founder diversity on average (93.33% at G9) and produced the most births in every seed. Relaxing the thresholds more than doubled the average number of traits per person, but the chance of two people having different trait sets rose by only 0.63 percentage points. Strict thresholds reduced that chance from 99.36% to 83.96%.

## Year 250 results

All nine populations survived. Living counts and cumulative births are totals across three worlds. Other columns are unweighted means of the three world-level values.

| Thresholds | Living | Births | Fitness | Traits/person | Traits present / 64 | Distinct sets | Different pairs | G9 diversity | G9 retention |
|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| Relaxed | 975 | 1742 | 0.558653 | 7.988 | 64.0 | 322.3 | 99.994% | 12.7299 | 89.38% |
| Current | 1142 | 2053 | 0.556161 | 3.421 | 63.0 | 306.0 | 99.361% | 13.3007 | 93.33% |
| Strict | 1086 | 1875 | 0.549894 | 1.437 | 53.7 | 156.7 | 83.958% | 12.8849 | 90.50% |

- **Relaxed:** All 64 traits were present among living agents in every world. Mean fitness was 0.00249 above current, but the relaxed worlds had 167 fewer living agents, 140 of that difference in `kinfield`. Fitness includes age, so a smaller share of young agents can raise the average.
- **Current:** G9 diversity exceeded relaxed in all three seeds. Against strict, current won only in `cross-02`, where strict retained just 79.39%. That seed explains why current had the higher three-world average.
- **Strict:** Mean fitness and trait-set diversity fell in all three seeds relative to current. This did not consistently reduce genetic diversity: similar trait sets can conceal different underlying gene scores.

The same founder chromosomes produced 8.15, 3.45 and 1.35 traits per person under relaxed, current and strict rules respectively. Thresholds change trait expression immediately; they can affect later gene distributions through behavior, survival and reproduction. This three-seed pilot does not establish an optimal threshold or a universal retention target.

## Paired results

| Seed | Thresholds | Living | Births | Fitness | Traits/person | Traits present | Distinct sets | Different pairs | G9 size / diversity | Retention |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|---:|
| kinfield | Relaxed | 288 | 538 | 0.565794 | 8.264 | 64 | 284 | 99.990% | 75 / 12.8170 | 94.04% |
| kinfield | Current | 428 | 792 | 0.558368 | 3.229 | 63 | 325 | 98.793% | 129 / 12.9284 | 94.85% |
| kinfield | Strict | 388 | 680 | 0.555318 | 1.534 | 57 | 181 | 89.440% | 112 / 13.3142 | 97.68% |
| cross-02 | Relaxed | 357 | 638 | 0.556241 | 7.779 | 64 | 356 | 99.998% | 104 / 12.0638 | 83.54% |
| cross-02 | Current | 370 | 669 | 0.556620 | 3.605 | 64 | 307 | 99.604% | 97 / 13.3257 | 92.28% |
| cross-02 | Strict | 342 | 607 | 0.545852 | 0.883 | 52 | 102 | 68.035% | 100 / 11.4640 | 79.39% |
| cross-03 | Relaxed | 330 | 566 | 0.553923 | 7.921 | 64 | 327 | 99.994% | 102 / 13.3088 | 90.56% |
| cross-03 | Current | 344 | 592 | 0.553495 | 3.427 | 62 | 286 | 99.685% | 100 / 13.6482 | 92.87% |
| cross-03 | Strict | 356 | 588 | 0.548512 | 1.893 | 52 | 187 | 94.399% | 113 / 13.8763 | 94.42% |

## What was measured

- **Genetic diversity** is the mean of the 12 within-generation population standard deviations in gene points, including deceased agents. Retention is 100 × generation diversity / founder diversity, calculated within each world before averaging. G9 is the latest generation with at least 30 members in every world (75–129). Both shifted `kinfield` runs had only 23 G10 members. The [crossover comparison](./crossover.md) used G10 because all its cohorts met that cutoff; the current G10 result here is unchanged.
- **Trait prevalence** is the fraction of living agents expressing a trait. Traits/person is the sum of the 64 carrier counts divided by the living population. Traits present counts traits with at least one living carrier, not all traits ever observed.
- **Trait combinations** are exact sets of expressed traits, including the empty set. Distinct sets depends on population size. Different pairs is the probability that two different living agents sampled without replacement have different sets: `1 − Σ nᵢ(nᵢ−1) / (N(N−1))`, where each nᵢ counts one set and N is the living population. This measures whether sets differ, not how many traits differ.
- **Fitness** averages the [simulation score](../agents/humans/HumanGenetics.cs) of living agents. Survival means at least one living human at year 250; it is not individual life expectancy.

### Mean cohort diversity at year 250

| Generation | Relaxed | Current | Strict |
|---|---:|---:|---:|
| G1 | 14.2556 | 14.2556 | 14.2556 |
| G2 | 14.0809 | 14.2569 | 14.2588 |
| G3 | 13.7654 | 13.2154 | 13.6553 |
| G4 | 13.6066 | 13.4705 | 13.7213 |
| G5 | 13.1853 | 13.8587 | 13.7749 |
| G6 | 13.1633 | 13.8583 | 13.4643 |
| G7 | 12.9338 | 13.5632 | 13.5589 |
| G8 | 12.8457 | 13.4651 | 13.1652 |
| G9 | 12.7299 | 13.3007 | 12.8849 |
| G10 | 12.3372 | 13.0644 | 12.9319 |

<details>
<summary>Year 250 prevalence of all 64 traits (mean percentage of living agents per world)</summary>

| Trait | Relaxed | Current | Strict |
|---|---:|---:|---:|
| Brawny | 8.31% | 1.52% | 0.46% |
| Delicate | 10.02% | 10.85% | 3.36% |
| Nimble | 7.78% | 9.91% | 1.84% |
| Clumsy | 18.79% | 3.48% | 1.58% |
| Energetic | 10.99% | 7.24% | 1.88% |
| Lethargic | 6.00% | 3.55% | 1.24% |
| Robust | 15.43% | 4.64% | 0.46% |
| Fragile | 12.00% | 5.33% | 0.98% |
| Fast Healer | 12.80% | 3.16% | 4.33% |
| Slow Healer | 12.08% | 4.95% | 1.36% |
| Light Eater | 8.90% | 4.58% | 5.33% |
| Gluttonous | 12.50% | 3.92% | 0.29% |
| Cold Adapted | 16.13% | 6.07% | 1.30% |
| Heat Adapted | 11.71% | 6.10% | 1.10% |
| Long-Lived | 21.11% | 6.34% | 2.39% |
| Short-Lived | 3.47% | 0.81% | 0.27% |
| Ingenious | 7.44% | 3.06% | 1.72% |
| Simple-Minded | 13.98% | 5.32% | 4.14% |
| Observant | 14.79% | 12.11% | 2.31% |
| Oblivious | 17.49% | 4.04% | 2.40% |
| Retentive | 15.33% | 8.78% | 2.15% |
| Forgetful | 7.32% | 1.46% | 0.00% |
| Inquisitive | 7.76% | 2.75% | 1.66% |
| Uncurious | 18.01% | 5.54% | 2.59% |
| Strategic | 11.69% | 8.21% | 2.99% |
| Impulsive | 8.04% | 4.82% | 2.53% |
| Focused | 8.60% | 2.52% | 3.93% |
| Distractible | 12.07% | 4.66% | 1.51% |
| Adaptable | 12.66% | 6.03% | 0.46% |
| Rigid | 24.47% | 6.88% | 4.86% |
| Creative | 7.67% | 3.81% | 2.98% |
| Conventional | 22.57% | 7.58% | 3.03% |
| Fearless | 9.00% | 5.65% | 4.85% |
| Fearful | 13.59% | 4.81% | 1.52% |
| Diligent | 8.55% | 2.20% | 2.59% |
| Lazy | 13.33% | 5.48% | 1.26% |
| Patient | 7.16% | 1.98% | 3.19% |
| Impatient | 13.98% | 10.70% | 0.75% |
| Ambitious | 5.23% | 4.84% | 5.43% |
| Content | 19.50% | 7.94% | 0.66% |
| Optimistic | 11.21% | 8.99% | 4.31% |
| Pessimistic | 11.50% | 2.46% | 2.03% |
| Calm | 10.91% | 12.87% | 4.30% |
| Anxious | 21.61% | 5.98% | 3.36% |
| Persistent | 9.45% | 1.57% | 3.63% |
| Easily Discouraged | 17.02% | 9.84% | 0.65% |
| Adventurous | 2.99% | 3.15% | 1.42% |
| Homebody | 16.80% | 7.33% | 1.41% |
| Extroverted | 11.68% | 1.87% | 2.68% |
| Introverted | 12.55% | 9.14% | 2.12% |
| Generous | 12.22% | 2.71% | 1.33% |
| Greedy | 12.97% | 8.42% | 1.86% |
| Compassionate | 10.93% | 3.72% | 1.84% |
| Indifferent | 17.54% | 5.05% | 2.88% |
| Cooperative | 10.55% | 2.46% | 3.01% |
| Independent | 10.84% | 6.99% | 1.76% |
| Charismatic | 15.12% | 2.80% | 1.60% |
| Awkward | 11.90% | 5.05% | 1.69% |
| Loyal | 17.13% | 6.32% | 3.98% |
| Fickle | 13.00% | 4.19% | 1.05% |
| Protective | 9.48% | 4.35% | 2.70% |
| Self-Preserving | 17.90% | 5.06% | 2.46% |
| Nurturing | 8.78% | 2.08% | 2.96% |
| Neglectful | 16.47% | 6.05% | 0.97% |

</details>

<details>
<summary>Population and trait measurements every 25 years</summary>

| Year | Thresholds | Living | Births | Fitness | Traits/person | Traits present | Distinct sets | Different pairs |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| 0 | Relaxed | 66 | 0 | 0.482298 | 8.152 | 60.0 | 22.0 | 100.000% |
| 0 | Current | 66 | 0 | 0.482298 | 3.455 | 45.3 | 21.7 | 99.856% |
| 0 | Strict | 66 | 0 | 0.482298 | 1.348 | 24.3 | 14.7 | 86.580% |
| 25 | Relaxed | 118 | 52 | 0.504160 | 8.237 | 62.3 | 39.0 | 99.953% |
| 25 | Current | 116 | 50 | 0.516665 | 3.343 | 53.3 | 36.3 | 99.538% |
| 25 | Strict | 96 | 30 | 0.535681 | 1.415 | 28.0 | 20.0 | 86.269% |
| 50 | Relaxed | 170 | 104 | 0.549180 | 8.137 | 63.0 | 56.3 | 99.978% |
| 50 | Current | 192 | 127 | 0.544303 | 3.526 | 58.3 | 59.0 | 99.504% |
| 50 | Strict | 166 | 100 | 0.547870 | 1.362 | 35.7 | 32.3 | 86.422% |
| 75 | Relaxed | 214 | 212 | 0.485059 | 8.173 | 62.3 | 71.0 | 99.988% |
| 75 | Current | 250 | 250 | 0.490996 | 3.562 | 58.0 | 71.3 | 98.760% |
| 75 | Strict | 193 | 192 | 0.491399 | 1.320 | 35.0 | 36.0 | 87.647% |
| 100 | Relaxed | 324 | 329 | 0.530053 | 8.017 | 63.3 | 106.3 | 99.967% |
| 100 | Current | 386 | 394 | 0.531937 | 3.658 | 60.3 | 110.3 | 99.105% |
| 100 | Strict | 322 | 325 | 0.525217 | 1.423 | 40.7 | 55.3 | 87.676% |
| 125 | Relaxed | 448 | 508 | 0.532522 | 7.968 | 63.3 | 147.0 | 99.974% |
| 125 | Current | 515 | 587 | 0.533977 | 3.667 | 61.3 | 147.7 | 99.241% |
| 125 | Strict | 450 | 510 | 0.526480 | 1.421 | 45.0 | 73.3 | 88.968% |
| 150 | Relaxed | 570 | 696 | 0.548004 | 7.859 | 63.7 | 188.0 | 99.988% |
| 150 | Current | 643 | 817 | 0.538237 | 3.576 | 63.3 | 179.7 | 99.154% |
| 150 | Strict | 575 | 708 | 0.539113 | 1.392 | 45.3 | 92.3 | 88.014% |
| 175 | Relaxed | 680 | 922 | 0.550730 | 7.959 | 64.0 | 223.7 | 99.989% |
| 175 | Current | 786 | 1087 | 0.544803 | 3.502 | 63.0 | 218.7 | 99.325% |
| 175 | Strict | 692 | 946 | 0.541508 | 1.422 | 48.3 | 109.3 | 87.853% |
| 200 | Relaxed | 776 | 1159 | 0.557620 | 8.048 | 64.0 | 256.7 | 99.994% |
| 200 | Current | 922 | 1392 | 0.546677 | 3.443 | 62.7 | 253.3 | 99.244% |
| 200 | Strict | 814 | 1211 | 0.546819 | 1.384 | 50.0 | 124.0 | 86.353% |
| 225 | Relaxed | 871 | 1446 | 0.550300 | 7.996 | 64.0 | 288.0 | 99.994% |
| 225 | Current | 1037 | 1721 | 0.547188 | 3.424 | 62.3 | 279.0 | 99.235% |
| 225 | Strict | 929 | 1516 | 0.546949 | 1.390 | 51.7 | 136.7 | 83.932% |
| 250 | Relaxed | 975 | 1742 | 0.558653 | 7.988 | 64.0 | 322.3 | 99.994% |
| 250 | Current | 1142 | 2053 | 0.556161 | 3.421 | 63.0 | 306.0 | 99.361% |
| 250 | Strict | 1086 | 1875 | 0.549894 | 1.437 | 53.7 | 156.7 | 83.958% |

</details>

## Protocol and reproduction

On 2026-12-17, the [headless runner](../tests/diversity.gd) used Godot 4.7.2 .NET Debug, three matched seeds, 128 × 128 worlds, 22 founders, default environmental settings and 270,000 fixed steps per world (30 Hz, 36 seconds/year). All arms used bounded SBX (η = 10), a 60% fitter-pair win probability, mutation probability 1/12 per gene, signed steps of 1–10, and 600-point repair.

The [measurement fixture](../tests/DiversityChecks.cs) shifts each [catalog requirement](../agents/humans/HumanTraits.cs) before generating founders and restores the catalog afterward. Relaxed moves five points toward 50 without crossing it; strict moves five away; current is unchanged. For example, Long-Lived requires Vitality/Endurance minima of 64/50, 69/53 and 74/58 respectively. No gameplay defaults or saves were changed.

Founder scores matched exactly within each seed. All 33 current-threshold checkpoints matched the prior SBX logs for population, births, fitness and cohort sizes and diversity at the logged precision. All 99 checkpoints passed roster and trait-count consistency checks.

Run from the project root in PowerShell. Each process writes founder scores and one JSON metrics record per checkpoint to its log.

```powershell
dotnet build
foreach ($shift in '-5', '0', '5') {
    foreach ($seedName in 'kinfield', 'cross-02', 'cross-03') {
        godot_console --headless --log-file ".godot/diversity-$shift-$seedName.log" --script res://tests/diversity.gd -- $shift $seedName
    }
}
```
