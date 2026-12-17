# Selection pressure under bounded SBX

**Keep the 60% fitter-pair win probability for now.** In 18 runs of 250 years each, 60% produced the most births, 80% retained the most genetic diversity, and 90% had the highest endpoint fitness. No setting beat 60% on fitness across all three seeds. Increasing pressure did not consistently reduce diversity, but always picking the fitter contestant reduced G10 diversity in every seed compared with 60%.

## Three-contestant geometric sweep at year 250

**For three contestants, p = 0.60 gave the highest mean living fitness.** It was the only setting where three contestants beat two on mean fitness at the same p. But compared with two at 60%, it produced 254 fewer births, 143 fewer living agents and 3.03 percentage points less G9 diversity retention. Keep two at 60% as the baseline; there is no clear reason to switch on three seeds alone.

| p | Fitness | G9 diversity | G9 retention | Living | Births | Founders / 22 | Top 10% share |
|---|---:|---:|---:|---:|---:|---:|---:|
| 50% | 0.550642 | 12.4619 | 87.45% | 1051 | 1871 | 19.67 | 18.26% |
| 60% | 0.562424 | 12.8780 | 90.30% | 999 | 1799 | 20.00 | 18.00% |
| 70% | 0.549479 | 12.7354 | 89.31% | 937 | 1691 | 19.00 | 18.55% |
| 80% | 0.551708 | 12.2820 | 86.12% | 981 | 1730 | 19.33 | 17.14% |
| 90% | 0.548868 | 13.0153 | 91.18% | 911 | 1705 | 18.33 | 17.29% |
| 100% | 0.554578 | 12.4599 | 87.30% | 1061 | 1948 | 19.00 | 17.57% |

- **90%** retained the most G9 diversity but had the lowest mean fitness and smallest total living population. The population ranged from 193 to 411 across seeds.
- **100%** produced the most births and living agents among three-contestant settings. It did not lead on fitness or diversity.
- **70%** had the narrowest range of G9 retention (88.37–90.84%), but fewer births than any other three-contestant setting.

### Three minus two contestants at the same p

Each difference compares the same three seeds. Fitness and retention are mean paired differences; living and births are differences in totals. Wins count seeds where three contestants scored higher (out of three). Retention differences are percentage points.

| p | Δ fitness | Fitness wins | Δ G9 retention | Retention wins | Δ living | Δ births |
|---|---:|---:|---:|---:|---:|---:|
| 50% | -0.002796 | 2 | +2.52 | 2 | 148 | 158 |
| 60% | +0.006263 | 2 | -3.03 | 1 | -143 | -254 |
| 70% | -0.007721 | 1 | -1.63 | 1 | -157 | -248 |
| 80% | -0.001178 | 1 | -5.69 | 1 | -125 | -225 |
| 90% | -0.010333 | 0 | +0.22 | 1 | -249 | -307 |
| 100% | -0.000902 | 1 | +2.22 | 3 | -23 | 70 |

G9 was the latest generation with at least 30 members in all 36 worlds (minimum 65). Some G10 cohorts had as few as 18 members. Both sides of this comparison were calculated from G9, not the G10 figures in the narrower studies below.

### How often three pairs competed

The rank probabilities are p, (1 − p)p and (1 − p)². At p = 0.50 the three-way split is **50/25/25, not uniform**. With two eligible pairs, the split is p versus 1 − p. A sole pair wins automatically. Changing p therefore affects both two- and three-way contests. Three pairs competed in 2,800 of 8,403 selections (33.3%). No three-way ties occurred.

| p | Target best / second / third (%) | Sole pair | Two pairs | Three pairs | Observed three-way split |
|---|---|---:|---:|---:|---|
| 50% | 50 / 25 / 25 | 644 | 314 | 483 | 53.0% / 23.0% / 24.0% |
| 60% | 60 / 24 / 16 | 594 | 299 | 513 | 62.4% / 24.8% / 12.9% |
| 70% | 70 / 21 / 9 | 671 | 284 | 353 | 68.6% / 21.5% / 9.9% |
| 80% | 80 / 16 / 4 | 579 | 286 | 524 | 79.0% / 17.0% / 4.0% |
| 90% | 90 / 9 / 1 | 629 | 272 | 410 | 90.2% / 9.3% / 0.5% |
| 100% | 100 / 0 / 0 | 713 | 318 | 517 | 100.0% / 0.0% / 0.0% |

