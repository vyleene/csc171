// node measure.cjs <directory with both sets of exports> [output directory]
const fs = require('node:fs'), path = require('node:path');
const assert = require('node:assert/strict'), crypto = require('node:crypto');
const {representation, opportunities} = require('../population-non-ga-v4-meetings/pedigree.cjs');
const [root, output] = process.argv.slice(2);
const reference = fs.readFileSync(path.join(__dirname, '../population-non-ga-v4-meetings/summary.csv'), 'utf8')
    .trim().split(/\r?\n/).map(row => row.split(',')).filter(row => row[0] === 'meetings' && row[1] === '12');
assert.equal(reference.length, 10);
const runs = [], founders = [], constraints = [], later = [];
const checks = ['AdultPairs','Housing','VillageCooldown','Needs','ParentCooldown','Ancestry',
    'Bond','Proximity','Dependents','Home','FeasiblePairs'];
const sum = (rows, key) => rows.reduce((v, row) => v + row[key], 0);
const distinct = array => new Set(array).size;

for (const control of reference) {
    const seed = control[2];
    let profiles, wildlife;
    for (const stage of ['meetings', 'groups']) {
        const base = path.join(root, stage + '12-' + seed);
        if (!output && !fs.existsSync(base + '.json')) continue;
        const d = JSON.parse(fs.readFileSync(base + '.json'));
        assert.deepEqual([d.SimulationVersion,d.Seed,d.Width,d.Height,d.Seconds,d.Hz,d.Founders],
            ['non-ga-v4-' + stage,seed,256,256,7200,60,12]);
        const csv = fs.readFileSync(base + '.csv');
        const sha256 = crypto.createHash('sha256').update(csv).digest('hex');
        assert.equal(sha256,d.LifecycleSha256);
        const starts = csv.toString().split(/\r?\n/).filter(s => s.includes(',arrival,Founder,0,'));
        const animals = starts.filter(s => !s.includes(',"Human",'));
        const positions = new Map(starts.filter(s => s.includes(',"Human",')).map(line => {
            const row = line.split(',');
            return [+row[0], {x:+row[5], y:+row[6]}];
        }));
        const original = d.Humans.filter(p => p.Origin === 'Founder');
        const ids = original.map(p => [p.Id,p.Sex,p.Time,p.Attributes,p.Mask,p.InitialSkills]);
        assert.equal(original.length,12);
        assert.equal(positions.size,12);
        if (stage === 'meetings') {
            assert.equal(sha256,control.at(-1));
            profiles = ids;
            wildlife = animals;
        } else {
            assert.deepEqual(ids,profiles);
            assert.deepEqual(animals,wildlife);
            assert.equal(d.VerifiedReplay,true);
        }
        const kids = d.Humans.filter(p => p.Origin === 'Birth');
        const c = d.FamilyChecks, litters = c.filter(x => x.LitterSize > 0);
        assert.equal(sum(litters,'LitterSize'),kids.length);
        assert.ok(litters.every(x => x.FeasiblePairs >= 1 && x.Members + x.LitterSize <= x.Beds));
        // At a successful litter the first stage below two identifies where
        // the last alternative disappeared, in the simulation's check order.
        const losses = Object.fromEntries(checks.map(k => [k,0]));
        for (const row of litters) {
            for (let i = 1; i < checks.length; i++)
                assert.ok(row[checks[i-1]] >= row[checks[i]]);
            const limit = checks.find(k => row[k] < 2);
            if (limit) losses[limit]++;
        }
        const multi = litters.filter(x => x.FeasiblePairs >= 2).length;
        assert.equal(Object.values(losses).reduce((a,b) => a+b,0) + multi, litters.length);
        constraints.push({stage,seed,litters:litters.length,...losses,multi});
        const shares = new Map();
        const mid = representation(d.Humans,original,3600,shares);
        const half = opportunities(d.Humans,3600), end = opportunities(d.Humans,7200);
        assert.ok(end.eligible >= d.CompatiblePairsAtEnd);
        const tag = {stage,seed};
        let parents1400 = 0;
        for (const [i,p] of original.entries()) {
            const children = kids.filter(k => k.Mother === p.Id || k.Father === p.Id);
            const early = children.filter(k => k.Time < 1400);
            if (early.length) parents1400++;
            founders.push({...tag,id:p.Id,sex:p.Sex,group:stage === 'groups' ? 1 + Math.floor(i/4) : 1,
                ...positions.get(p.Id),firstChild:children.length ? +children[0].Time.toFixed(4) : '',
                children1400:early.length,children:children.length,share3600:+shares.get(p.Id).toFixed(6)});
        }
        const earlyLitters = litters.filter(x => x.Time < 1400);
        const recent = c.filter(x => x.Time >= 7200 - 756);
        const site = x => [x.VillageX,x.VillageY].join('/');
        const events = kind => d.FamilyEvents.filter(e => e.Kind === kind);
        const moves = events('Move');
        // A founder group is credited only for an event between two of its own members.
        const groups = new Map(original.map((p,i) => [p.Id,Math.floor(i/4)]));
        function groupsWithPair(pairs) {
            if (stage !== 'groups') return '';
            return distinct(pairs.filter(([a,b]) => groups.has(a) && groups.get(a) === groups.get(b))
                .map(([a]) => groups.get(a)));
        }
        const groupsSettled1400 = groupsWithPair(events('Settlement').filter(e => e.Time < 1400)
            .map(e => [e.First,e.Second]));
        const groupsParenting1400 = groupsWithPair(earlyLitters.map(x => [x.Mother,x.Father]));
        const secondHalf = c.filter(row => row.Time >= 3600);
        const blocked = Object.fromEntries(checks.map(k => [k,0]));
        let passed = 0;
        for (const row of secondHalf) {
            const limit = checks.find(k => row[k] === 0);
            if (limit) blocked[limit]++;
            else passed++;
        }
        assert.equal(passed,secondHalf.filter(x => x.LitterSize > 0).length);
        later.push({...tag,checks:secondHalf.length,...blocked,passed,
            visits:events('Visit').filter(e => e.Time >= 3600).length,
            noArrival:d.Visits.filter(v => v.Start >= 3600 && v.Arrival == null).length,
            moves:moves.filter(e => e.Time >= 3600).length,births:sum(secondHalf,'LitterSize'),
            lastBirth:kids.length ? +kids.at(-1).Time.toFixed(4) : ''});
        runs.push({...tag,founders:12,size:256,seconds:7200,parents1400,groupsSettled1400,groupsParenting1400,
            birthSites1400:distinct(earlyLitters.map(site)),births1400:sum(earlyLitters,'LitterSize'),
            moves1400:moves.filter(e => e.Time < 1400).length,lines3600:mid.lines,effective3600:mid.effective,
            adults3600:half.adults,opposite3600:half.pairs,possible3600:half.eligible,
            visits:events('Visit').length,moves:moves.length,uniquePairs:events('Feasible').length,
            births:kids.length,litters:litters.length,multi,
            overflow:0,depth:Math.max(...d.Humans.map(p => p.Depth)),alive:d.Humans.filter(p => p.End == null).length,
            lines7200:representation(d.Humans,original,7200).lines,possible7200:end.eligible,
            recentBirths:sum(recent,'LitterSize'),ready:sum(c.filter(x => x.Time === c.at(-1).Time),'FeasiblePairs'),
            compatible:d.CompatiblePairsAtEnd,viable:+(d.CompatiblePairsAtEnd > 0 && recent.some(x => x.FeasiblePairs > 0)),
            replay:d.VerifiedReplay,sha256});
    }
}

for (const stage of ['meetings','groups']) {
    const rows = runs.filter(x => x.stage === stage);
    if (!rows.length) continue;
    const totals = Object.fromEntries(Object.keys(rows[0]).slice(5,-2).filter(k => rows[0][k] !== '').map(k => [k,+sum(rows,k).toFixed(4)]));
    const limits = constraints.filter(x => x.stage === stage);
    console.log(stage,'single-pair litters by first limiting check',
        Object.fromEntries(checks.map(k => [k,sum(limits,k)])));
    totals.depth = Math.max(...rows.map(x => x.depth));
    console.log(stage,rows.length,'worlds',rows.filter(x => x.alive).length,'with survivors',
        rows.filter(x => x.possible3600).length,'with potential pairs at midpoint',totals);
}
if (output) {
    assert.equal(runs.length,20);
    for (const [name,rows] of [['summary',runs],['founders',founders],['constraints',constraints],['second-half',later]]) {
        const lines = [Object.keys(rows[0]), ...rows.map(r => Object.values(r))];
        fs.writeFileSync(path.join(output,name+'.csv'),lines.map(a => a.join(',')).join('\n')+'\n');
    }
}
