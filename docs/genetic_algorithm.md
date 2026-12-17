# Kinfield’s genetic algorithm

Kinfield uses overlapping generations. When a village can support a birth, eligible parent pairs compete for the opportunity to reproduce. Each child receives a new chromosome. The parents and other residents remain in the population.

| Component | Rule |
|---|---|
| Chromosome | 12 integer scores, each from 0 to 100, totaling 600 |
| Individual fitness | 40% longevity, 40% efficiency, 20% current physical condition |
| Pair selection | Two distinct eligible pairs; the fitter pair wins with probability 0.60 |
| Crossover | Bounded simulated binary crossover (SBX), $\eta=2$, applied to every gene |
| Mutation | Independent probability $1/12$ per gene; signed integer step of 1–10 points |
| Repair | Redistribute points to restore the 600-point budget |

The chromosome stores Strength, Endurance, Agility, Vitality, Intelligence, Perception, Memory, Curiosity, Courage, Sociability, Empathy and Discipline, in that order. The 64 traits are evaluated from the final gene scores, not inherited as separate flags.

## 1. Individual fitness

For each candidate, the simulation computes

$$
F = 0.4L + 0.4E + 0.2C.
$$

All three components lie between 0 and 1. Fitness is evaluated when the pair competes; it is not a permanent property of the chromosome.

### Longevity

For chronological age $A$ in simulated years,

$$
L = \min\left(1,\max\left(0,\frac{A}{90}\right)\right).
$$

The 90-year denominator is a shared scoring reference, not a lifespan limit. Two people aged 45 both receive $L=0.5$, even if their maximum ages differ. The separate maximum age in years is

$$
A_{\max}=65+0.35\,\mathrm{Vitality}+0.15\,\mathrm{Endurance}+T,
$$

where $T$ is +5 for Long-Lived, −5 for Short-Lived and 0 otherwise. Elderhood begins at two-thirds of this limit.

### Efficiency

Let $V$ be cumulative net value from successful actions and $Y$ the number of years the simulation has observed the individual. One simulated year is 36 simulation seconds. A founder’s age before entering the world does not count toward $Y$.

$$
P = \frac{V}{1+Y}, \qquad
E = \frac{1}{2}+\frac{1}{2}\frac{P}{4+|P|}.
$$

The extra year in the denominator moderates early results. Zero net value gives $E=0.5$. An annual rate of four points gives $E=0.75$.

| Successful action | Contribution to $V$ |
|---|---:|
| Gather, gather wood or stone, chop, hunt, harvest crops or livestock, collect eggs, milk a cow | +1 per unit produced |
| Build a structure or pasture, treat wounds, tame livestock | +2 |
| Craft an axe, plant a tree, offer food, fight | +1 |
| Till, plant crops, water, weed, feed livestock | +0.5 |
| Stock a pantry | +0.5 per unit delivered |
| Eat | −1 |
| Other actions | 0 |

### Physical condition

Let $H$ be current hit points divided by maximum hit points, $h$ the hunger fraction and $f$ the fatigue fraction. Condition is the geometric mean of health, satiety and remaining energy:

$$
C = \sqrt[3]{H(1-h)(1-f)}.
$$

This is a snapshot, not a historical average. Hunger and fatigue can affect both eligibility and the ranking of eligible pairs.

## 2. Parent selection

A village first checks housing, birth cooldowns and available birth sites. Candidate pairs must be bonded, compatible under the kinship and partnership rules, and within four tiles of each other. Both parents must be adults, free of immediate threats, and ready to reproduce. Each needs health of at least 75%, fatigue below 60%, and hunger below 60% (below 68% in groups of four or fewer).

The fitness of a pair with individual scores $F_1$ and $F_2$ is their geometric mean:

$$
Q = \sqrt{F_1 F_2}.
$$

If no pair qualifies, no birth occurs. A sole eligible pair wins automatically. Otherwise, sample two distinct eligible pairs $A$ and $B$ uniformly without replacement. The binary tournament uses

$$
\Pr(A\text{ wins}) =
\begin{cases}
0.60 & Q_A > Q_B,\\
0.50 & Q_A = Q_B,\\
0.40 & Q_A < Q_B.
\end{cases}
$$

Pair $B$ wins with the complementary probability. Only the ranking matters, not the size of the fitness gap. The 60% probability applies to the fitter of the two sampled pairs, not necessarily the best pair in the village.

## 3. Bounded simulated binary crossover

For each child and each gene, choose one parent’s score as the anchor $a$ with probability $1/2$ and call the other score $b$. The anchor selects which side of the parental midpoint to sample. It does not mean the child copies that parent’s value.

If $a=b$, the crossover score is $c_i=a$. Otherwise, let $d$ be the parental gap and $r$ the distance from the anchor to the outer bound on its side:

$$
d=|a-b|,\qquad
r=\begin{cases}
a & a<b,\\
100-a & a>b.
\end{cases}
$$

With distribution index $\eta=2$, the exponent is $k=\eta+1=3$. Draw $u$ uniformly from $[0,1)$ and compute

$$
v=u\left[2-\left(1+\frac{2r}{d}\right)^{-k}\right],
\qquad
\beta=\begin{cases}
v^{1/k} & v\leq 1,\\
(2-v)^{-1/k} & v>1.
\end{cases}
$$

The rounded, bounded score before mutation is

$$
c_i=\operatorname{clip}_{[0,100]}\left(
\operatorname{round}\left(\frac{a+b+(a-b)\beta}{2}\right)
\right).
$$

Rounding uses the nearest integer, with exact ties going to the even integer. Before rounding, $\beta<1$ places the value between the anchor and the midpoint, $\beta=1$ returns the anchor, and $\beta>1$ extends beyond it. The boundary correction limits that extension.

**Example:** With $a=0$, $b=100$ and $u=0.5$, the spread is $\sqrt[3]{0.5}\approx0.794$. The crossover score is approximately 10.31, which rounds to 10.

## 4. Mutation and budget repair

Each gene independently receives a mutation attempt with probability $p=1/12$. On a hit, draw a magnitude $M_i$ uniformly from the integers 1 through 10 and an independent sign $S_i$ with equal probabilities for −1 and +1.

$$
\Delta_i =
\begin{cases}
S_i M_i & \text{with probability }1/12,\\
0 & \text{with probability }11/12,
\end{cases}
\qquad
y_i=\operatorname{clip}_{[0,100]}(c_i+\Delta_i).
$$

The number of attempts per child is $K\sim\mathrm{Binomial}(12,1/12)$. Its mean is one, but $\Pr(K=0)=(11/12)^{12}\approx35.2\%$. Clipping can reduce or eliminate the effect of an attempt.

After all 12 genes have been processed, compute the remaining budget:

$$
R=600-\sum_{i=1}^{12}y_i.
$$

Shuffle the gene positions once using the seeded random stream. Traverse that order repeatedly, adding one point per eligible gene if $R>0$ or subtracting one if $R<0$. Skip moves outside 0–100, update the remaining budget after every move, and stop as soon as it reaches zero.

The final chromosome $x$ satisfies

$$
x_i\in\{0,\ldots,100\},\qquad \sum_{i=1}^{12}x_i=600.
$$

A gene can change during repair even if it did not mutate. The simulation evaluates trait thresholds only after repair, using the final scores rather than age-adjusted abilities.