<details>
<summary>Living trait diversity and individual worlds</summary>

| p | Traits/person | Traits present / 64 | Distinct sets | Different pairs |
|---|---:|---:|---:|---:|
| 50% | 3.532 | 60.3 | 276.7 | 99.077% |
| 60% | 3.161 | 61.0 | 259.0 | 98.846% |
| 70% | 3.255 | 61.7 | 245.7 | 98.643% |
| 80% | 3.262 | 61.7 | 257.3 | 98.636% |
| 90% | 3.579 | 61.3 | 253.0 | 99.244% |
| 100% | 3.176 | 63.0 | 273.3 | 98.278% |

| p | Seed | Fitness | Living | Births | G9 size / diversity | Retention | Founders | Top 10% share |
|---|---|---:|---:|---:|---:|---:|---:|---:|
| 50% | kinfield | 0.550811 | 370 | 711 | 111 / 12.3583 | 90.67% | 21 | 17.64% |
| 50% | cross-02 | 0.548857 | 302 | 527 | 89 / 11.5424 | 79.93% | 18 | 19.35% |
| 50% | cross-03 | 0.552257 | 379 | 633 | 127 / 13.4851 | 91.76% | 20 | 17.79% |
| 60% | kinfield | 0.553761 | 331 | 654 | 89 / 12.3635 | 90.71% | 21 | 17.91% |
| 60% | cross-02 | 0.571431 | 295 | 484 | 106 / 11.9417 | 82.70% | 18 | 18.51% |
| 60% | cross-03 | 0.562079 | 373 | 661 | 103 / 14.3289 | 97.50% | 21 | 17.58% |
| 70% | kinfield | 0.556269 | 311 | 624 | 90 / 12.0455 | 88.37% | 21 | 18.93% |
| 70% | cross-02 | 0.552591 | 303 | 502 | 99 / 12.8101 | 88.71% | 18 | 19.07% |
| 70% | cross-03 | 0.539577 | 323 | 565 | 108 / 13.3507 | 90.84% | 18 | 17.66% |
| 80% | kinfield | 0.547492 | 304 | 604 | 97 / 11.8082 | 86.63% | 20 | 17.32% |
| 80% | cross-02 | 0.548106 | 297 | 499 | 99 / 11.3322 | 78.48% | 18 | 17.37% |
| 80% | cross-03 | 0.559525 | 380 | 627 | 103 / 13.7055 | 93.26% | 20 | 16.71% |
| 90% | kinfield | 0.547445 | 307 | 658 | 90 / 11.8369 | 86.84% | 20 | 18.54% |
| 90% | cross-02 | 0.550493 | 193 | 341 | 65 / 12.7774 | 88.49% | 15 | 17.01% |
| 90% | cross-03 | 0.548666 | 411 | 706 | 130 / 14.4317 | 98.20% | 20 | 16.32% |
| 100% | kinfield | 0.557904 | 320 | 635 | 93 / 11.3773 | 83.47% | 20 | 17.64% |
| 100% | cross-02 | 0.557174 | 344 | 623 | 96 / 12.3635 | 85.62% | 17 | 17.51% |
| 100% | cross-03 | 0.548655 | 397 | 690 | 124 / 13.6389 | 92.80% | 20 | 17.55% |

</details>

The sweep added 15 new three-contestant runs to the previous three at 70%. It reused the 18 two-contestant controls. All 36 worlds survived. The 396 checkpoint records passed roster, parent-count and trait-catalog checks; founder chromosomes matched within each seed. All runs used the same 64 traits, SBX (η = 10) and controls described below.

## Follow-up: three contestants at geometric p = 0.70

**Keep the two-contestant rule for now.** At the same 70% top-rank probability, three contestants produced fewer births and fewer living humans in all three seeds. Mean fitness fell in two seeds. Mean G10 retention fell by 2.92 percentage points, but that decline came from `kinfield` alone: the other two seeds retained slightly more or substantially more diversity.

| Year 250 metric | Two contestants | Up to three contestants |
|---|---:|---:|
| Mean living fitness | 0.557200 | 0.549479 |
| G10 diversity | 12.9031 | 12.5159 |
| G10 retention | 90.58% | 87.66% |
| Total living | 1,094 | 937 |
| Total births | 1,939 | 1,691 |
| Mean founders represented | 19.67 | 19.00 |
| Top 10% reproductive share | 18.07% | 18.55% |
| Traits/person | 3.508 | 3.255 |
| Mean traits present / 64 | 62.0 | 61.7 |
| Mean distinct trait sets | 297.7 | 245.7 |
| Different pairs | 99.280% | 98.643% |

