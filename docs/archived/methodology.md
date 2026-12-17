<h2 align="center">II. &nbsp; METHODOLOGY</h2>

*A. Research Design*

&emsp;We propose a paired simulation study to examine how inherited attributes influence reproductive success in Kinfield, an agent-based civilization simulation. The genetic algorithm operates on overlapping generations. At each birth opportunity, eligible pairs compete within a village, and offspring join the existing population. Parents and offspring can therefore coexist without a population-wide replacement step.

&emsp;The study tests whether increased travel costs near mountains favor founders with higher Endurance. We distinguish the fitness score used to select parents from reproductive success, measured as the number of children born to each founder during the observation period.

*B. Chromosome Representation and Initialization*

&emsp;Each agent has a chromosome $\mathbf{x}$ containing 12 integer scores. The physical attributes are Strength, Endurance, Agility, and Vitality. The mental attributes are Intelligence, Perception, Memory, and Curiosity. The personality attributes are Courage, Sociability, Empathy, and Discipline. All three groups share a single budget $B$:

$$
x_i\in\{0,\ldots,100\},\qquad \sum_{i=1}^{12}x_i=B.
\tag{1}
$$

&emsp;The model uses 50 as the neutral reference for attribute effects. For example, the base stamina multiplier of an adult with Endurance $e$ is $1+0.10(e-50)/50$. To preserve this reference as the mean score of every chromosome, we set the budget to the number of genes multiplied by the midpoint of their range:

$$
B=12\left(\frac{0+100}{2}\right)=600.
\tag{2}
$$

&emsp;This constraint permits specialization without increasing the total score. For example, raising Endurance from 50 to 80 requires a combined reduction of 30 points across the remaining genes. A budget of 480 or 720 would instead impose a mean of 40 or 60, shifting scores relative to the fixed trait thresholds. The choice of 600 follows from the neutral reference and does not imply that this budget maximizes fitness.

&emsp;For each founder gene $i$, the simulation draws 12 independent values $u_{ij}$ uniformly from $[0,1)$. It computes a provisional score $z_i$ as

$$
z_i=50+15\left(\sum_{j=1}^{12}u_{ij}-6\right).
\tag{3}
$$

&emsp;The sum has mean 6 and variance 1. Thus, before rounding and clipping, each score has mean 50 and standard deviation 15. The simulation rounds each score to the nearest integer, clips it to $[0,100]$, and applies Algorithm 1. The shuffled order distributes corrections across genes without systematically favoring earlier chromosome positions.

**Algorithm 1. Chromosome Budget Repair**

~~~text
Balance(y):
    r ← 600 − sum(y)
    d ← sign(r)
    order ← seeded permutation of 1,…,12
    while r ≠ 0:
        for i in order:
            if 0 ≤ y[i] + d ≤ 100:
                y[i] ← y[i] + d
                r ← r − d
            if r = 0: break
    return y
~~~

*C. Trait Expression*

&emsp;The model evaluates 64 traits from the balanced chromosome: 16 each in the physical, mental, personality, and social categories. Let $R_k$ denote the set of inclusive threshold tests for trait $k$. The indicator $\mathbf{1}\{r(\mathbf{x})\}$ equals one when test $r$ holds and zero otherwise. Trait expression is defined by

$$
T_k(\mathbf{x})=\prod_{r\in R_k}\mathbf{1}\{r(\mathbf{x})\}.
\tag{4}
$$

&emsp;For example, Brawny requires Strength of at least 65 and Endurance of at least 55. A child can meet both requirements by combining scores from two parents who each meet only a subset. A newly expressed trait therefore does not, by itself, establish that a mutation occurred.

&emsp;Attributes affect performance both continuously and through discrete thresholds. With Perception of at least 56, increasing Agility from 63 to 64 raises base movement speed and activates Nimble, which increases movement speed by 12% and fine work speed by 10%. Age modifies effective capabilities but does not alter the chromosome or its expressed traits.

*D. Fitness Evaluation and Parent Selection*

&emsp;Let $V$ denote cumulative net action value and $t$ the number of simulated years observed since an agent entered the world. Completed production and services contribute positive value, whereas consumption reduces it. The model estimates annual contribution $r$ and efficiency $E$ as

$$
r=\frac{V}{1+t},\qquad E=\frac{1}{2}+\frac{r}{2(4+|r|)}.
\tag{5}
$$

&emsp;The additional year in the denominator limits the influence of early actions. An agent with zero net contribution receives an efficiency score of 0.5. Let $h$, $q$, and $f$ denote normalized health, hunger, and fatigue, respectively, and let $a$ denote age in years. Current condition $C$, survival to date $L$, and individual fitness $F$ are

