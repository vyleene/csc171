const assert = require('node:assert/strict');
const total = values => values.reduce((a,b) => a + b, 0);
const round = n => n == null ? '' : +n.toFixed(4);

// Pedigree weights measure ancestry representation. No simulated genes are read.
function representation(humans, founders, time, contributions = null) {
    const ancestry = new Map(), weights = founders.map(() => 0);
    let living = 0;
    for (const p of humans) {
        if (p.Time > time) continue;
        if (p.Origin === 'Founder') {
            ancestry.set(p.Id, founders.map(q => Number(p.Id === q.Id)));
            continue;
        }
        assert.equal(p.Origin, 'Birth');
        const mother = ancestry.get(p.Mother), father = ancestry.get(p.Father);
        const shares = mother.map((v, i) => (v + father[i]) / 2);
        ancestry.set(p.Id, shares);
        if (p.End != null && p.End <= time) continue;
        living++;
        shares.forEach((v, i) => weights[i] += v);
    }
    assert.equal(total(weights), living);
    if (contributions) weights.forEach((v, i) => contributions.set(founders[i].Id, living ? v / living : 0));
    const effective = living ? living ** 2 / total(weights.map(v => v ** 2)) : 0;
    return {living, lines: weights.filter(Boolean).length, effective: round(effective)};
}

// Upper bound if every settlement could meet. Reconstruct strict ancestry from the
// profile ledger independently of the in-world pairing and migration code.
function opportunities(humans, time) {
    const pedigree = new Map(), adults = [];
    for (const p of humans) {
        if (p.Time > time) continue;
        const parents = p.Origin === 'Birth' ? [p.Mother,p.Father] : [];
        const close = new Set([...parents,...parents.flatMap(id => pedigree.get(id).parents)]);
        const all = new Set([...parents,...parents.flatMap(id => [...pedigree.get(id).all])]);
        pedigree.set(p.Id,{parents,close,all});
        const age = time - p.Time + (p.Origin === 'Founder' ? 756 : 0);
        if ((p.End == null || p.End > time) && age >= 756 && age < 2160) adults.push(p);
    }
    let eligible = 0, pairs = 0;
    for (const mother of adults.filter(p => p.Sex === 'female')) {
        const a = pedigree.get(mother.Id);
        for (const father of adults.filter(p => p.Sex === 'male')) {
            const b = pedigree.get(father.Id);
            pairs++;
            if (!a.all.has(father.Id) && !b.all.has(mother.Id)
                && ![...a.close].some(id => b.close.has(id))) eligible++;
        }
    }
    return {adults:adults.length,pairs,eligible};
}

module.exports = {representation, opportunities};