Each cell below shows **two → three**. Counts and fitness are for year 250; G10 includes everyone born into that generation.

| Seed | Living | Births | Fitness | G10 size | G10 retention |
|---|---:|---:|---:|---:|---:|
| kinfield | 368 → 311 | 697 → 624 | 0.547057 → 0.556269 | 83 → 60 | 94.94% → 82.08% |
| cross-02 | 341 → 303 | 610 → 502 | 0.560159 → 0.552591 | 86 → 59 | 83.64% → 87.40% |
| cross-03 | 385 → 323 | 632 → 565 | 0.564383 → 0.539577 | 35 → 58 | 93.16% → 93.48% |

The [experimental selector](../agents/humans/HumanFamilies.cs) samples three distinct eligible pairs uniformly without replacement and ranks them by descending pair fitness. Random draw order breaks ties. The best wins with probability p, the second with (1 − p)p, and the third receives the remainder (1 − p)². With two eligible pairs the rule is 70/30; a sole pair wins automatically.

Only 353 of 1,308 selections (27.0%) in the three-contestant arm had three contestants. Another 284 had two (209 fitter wins), and 671 had one. No ties occurred. These are selection counts, not children.

| Rank | Target | Observed in 353 three-way contests | Controlled check (5,000 contests) |
|---|---:|---:|---:|
| Best | 70% | 242 (68.56%) | 3,481 (69.62%) |
| Second | 21% | 76 (21.53%) | 1,079 (21.58%) |
| Third | 9% | 35 (9.92%) | 440 (8.80%) |

All six runs survived. Founder chromosomes matched by seed, and all 33 two-contestant checkpoints reproduced the original 70% logs. The [controlled tests](../tests/GeneticsChecks.cs) also checked equal-fitness draws. The third draw changes the subsequent selection random sequence; the paired seeds control starting conditions, not individual mating events. These are three seed pairs, not evidence of a general disadvantage for larger tournaments.

## Original two-contestant study: year 250

All 18 worlds survived. Each row combines the same three seeds. Living population and births are totals; other outcomes are equally weighted world means. Fitness differences use unrounded within-seed values.

| Fitter wins | Fitness | Δ vs 60% | G10 diversity | Retention | Living | Births | Founders represented / 22 | Top 10% share |
|---|---:|---:|---:|---:|---:|---:|---:|---:|
| 50% | 0.553438 | -0.002724 | 12.4810 | 87.63% | 903 | 1713 | 19.33 | 18.63% |
| 60% | 0.556161 | 0.000000 | 13.0644 | 91.75% | 1142 | 2053 | 19.67 | 18.56% |
| 70% | 0.557200 | 0.001038 | 12.9031 | 90.58% | 1094 | 1939 | 19.67 | 18.07% |
| 80% | 0.552886 | -0.003275 | 13.2195 | 92.83% | 1106 | 1955 | 19.67 | 18.13% |
| 90% | 0.559200 | 0.003039 | 12.9860 | 91.18% | 1160 | 2012 | 19.33 | 18.79% |
| 100% | 0.555479 | -0.000682 | 11.7729 | 82.53% | 1084 | 1878 | 19.67 | 17.77% |

- **60% vs random (50%):** 60% retained 4.12 percentage points more diversity on average and had more births and higher G10 diversity in all three seeds. Fitness was higher in two of three.
- **80% vs 60%:** Retention rose by 1.08 percentage points on average, but living fitness fell by 0.003275. The diversity gain was largest in `cross-02`; retention fell slightly in `cross-03`.
- **90% vs 60%:** Mean fitness rose by 0.003039 (0.55%). The largest improvement was in `cross-03`, while `kinfield` declined. At year 150, 50% led on fitness; at year 250, 90% led. The ranking depends on when it is measured.
- **100% vs 60%:** Retention fell by 9.22 percentage points, with almost no change in mean fitness. The top tenth of parents did not account for a larger share of reproduction, and the same number of founders remained represented in each seed. Neither measure alone explains the loss of gene-score variation.

These are three paired replicates, not 18 independent estimates per setting. The rankings are exploratory. If expanding the study, compare 60%, 80% and 90% on new matched seeds before changing gameplay.

