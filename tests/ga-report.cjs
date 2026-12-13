const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const {createHash} = require('node:crypto');

const read = (dir, file) => fs.readFileSync(path.join(dir, file), 'utf8');
const ratio = (n, d) => d ? n / d : null;
const tunedWeight = f => 1 + 3 / (1 + Math.exp(20 * (1.8 - f)));

// Compare both rules on identical candidate lists. Once a birth changes, the
// next real decision may have entirely different parents available.
function pressure({PairFitness: scores, Draw: draw}, weight) {
    const weights = scores.map(weight);
    const total = weights.reduce((a, b) => a + b);
    const mean = scores.reduce((a, b) => a + b) / scores.length;
    let expectedGain = 0, concentration = 0, selected = -1, cumulative = 0;
    for (const [i, w] of weights.entries()) {
        const p = w / total;
        expectedGain += p * (scores[i] - mean);
        concentration += p * p;
        cumulative += w;
        if (selected < 0 && draw * total < cumulative) selected = i;
    }
    assert.ok(selected >= 0);
    return {expectedGain, effectiveShare: 1 / (scores.length * concentration), selected};
}

function compareWeights(run) {
    return run.Selections.filter(s => s.FeasiblePairs > 1).map(s => {
        const linear = pressure(s, f => f);
        const tuned = pressure(s, tunedWeight);
        assert.equal(linear.selected, s.SelectedIndex);
        const uniform = Math.floor(s.Draw * s.FeasiblePairs);
        return {
            seed: run.Seed, time: s.Time, pairs: s.FeasiblePairs,
            linearGain: linear.expectedGain, tunedGain: tuned.expectedGain,
            linearShare: linear.effectiveShare, tunedShare: tuned.effectiveShare,
            linearDiffersFromUniform: Number(linear.selected !== uniform),
            tunedDiffersFromUniform: Number(tuned.selected !== uniform),
        };
    });
}

function cohorts(run) {
    // Count each founder once per descendant, even when there are several paths.
    const lines = new Map();
    const founders = run.Humans.filter(h => h.Origin === 'Founder');
    for (const h of run.Humans) {
        lines.set(h.Id, h.Origin === 'Founder' ? new Set([h.Id]) :
            new Set([...lines.get(h.Mother), ...lines.get(h.Father)]));
    }
    const rows = [];
    for (const [depth, group] of Map.groupBy(run.Humans, h => h.Depth)) {
        for (const scope of ['all', 'survivors']) {
            const people = scope === 'all' ? group : group.filter(h => h.End == null);
            const count = people.length;
            const row = {seed: run.Seed, mode: run.Genetics, depth, scope, count};
            const representation = founders.map(f => people.filter(h => lines.get(h.Id).has(f.Id)).length);
            row.founderLines = representation.filter(n => n > 0).length;
            representation.forEach((n, i) => row['founder' + (i + 1)] = n);
            for (const key of Object.keys(group[0].Attributes)) {
                const scores = people.map(h => h.Attributes[key]);
                const mean = ratio(scores.reduce((a, b) => a + b, 0), count);
                row[key + 'Mean'] = mean;
                row[key + 'SD'] = count ? Math.sqrt(scores.reduce((s, v) => s + (v - mean) ** 2, 0) / count) : null;
            }
            for (const [trait, mask] of Object.entries(run.TraitMasks))
                row[trait] = ratio(people.filter(h => BigInt(h.Mask) & BigInt(mask)).length, count);
            rows.push(row);
        }
    }
    return rows;
}

function measures(run) {
    const choices = run.Selections.filter(s => s.FeasiblePairs > 1);
    const recent = run.FamilyChecks.some(c => c.FeasiblePairs && c.Time >= run.Seconds - 756);
    return {
        births: run.Humans.filter(h => h.Origin === 'Birth').length,
        alive: run.Humans.filter(h => h.End == null).length,
        deprivation: run.Humans.filter(h => h.Death === 'Deprivation').length,
        viable: Number(recent && run.CompatiblePairsAtEnd > 0),
        depth: Math.max(...run.Humans.map(h => h.Depth)),
        litters: run.Selections.length, multiple: choices.length,
        choiceShare: ratio(choices.length, run.Selections.length),
        hungrySamples: run.HungrySamples, livingSamples: run.LivingSamples,
        hungerShare: ratio(run.HungrySamples, run.LivingSamples),
        fitnessAdvantage: ratio(choices.reduce((sum, s) => sum + s.Fitness - s.MeanFitness, 0), choices.length),
        replaySeconds: run.ReplaySeconds,
    };
}

