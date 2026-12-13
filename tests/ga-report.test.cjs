const assert = require('node:assert/strict');
const test = require('node:test');
const {cohorts, measures, pressure, compareWeights} = require('./ga-report.cjs');

test('identical scores keep uniform odds and zero expected gain', () => {
    const result = pressure({PairFitness: [1.75, 1.75], Draw: 0.5}, f => f);
    assert.deepEqual(result, {expectedGain: 0, effectiveShare: 1, selected: 1});
});

test('the same draw distinguishes stronger selection from the original weighting', () => {
    const [row] = compareWeights({Selections: [
        {FeasiblePairs: 1},
        {FeasiblePairs: 2, PairFitness: [1.7, 1.9], Draw: 0.42, SelectedIndex: 0},
    ]});
    assert.equal(row.linearDiffersFromUniform, 0);
    assert.equal(row.tunedDiffersFromUniform, 1);
    assert.ok(row.tunedGain > row.linearGain);
    assert.ok(row.tunedShare < row.linearShare && row.tunedShare > 0.8);
});

const run = {
    Seed: 'test', Genetics: 'GA', Seconds: 7200, CompatiblePairsAtEnd: 0,
    TraitMasks: {Scatterbrain: '0x800000000'}, HungrySamples: 1, LivingSamples: 50,
    Selections: [], FamilyChecks: [], ReplaySeconds: 5,
    Humans: [
        {Id: 101, Origin: 'Founder', Depth: 0, Mask: '0x800000000', Attributes: {Recall: 20}, End: 1},
        {Id: 102, Origin: 'Founder', Depth: 0, Mask: '0x0', Attributes: {Recall: 60}, End: 2},
    ],
};

test('extinct worlds retain full cohorts and undefined survivor statistics', () => {
    const [all, survivors] = cohorts(run);
    assert.equal(all.RecallMean, 40);
    assert.equal(all.RecallSD, 20);
    assert.equal(all.Scatterbrain, 0.5);
    assert.equal(survivors.count, 0);
    assert.equal(survivors.Scatterbrain, null);
    assert.equal(survivors.RecallMean, null);
    const stats = measures(run);
    assert.equal(stats.alive, 0);
    assert.equal(stats.viable, 0);
    assert.equal(stats.choiceShare, null);
    assert.equal(stats.hungerShare, 0.02);
});

test('siblings count as separate descendants of both founders and one litter', () => {
    const children = [103, 104].map(Id => ({Id, Origin: 'Birth', Mother: 101, Father: 102,
        Depth: 1, Attributes: {Recall: 60}, Mask: '0x0', End: Id === 103 ? 6900 : null}));
    const family = {...run, Humans: [...run.Humans, ...children],
        FamilyChecks: [{Time: 6500, FeasiblePairs: 1}], Selections: [{FeasiblePairs: 1}]};
    const [, , all, survivors] = cohorts(family);
    assert.equal(all.founder1, 2);
    assert.equal(all.founder2, 2);
    assert.equal(survivors.founder2, 1);
    const stats = measures(family);
    assert.equal(stats.births, 2);
    assert.equal(stats.litters, 1);
    assert.equal(stats.choiceShare, 0);
    assert.equal(stats.fitnessAdvantage, null);
});

test('fitness differences use only litters with a choice', () => {
    const stats = measures({...run, Selections: [{FeasiblePairs: 1},
        {FeasiblePairs: 2, Fitness: 1.75, MeanFitness: 1.5}]});
    assert.equal(stats.choiceShare, 0.5);
    assert.equal(stats.fitnessAdvantage, 0.25);
});