## How often did the probability matter?

Of 8,973 successful pair selections, 4,927 (54.91%) involved two contestants of unequal fitness. The other 4,046 had just one eligible pair. A selection can produce multiple children, so these are not birth counts.

| Setting | Sole pair | Ties | Non-tied contests | Contested share | Fitter wins | Observed win rate | Mean distinct parents |
|---|---:|---:|---:|---:|---:|---:|---:|
| 50% | 595 | 0 | 713 | 54.51% | 358 | 50.21% | 446.0 |
| 60% | 724 | 0 | 871 | 54.61% | 528 | 60.62% | 517.7 |
| 70% | 679 | 0 | 850 | 55.59% | 602 | 70.82% | 491.7 |
| 80% | 707 | 0 | 803 | 53.18% | 649 | 80.82% | 480.7 |
| 90% | 664 | 0 | 895 | 57.41% | 788 | 88.04% | 495.3 |
| 100% | 677 | 0 | 795 | 54.01% | 795 | 100.00% | 460.3 |

The [selection rule](../agents/humans/HumanFamilies.cs) draws two distinct eligible pairs from a village when possible. It compares the geometric means of the partners’ fitness scores. The setting applies only to unequal scores; ties are fair. At 50%, selection is random *among eligible pairs*. At 100%, the better of the two drawn pairs wins, not necessarily the best pair in the village. Eligibility, bonding and housing still constrain reproduction.

## Living trait diversity

| Setting | Traits/person | Traits present / 64 | Distinct trait sets | Different pairs |
|---|---:|---:|---:|---:|
| 50% | 3.261 | 60.3 | 238.3 | 99.182% |
| 60% | 3.421 | 63.0 | 306.0 | 99.361% |
| 70% | 3.508 | 62.0 | 297.7 | 99.280% |
| 80% | 3.607 | 62.7 | 300.7 | 99.360% |
| 90% | 3.756 | 62.3 | 311.7 | 99.242% |
| 100% | 3.078 | 59.7 | 269.7 | 98.269% |

“Different pairs” is the probability that two distinct living agents sampled without replacement have different trait sets, including the empty set. For set counts nᵢ and population N, this is `1 − Σ nᵢ(nᵢ−1) / (N(N−1))`. Distinct set counts also depend on population size. Even at 100%, most agents differed in at least one trait despite lower genetic diversity.

## Paired results by world

| Setting | Seed | Fitness | Δ vs 60% | Living | Births | G10 size / diversity | Retention | Founders | Top 10% share |
|---|---|---:|---:|---:|---:|---:|---:|---:|---:|
| 50% | kinfield | 0.567610 | 0.009242 | 288 | 583 | 57 / 12.3537 | 90.64% | 21 | 19.49% |
| 50% | cross-02 | 0.548136 | -0.008484 | 344 | 601 | 70 / 12.6851 | 87.85% | 17 | 18.70% |
| 50% | cross-03 | 0.544567 | -0.008929 | 271 | 529 | 44 / 12.4043 | 84.40% | 20 | 17.69% |
| 60% | kinfield | 0.558368 | 0.000000 | 428 | 792 | 107 / 13.1172 | 96.24% | 21 | 18.07% |
| 60% | cross-02 | 0.556620 | 0.000000 | 370 | 669 | 78 / 12.9889 | 89.95% | 18 | 18.59% |
| 60% | cross-03 | 0.553495 | 0.000000 | 344 | 592 | 65 / 13.0872 | 89.05% | 20 | 19.00% |
| 70% | kinfield | 0.547057 | -0.011310 | 368 | 697 | 83 / 12.9399 | 94.94% | 21 | 18.94% |
| 70% | cross-02 | 0.560159 | 0.003538 | 341 | 610 | 86 / 12.0774 | 83.64% | 18 | 17.38% |
| 70% | cross-03 | 0.564383 | 0.010887 | 385 | 632 | 35 / 13.6920 | 93.16% | 20 | 17.88% |
| 80% | kinfield | 0.555700 | -0.002668 | 374 | 709 | 65 / 13.1683 | 96.61% | 21 | 18.43% |
| 80% | cross-02 | 0.549233 | -0.007387 | 352 | 607 | 90 / 13.4858 | 93.39% | 18 | 18.63% |
| 80% | cross-03 | 0.553724 | 0.000229 | 380 | 639 | 50 / 13.0045 | 88.49% | 20 | 17.31% |
| 90% | kinfield | 0.553561 | -0.004807 | 439 | 798 | 96 / 13.0134 | 95.48% | 21 | 19.19% |
| 90% | cross-02 | 0.558707 | 0.002087 | 351 | 571 | 62 / 12.6539 | 87.63% | 17 | 18.81% |
| 90% | cross-03 | 0.565334 | 0.011839 | 370 | 643 | 35 / 13.2907 | 90.43% | 20 | 18.38% |
| 100% | kinfield | 0.561479 | 0.003112 | 392 | 714 | 81 / 11.1412 | 81.74% | 21 | 18.26% |
| 100% | cross-02 | 0.554922 | -0.001698 | 336 | 545 | 69 / 11.1921 | 77.51% | 18 | 17.71% |
| 100% | cross-03 | 0.550036 | -0.003459 | 356 | 619 | 34 / 12.9855 | 88.36% | 20 | 17.33% |