$$
\begin{aligned}
C&=\sqrt[3]{h(1-q)(1-f)},\\
L&=\min(a/90,1),\\
F&=0.4L+0.4E+0.2C.
\end{aligned}
\tag{6}
$$

&emsp;The 90-year reference in (6) compares survival at the same chronological age, not the fraction of a person's life completed. Natural lifespan in years is $65 + 0.35\,\mathrm{Vitality} + 0.15\,\mathrm{Endurance}$, with five years added for Long-Lived or subtracted for Short-Lived. Elderhood begins at two-thirds of that lifespan.

&emsp;The fitness of a pair with individual scores $F_1$ and $F_2$ is $P=\sqrt{F_1F_2}$. The geometric mean favors more balanced scores at a fixed arithmetic mean. Neither the individual nor the pair score awards points directly for possessing a particular trait.

&emsp;Eligible pairs must consist of bonded adults within four tiles of each other and satisfy kinship, health, dependent-care, cooldown, housing, and birth-site requirements. Algorithm 2 applies a probabilistic binary tournament to this set. The 60/40 split favors the fitter contestant while retaining a chance for the other pair to reproduce.

**Algorithm 2. Village Parent Selection**

~~~text
SelectPair(S):
    if size(S) = 0: return no pair
    if size(S) = 1: return sole pair
    A, B ← sample two from S uniformly
           without replacement
    if P(A) > P(B): p ← 0.60
    else if P(A) < P(B): p ← 0.40
    else: p ← 0.50
    if Uniform(0, 1) < p: return A
    return B
~~~

&emsp;For $m\geq2$ eligible pairs, the uniquely highest-ranked pair enters the tournament with probability $2/m$. Its probability of winning the selection event is therefore $1.2/m$. With four eligible pairs, this probability is 30%, compared with 25% under uniform selection.

*E. Crossover and Mutation*

&emsp;Each gene uses bounded simulated binary crossover (SBX) with distribution index $\eta=10$. Independently choose one parent's value $a$ as the anchor with probability $1/2$ and let $b$ denote the other value. Equal scores yield $c_i=a$. Otherwise let $d=|a-b|$, $r=a$ if $a<b$ and $r=100-a$ otherwise. For a separate uniform draw $u\in[0,1)$, set $v=u[2-(1+2r/d)^{-11}]$. The bounded spread and pre-mutation score are

$$
\beta=\begin{cases}v^{1/11}&v\le1\\(2-v)^{-1/11}&v>1,\end{cases}
\qquad c_i=\operatorname{round}\left(\frac{a+b+(a-b)\beta}{2}\right).
\tag{7}
$$

&emsp;Round to the nearest integer (ties to even) and clamp to $[0,100]$. The anchor identifies the sampled side, not an exact parental copy. This score may lie outside the parental interval. Neither per-gene sampling nor rounding guarantees a total of 600; Algorithm 1 restores that constraint after mutation.

&emsp;Each gene independently undergoes mutation with probability $1/12$. The mutation has a uniformly sampled integer magnitude from 1 to 10 and an equally likely positive or negative sign. The number $K$ of mutation attempts per child satisfies

$$
K\sim\mathrm{Binomial}(12,1/12),\qquad \mathbb{E}[K]=1.
\tag{8}
$$

&emsp;This rate gives one attempt on average, but the probability of no attempts is $(11/12)^{12}\approx0.352$. Algorithm 3 records the anchor, crossover score and mutation step before clipping and repair, since a final score alone cannot identify which operation changed it.

**Algorithm 3. Offspring Generation**

~~~text
Inherit(A, B):
    for i from 1 to 12:
        s[i] ← uniform choice of A or B
        c[i] ← boundedSBX(s[i].gene[i], otherParent(s[i]).gene[i], η=10)
        d[i] ← 0
        if Uniform(0, 1) < 1/12:
            sign ← uniformChoice(−1, +1)
            d[i] ← sign × UniformInt(1,10)
        y[i] ← clip(c[i] + d[i], 0, 100)
    x ← Balance(y)
    T ← evaluate all trait rules on x
    g ← 1 + max(A.generation, B.generation)
    return x, T, g, s, c, d
~~~

*F. Experimental Procedure*

&emsp;The proposed experiment comprises 30 matched seed pairs (mountain-01 through mountain-30), yielding 60 runs. Each run begins with 22 founders on a $128\times128$ map and lasts 20 simulated years, equivalent to 21,600 steps at 30 steps per simulated second and 36 seconds per year. For each seed, the simulation regenerates the world and verifies matching founder positions and family records before the first simulation step.

&emsp;The control disables all optional environmental pressures. The treatment enables only the mountain travel penalty. Both conditions retain the same terrain, blocked peaks, age effects, trait trade-offs, and reproduction rules. On walkable tiles sharing an edge with a mountain peak, the treatment multiplies travel fatigue by

