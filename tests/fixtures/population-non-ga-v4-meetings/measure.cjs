// Run with Node from the project root. Usage: node measure.cjs <exports> <output>
const fs = require('node:fs'), path = require('node:path');
const assert = require('node:assert/strict'), crypto = require('node:crypto');
const [root, output] = process.argv.slice(2);
const reference = fs.readFileSync(path.join(__dirname, '../population-non-ga-v4/summary.csv'), 'utf8')
    .trim().split(/\r?\n/).map(line => line.split(',')).filter(row => row[3] === 'exchange');
const runs = [], visits = [], profiles = new Map();
const total = values => values.reduce((a,b) => a + b, 0);
const round = n => n == null ? '' : +n.toFixed(4);

const {representation, opportunities} = require('./pedigree.cjs');

for (const stage of ['exchange','meetings']) {
    const cases = stage === 'exchange' ? reference : [
        ...reference, ...reference.filter(row => row[4] === '8').map(row => [row[0],256,7200,stage,12])
    ];
    for (const control of cases) {
        const seed = control[0], founders = +control[4];
        const base = path.join(root, stage + founders + '-' + seed);
        if (!output && !fs.existsSync(base + '.json')) continue;
        const d = JSON.parse(fs.readFileSync(base + '.json'));
        const version = stage === 'exchange' ? 'non-ga-v4' : 'non-ga-v4-meetings';
        assert.deepEqual([d.Seed,d.Founders,d.Width,d.Height,d.Seconds,d.Hz,d.SimulationVersion],
            [seed,founders,256,256,7200,60,version]);
        const sha256 = crypto.createHash('sha256').update(fs.readFileSync(base + '.csv')).digest('hex');
        assert.equal(sha256, d.LifecycleSha256);
        if (stage === 'exchange') assert.equal(sha256, control.at(-1));
        const original = d.Humans.filter(p => p.Origin === 'Founder');
        assert.equal(original.length, founders);
        const key = founders + '-' + seed;
        const ids = original.map(p => [p.Id,p.Sex,p.Attributes,p.Mask]);
        if (stage === 'exchange') profiles.set(key, ids);
        assert.deepEqual(ids.slice(0,8), profiles.get(Math.min(founders,8) + '-' + seed));
        const kids = d.Humans.filter(p => p.Origin === 'Birth');
        const c = d.FamilyChecks, litters = c.filter(x => x.LitterSize);
        assert.equal(total(litters.map(x => x.LitterSize)), kids.length);
        for (const x of litters) assert.ok(x.Members + x.LitterSize <= x.Beds && x.FeasiblePairs > 0);
        const events = kind => d.FamilyEvents.filter(e => e.Kind === kind);
        const trace = d.Visits ?? [], feasible = events('Feasible');
        assert.equal(trace.length, events('Visit').length);
        assert.equal(trace.filter(v => v.Outcome === 'Moved').length, events('Move').length);
        const tag = {stage,founders,seed};
        const seen = new Set();
        for (const v of trace) {
            const pair = e => (e.First === v.Visitor && e.Second === v.Host)
                || (e.Second === v.Visitor && e.First === v.Host);
            const moved = v.Outcome === 'Moved';
            const pairKey = [v.Visitor,v.Host].sort().join('-');
            if (moved) {
                assert.ok(!seen.has(pairKey), 'Repeated move needs separate attribution');
                seen.add(pairKey);
            }
            if (v.Outcome === 'Open') {
                assert.equal(v.End, null);
                assert.ok(v.Start + 46 >= d.Seconds);
            } else assert.ok(v.End != null && v.End >= v.Start);
            if (moved) assert.ok(v.Greetings >= 2 && v.Meeting != null && v.Arrival != null);
            visits.push({...tag,guest:v.Visitor,host:v.Host,start:round(v.Start),arrival:round(v.Arrival),
                meeting:round(v.Meeting),end:round(v.End),initial:v.InitialGreetings,greetings:v.Greetings,
                barrier:v.Barrier,outcome:v.Outcome,newPair:+(moved && feasible.some(e => pair(e) && e.Time >= v.End)),
                laterChildren:moved ? kids.filter(p => p.Time >= v.End && pair({First:p.Mother,Second:p.Father})).length : 0});
        }
        const half = opportunities(d.Humans,3600), end = opportunities(d.Humans,7200);
        assert.ok(end.eligible >= d.CompatiblePairsAtEnd);
        const last = c.at(-1).Time, recent = c.filter(x => x.Time >= 7200-756);
        runs.push({...tag,size:256,seconds:7200,births:kids.length,litters:litters.length,
            multi:litters.filter(x => x.FeasiblePairs >= 2).length,overflow:0,uniquePairs:feasible.length,
            depth:Math.max(...d.Humans.map(p => p.Depth)),invitations:trace.length,
            arrivals:trace.filter(v => v.Arrival != null).length,meetings:trace.filter(v => v.Meeting != null).length,
            moves:events('Move').length,...representation(d.Humans,original,3600),
            adults3600:half.adults,opposite3600:half.pairs,possible3600:half.eligible,
            adults7200:end.adults,opposite7200:end.pairs,possible7200:end.eligible,
            linesAtEnd:representation(d.Humans,original,7200).lines,
            aliveAtEnd:d.Humans.filter(p => p.End == null).length,
            recentBirths:total(recent.map(x => x.LitterSize)),ready:total(c.filter(x => x.Time === last).map(x => x.FeasiblePairs)),
            compatible:d.CompatiblePairsAtEnd,viable:+(d.CompatiblePairsAtEnd > 0 && recent.some(x => x.FeasiblePairs > 0)),
            replay:d.VerifiedReplay,sha256});
    }
}
for (const stage of ['exchange','meetings']) for (const founders of [4,8,12]) {
    const matches = r => r.stage === stage && r.founders === founders;
    const group = runs.filter(matches), v = visits.filter(matches);
    if (!group.length) continue;
    console.log(stage,founders,group.length,'worlds',Math.max(...group.map(x => x.depth)),'max depth',
        Object.fromEntries(Object.keys(group[0]).slice(5,-2).map(k => [k,round(total(group.map(r => r[k])))])),
        total(v.map(x=>x.newPair)),'new pairs',total(v.map(x=>x.laterChildren)),'children',
        Object.entries(Object.groupBy(v,x=>x.barrier)).map(([k,g])=>k+'='+g.length).join(' '));
}
if (output) {
    assert.equal(runs.length,50);
    if (fs.existsSync(path.join(root,'replay'))) {
        for (const filename of fs.readdirSync(path.join(root,'replay')).filter(n => n.endsWith('.json'))) {
            const replay = JSON.parse(fs.readFileSync(path.join(root,'replay',filename)));
            const original = JSON.parse(fs.readFileSync(path.join(root,filename)));
            assert.equal(replay.VerifiedReplay,true);
            for (const k of ['SimulationVersion','Seed','Founders','LifecycleSha256','Humans','Visits','FamilyEvents','FamilyChecks'])
                assert.deepEqual(replay[k],original[k]);
            console.log('Matched replay', filename);
        }
    }
    for (const [name,rows] of [['summary',runs],['visits',visits]]) {
        const lines = [Object.keys(rows[0]), ...rows.map(r => Object.values(r))];
        fs.writeFileSync(path.join(output,name+'.csv'),lines.map(a => a.join(',')).join('\n')+'\n');
    }
}