<details>
<summary>Checkpoints: mean living fitness / total living population</summary>

| Year | 50% | 60% | 70% | 80% | 90% | 100% |
|---|---:|---:|---:|---:|---:|---:|
| 0 | 0.48230 / 66 | 0.48230 / 66 | 0.48230 / 66 | 0.48230 / 66 | 0.48230 / 66 | 0.48230 / 66 |
| 25 | 0.50822 / 124 | 0.51667 / 116 | 0.51910 / 115 | 0.51793 / 116 | 0.52600 / 110 | 0.52587 / 110 |
| 50 | 0.53690 / 210 | 0.54430 / 192 | 0.54096 / 195 | 0.53955 / 197 | 0.54718 / 183 | 0.55386 / 179 |
| 75 | 0.49925 / 268 | 0.49100 / 250 | 0.49432 / 259 | 0.49773 / 264 | 0.48798 / 247 | 0.49507 / 219 |
| 100 | 0.54516 / 386 | 0.53194 / 386 | 0.53828 / 382 | 0.54561 / 376 | 0.53104 / 366 | 0.53589 / 338 |
| 125 | 0.54713 / 466 | 0.53398 / 515 | 0.54275 / 503 | 0.54268 / 497 | 0.52724 / 490 | 0.52883 / 431 |
| 150 | 0.55555 / 552 | 0.53824 / 643 | 0.54884 / 592 | 0.54897 / 574 | 0.54188 / 599 | 0.53979 / 564 |
| 175 | 0.55159 / 632 | 0.54480 / 786 | 0.53949 / 702 | 0.53126 / 712 | 0.53244 / 751 | 0.53889 / 685 |
| 200 | 0.54364 / 728 | 0.54668 / 922 | 0.54750 / 837 | 0.54546 / 846 | 0.54499 / 902 | 0.54268 / 832 |
| 225 | 0.54340 / 815 | 0.54719 / 1037 | 0.54697 / 970 | 0.55173 / 967 | 0.54738 / 1030 | 0.54898 / 961 |
| 250 | 0.55344 / 903 | 0.55616 / 1142 | 0.55720 / 1094 | 0.55289 / 1106 | 0.55920 / 1160 | 0.55548 / 1084 |

</details>

<details>
<summary>Year 250 prevalence: mean percentage of living agents with each trait</summary>