$$
M=1.35-\frac{S_{\mathrm{eff}}+A_{\mathrm{eff}}+E_{\mathrm{eff}}}{1200},
\tag{9}
$$

where the three terms denote effective Strength, Agility, and Endurance, respectively. The treatment changes the cost of movement rather than the fitness formula.

&emsp;Before analysis, we will verify gene bounds, chromosome totals, trait thresholds, inheritance records, tournament frequencies, yearly sampling, and snapshot restoration. We will flag failed runs and mismatched initial states as protocol errors. Runs with no births or no foothill exposure will remain in the study.

*G. Outcome Measures and Statistical Analysis*

&emsp;The primary outcome is the number of direct children per founder, including founders who die or have no children. We classify founders by initial Endurance using the neutral reference of 50, not a trait threshold. For seed $s$ and condition $a$, let $\bar{Y}_{s,a,+}$ and $\bar{Y}_{s,a,-}$ denote mean offspring counts for founders with Endurance at least 50 and below 50, respectively. We define the group gap $G$, paired difference $D$, and mean effect over $N$ complete pairs as

$$
\begin{aligned}
G_{s,a}&=\bar{Y}_{s,a,+}-\bar{Y}_{s,a,-},\\
D_s&=G_{s,\mathrm{treatment}}-G_{s,\mathrm{control}},\\
\widehat{\Delta}&=\frac{1}{N}\sum_{s=1}^{N}D_s.
\end{aligned}
\tag{10}
$$

&emsp;The null hypothesis is that the mean paired difference is zero. A positive effect indicates a relative reproductive advantage for the higher-Endurance group under mountain pressure. Because agents share resources and mating opportunities, the unit of replication is the world seed. We will estimate a 95% percentile bootstrap interval by resampling whole seed pairs with replacement 10,000 times using analysis seed 171. Empty groups yield undefined contrasts; we will report their number separately.

&emsp;Secondary measures include founder time on foothills, fatigue per tile, rest time, survival, net contribution, and mean Endurance in the first offspring generation (G2). We will compare G2 means only for seeds with births in both conditions and report cohort sizes and birth counts separately. Within-generation diversity is the mean of the 12 gene-wise population standard deviations, including deceased members. In contrast, yearly trait prevalence is the proportion of living agents expressing a trait at the sampling time.

&emsp;The shared budget and the joint contribution of three attributes to travel costs prevent attribution of the treatment effect to Endurance alone. Moreover, agents reach adulthood at 21 years. The 20-year experiment can measure founder reproduction and inheritance in G2, but it cannot establish whether a shift persists across successive reproductive generations.

---

<details>
<summary>Reproducibility notes (outside the manuscript)</summary>

From the project root, use a Godot .NET installation and a Debug build. Record the source revision and any local changes, Godot and .NET versions, seed list, and raw output. The following PowerShell commands run the checks and the proposed experiment:

~~~powershell
dotnet build -c Debug
godot --headless --script tests/genetics.gd
godot --headless --script tests/evolution.gd
godot --headless --script tests/snapshot.gd

$seeds = 1..30 | ForEach-Object { 'mountain-{0:D2}' -f $_ }
godot --headless --script tests/adaptation.gd -- --pressure=Mountain @seeds |
    Tee-Object -FilePath mountain-study.log
~~~

1. Verify the [genetic checks](../tests/GeneticsChecks.cs), [simulation integration](../tests/genetics.gd), [yearly sampling](../tests/evolution.gd), and [snapshot restoration](../tests/snapshot.gd) before interpreting outcomes. Check score bounds, the exact budget, trait thresholds, inheritance records, and tournament frequencies separately from the research hypothesis.
2. For each seed, the [experiment runner](../tests/adaptation.gd) generates the control and then regenerates the world for treatment. It compares founder positions and family records before advancing either simulation. Treat a mismatch or failed run as a protocol error, not a zero outcome.
3. Preserve both arms' [founder observations](../tests/AdaptationChecks.cs) and generation summaries. Confirm that each seed has both conditions and matching starting group sizes. Retain worlds with no births or no foothill exposure and report their counts.

Model sources: [chromosome](../agents/humans/HumanAttributes.cs), [trait rules](../agents/humans/HumanTraits.cs), [fitness and inheritance](../agents/humans/HumanGenetics.cs), [parent selection](../agents/humans/HumanFamilies.cs), [travel costs](../agents/humans/HumanAgent.cs), and [yearly prevalence](../world/entities/WorldHumans.Evolution.cs). The bootstrap interval requires post-processing; the experiment runner does not calculate it.

</details>