function write(dir, name, rows) {
    const fields = Object.keys(rows[0]);
    const escape = value => /[",\r\n]/.test(value) ? '"' + String(value).replaceAll('"', '""') + '"' : value;
    fs.writeFileSync(path.join(dir, name), [fields.join(','), ...rows.map(row =>
        fields.map(key => escape(row[key])).join(','))].join('\n') + '\n');
}

function report(dirs) {
    const tuning = dirs.length === 2;
    const modes = tuning ? ['LinearGA', 'GA'] : ['NonGA', 'RandomSelection', 'Inheritance', 'GA'];
    assert.equal(dirs.length, modes.length, 'Supply the four GA experiment directories or LinearGA and GA');
    const configs = dirs.map(dir => JSON.parse(read(dir, 'manifest.json')));
    const [{runs}] = configs;
    for (const [i, {genetics, ...config}] of configs.entries()) {
        assert.equal(genetics, modes[i]);
        assert.deepEqual({...config, genetics: modes[0]}, configs[0], 'Mismatched experiment settings');
    }
    const populations = [], comparisons = [], distributions = [], weights = [];
    for (const [index, spec] of runs.entries()) {
        const key = spec.size + '-' + index;
        let baseline;
        const results = dirs.map((dir, i) => {
            const run = JSON.parse(read(dir, key + '.json'));
            assert.equal(run.Genetics, modes[i]);
            assert.equal(run.Seed, spec.seed);
            assert.equal(run.Seconds, +spec.seconds);
            assert.equal(run.Width, +spec.size);
            assert.equal(run.Height, +spec.size);
            assert.equal(run.Hz, 60);
            assert.equal(run.UseVillageJobs, configs[i].villageJobs);
            assert.equal(run.FamilyPolicy.toLowerCase(), configs[i].families.toLowerCase());
            assert.equal(run.Grouped, configs[i].layout === 'groups');
            assert.equal(run.HousingReserve.toLowerCase(), configs[i].reserve.toLowerCase());
            assert.ok(run.VerifiedReplay && run.ReplaySeconds > 0);
            const ledger = read(dir, key + '.csv');
            assert.equal(createHash('sha256').update(ledger).digest('hex'), run.LifecycleSha256);
            const founders = run.Humans.filter(h => h.Origin === 'Founder').map(({End, Death, ...h}) => h);
            const arrivals = ledger.split(/\r?\n/).filter(l => l.includes(',arrival,Founder,'));
            assert.equal(founders.length, configs[i].founders);
            assert.equal(arrivals.filter(l => l.includes(',"Human",')).length, founders.length);
            const start = [run.AssemblyId, run.Godot, run.DotNet, run.TraitMasks, arrivals, founders, run.PlacementProbe];
            baseline ??= start;
            assert.deepEqual(start, baseline, 'Starting conditions or build differ for ' + spec.seed);
            distributions.push(...cohorts(run));
            if (run.Genetics === 'LinearGA') weights.push(...compareWeights(run));
            if (tuning && run.Genetics === 'GA') {
                for (const s of run.Selections) {
                    const total = s.PairFitness.reduce((sum, f) => sum + tunedWeight(f), 0);
                    assert.ok(Math.abs(tunedWeight(s.Fitness) / total - s.Probability) < 1e-12,
                        'Recorded GA probabilities differ from the tuning curve');
                }
            }
            const values = measures(run);
            populations.push({seed: run.Seed, mode: run.Genetics, ...values});
            return values;
        });
        for (const [a, b] of tuning ? [[0,1]] : [[0,1], [1,2], [2,3], [0,3]]) {
            const change = {seed: spec.seed, control: modes[a], candidate: modes[b]};
            for (const [key, value] of Object.entries(results[b]))
                change[key] = value == null || results[a][key] == null ? null : value - results[a][key];
            comparisons.push(change);
        }
    }
    const out = dirs.at(-1);
    write(out, 'ga-worlds.csv', populations);
    write(out, 'ga-changes.csv', comparisons);
    write(out, 'ga-cohorts.csv', distributions);
    if (weights.length) write(out, 'ga-weights.csv', weights);
    fs.writeFileSync(path.join(out, 'ga-inputs.json'), JSON.stringify(Object.fromEntries(
        modes.map((mode, i) => [mode, path.resolve(dirs[i])])), null, 2) + '\n');
    console.log('GA comparison saved in ' + out);
}

if (require.main === module) report(process.argv.slice(2));
module.exports = {cohorts, measures, pressure, compareWeights};