| Trait | 50% | 60% | 70% | 80% | 90% | 100% |
|---|---:|---:|---:|---:|---:|---:|
| Brawny | 1.28% | 1.52% | 1.48% | 1.33% | 2.97% | 3.29% |
| Delicate | 13.29% | 10.85% | 9.72% | 10.46% | 9.83% | 2.55% |
| Nimble | 5.02% | 9.91% | 2.90% | 4.21% | 8.58% | 2.05% |
| Clumsy | 3.69% | 3.48% | 9.12% | 7.94% | 3.08% | 5.83% |
| Energetic | 3.97% | 7.24% | 3.14% | 4.69% | 8.74% | 6.53% |
| Lethargic | 2.44% | 3.55% | 6.32% | 6.21% | 4.86% | 1.04% |
| Robust | 1.82% | 4.64% | 4.49% | 3.68% | 2.59% | 2.55% |
| Fragile | 3.15% | 5.33% | 2.54% | 5.23% | 7.87% | 5.33% |
| Fast Healer | 6.55% | 3.16% | 6.63% | 8.33% | 2.51% | 2.99% |
| Slow Healer | 3.17% | 4.95% | 1.80% | 2.79% | 7.16% | 4.77% |
| Light Eater | 9.03% | 4.58% | 4.40% | 7.30% | 6.30% | 3.28% |
| Gluttonous | 1.03% | 3.92% | 2.64% | 3.50% | 3.71% | 9.10% |
| Cold Adapted | 3.85% | 6.07% | 3.24% | 7.14% | 9.86% | 9.52% |
| Heat Adapted | 8.09% | 6.10% | 10.14% | 9.18% | 5.28% | 3.84% |
| Long-Lived | 5.42% | 6.34% | 11.75% | 10.12% | 5.03% | 8.38% |
| Short-Lived | 1.38% | 0.81% | 0.37% | 0.82% | 1.39% | 0.38% |
| Ingenious | 0.61% | 3.06% | 3.27% | 5.35% | 8.69% | 9.53% |
| Simple-Minded | 3.38% | 5.32% | 7.21% | 2.66% | 2.07% | 3.78% |
| Observant | 5.39% | 12.11% | 6.92% | 10.37% | 14.23% | 7.33% |
| Oblivious | 3.06% | 4.04% | 5.33% | 5.18% | 3.20% | 5.90% |
| Retentive | 12.25% | 8.78% | 15.82% | 10.80% | 8.91% | 7.02% |
| Forgetful | 1.36% | 1.46% | 0.54% | 1.88% | 1.11% | 0.81% |
| Inquisitive | 2.26% | 2.75% | 4.66% | 4.04% | 5.60% | 5.49% |
| Uncurious | 8.50% | 5.54% | 5.13% | 4.97% | 4.62% | 4.04% |
| Strategic | 14.07% | 8.21% | 13.76% | 8.97% | 14.87% | 10.73% |
| Impulsive | 3.23% | 4.82% | 4.58% | 4.71% | 4.99% | 4.91% |
| Focused | 6.36% | 2.52% | 3.83% | 7.47% | 4.11% | 2.08% |
| Distractible | 2.50% | 4.66% | 4.69% | 3.62% | 6.91% | 12.11% |
| Adaptable | 2.54% | 6.03% | 4.42% | 5.54% | 4.06% | 1.85% |
| Rigid | 14.64% | 6.88% | 10.97% | 9.80% | 8.42% | 11.71% |
| Creative | 1.38% | 3.81% | 3.45% | 5.41% | 7.94% | 6.03% |
| Conventional | 12.54% | 7.58% | 10.37% | 11.75% | 4.39% | 6.67% |
| Fearless | 4.53% | 5.65% | 4.35% | 4.61% | 4.58% | 4.03% |
| Fearful | 6.36% | 4.81% | 7.99% | 8.53% | 5.89% | 2.58% |
| Diligent | 2.12% | 2.20% | 1.59% | 7.51% | 5.17% | 3.62% |
| Lazy | 5.31% | 5.48% | 8.35% | 5.39% | 9.80% | 9.78% |
| Patient | 3.24% | 1.98% | 3.91% | 8.23% | 3.19% | 2.72% |
| Impatient | 7.30% | 10.70% | 3.73% | 5.31% | 13.50% | 9.08% |
| Ambitious | 3.35% | 4.84% | 2.05% | 3.99% | 3.15% | 2.55% |
| Content | 3.26% | 7.94% | 7.33% | 7.64% | 7.80% | 5.67% |
| Optimistic | 8.65% | 8.99% | 8.98% | 6.56% | 5.02% | 4.68% |
| Pessimistic | 3.21% | 2.46% | 2.57% | 3.51% | 5.20% | 1.85% |
| Calm | 12.85% | 12.87% | 6.80% | 6.71% | 8.59% | 5.79% |
| Anxious | 10.78% | 5.98% | 13.72% | 10.74% | 7.41% | 4.44% |
| Persistent | 5.08% | 1.57% | 3.97% | 5.00% | 4.87% | 1.63% |
| Easily Discouraged | 7.27% | 9.84% | 6.93% | 5.12% | 7.55% | 6.69% |
| Adventurous | 1.92% | 3.15% | 2.44% | 3.56% | 4.69% | 3.09% |
| Homebody | 7.67% | 7.33% | 6.88% | 4.74% | 4.64% | 4.08% |
| Extroverted | 0.95% | 1.87% | 4.50% | 3.08% | 3.18% | 4.59% |
| Introverted | 8.16% | 9.14% | 7.47% | 5.74% | 5.76% | 2.53% |
| Generous | 1.94% | 2.71% | 0.90% | 1.99% | 2.14% | 2.40% |
| Greedy | 8.06% | 8.42% | 6.11% | 7.42% | 8.84% | 3.74% |
| Compassionate | 4.96% | 3.72% | 3.86% | 5.00% | 3.91% | 2.91% |
| Indifferent | 5.42% | 5.05% | 4.91% | 7.34% | 6.73% | 5.37% |
| Cooperative | 4.34% | 2.46% | 3.72% | 1.02% | 3.10% | 0.45% |
| Independent | 5.39% | 6.99% | 4.81% | 6.00% | 10.63% | 6.41% |
| Charismatic | 2.47% | 2.80% | 4.35% | 4.21% | 2.10% | 2.49% |
| Awkward | 2.35% | 5.05% | 5.57% | 6.45% | 4.20% | 3.73% |
| Loyal | 5.97% | 6.32% | 5.35% | 3.04% | 5.10% | 3.82% |
| Fickle | 2.05% | 4.19% | 2.83% | 2.40% | 4.67% | 3.15% |
| Protective | 2.36% | 4.35% | 3.68% | 3.22% | 2.34% | 3.16% |
| Self-Preserving | 4.41% | 5.06% | 5.78% | 4.70% | 7.13% | 4.06% |
| Nurturing | 0.44% | 2.08% | 3.41% | 0.89% | 1.33% | 2.36% |
| Neglectful | 6.72% | 6.05% | 6.35% | 5.64% | 9.45% | 12.97% |

</details>

## Measurement and controls

- **Fitness:** mean [individual score](../agents/humans/HumanGenetics.cs) of living agents, including age, productivity and condition. A change in age structure can shift fitness without a change in inherited ability.
- **Genetic diversity:** average population standard deviation across the 12 balanced gene scores of a birth generation, including deceased members. G10 was the latest generation with at least 30 members in every world (minimum 34). Retention is 100 × G10 diversity / G1 diversity within each seed. The [threshold study](./diversity.md) used G9 because some shifted-threshold G10 cohorts were smaller.
- **Founder retention:** number of the 22 founders represented by themselves or a living descendant at year 250. This traces both parents through the pedigree, not SBX anchor bits or surviving copies of particular genes.
- **Reproductive concentration:** rank everyone who had a child by cumulative direct children. Sum the largest 10% of those counts, prorating the last parent for a fractional cutoff, and divide by twice the births. Each birth credits both parents. This describes reproductive skew among parents, not the childlessness rate.
- **Controls:** Godot 4.7.2 .NET Debug, 128 × 128 worlds, 22 founders, 64 unchanged traits, bounded SBX (η = 10), 1/12 mutation probability per gene, signed 1–10 point steps, and 600-point repair. Each run used 270,000 fixed steps at 30 Hz. Only the tournament probability varied within a seed.
- **Checks:** All 198 checkpoints passed population, parent-count and cohort checks. Founder chromosomes matched by seed. All 33 baseline checkpoints at 60% reproduced the earlier current-threshold metrics exactly. Genetics and snapshot continuation checks passed. The debug-only override does not change the gameplay default.

## Reproduce

The [runner](../tests/diversity.gd) takes threshold shift, seed, optional top-rank win percentage (default 60) and optional contestant count (default 2). The [fixture](../tests/DiversityChecks.cs) logs founder chromosomes and JSON metrics every 25 years. Run from the project root:

```powershell
dotnet build
# Matched two- and three-contestant follow-up
foreach ($size in 2, 3) {
    foreach ($seedName in 'kinfield', 'cross-02', 'cross-03') {
        godot_console --headless --log-file ".godot/geometric-$size-$seedName.log" --script res://tests/diversity.gd -- 0 $seedName 70 $size
    }
}
# Full sweeps for both sizes (includes the 70% comparison above)
foreach ($percent in 50, 60, 70, 80, 90, 100) {
    foreach ($seedName in 'kinfield', 'cross-02', 'cross-03') {
        godot_console --headless --log-file ".godot/selection-$percent-$seedName.log" --script res://tests/diversity.gd -- 0 $seedName $percent
        godot_console --headless --log-file ".godot/geo3-$percent-$seedName.log" --script res://tests/diversity.gd -- 0 $seedName $percent 3
    }
}
```
