// node measure.cjs <exports> [output directory]. Omitting output shows completed runs only.
const fs = require('node:fs'), path = require('node:path'), crypto = require('node:crypto');
const assert = require('node:assert/strict');
const {representation, opportunities} = require('../population-non-ga-v4-meetings/pedigree.cjs');
const [root, output] = process.argv.slice(2);
const ref = fs.readFileSync(path.join(__dirname, '../population-non-ga-v4-groups/summary.csv'),'utf8')
    .trim().split(/\r?\n/).slice(1).map(row => row.split(','));
assert.equal(ref.length,20);
const runs = [], visits = [], places = [], losses = [];
const sum = (rows,k) => rows.reduce((v,row) => v + row[k],0);
const round = n => n == null ? '' : +n.toFixed(4);
const xy = p => p ? p.X+' '+p.Y : '';
const pair = (a,b) => Math.min(a,b)+'/'+Math.max(a,b);
const leisure = p => ['None','Idle','Roam'].includes(p.Task);
const stages = ['AdultPairs','Housing','VillageCooldown','Needs','ParentCooldown','Ancestry',
    'Bond','Proximity','Dependents','Home','FeasiblePairs'];

function locations(tag,d) {
    assert.deepEqual(d.AdultLocations.map(s => s.Second),[1400,3600,7200]);
    for (const {Second,Adults} of d.AdultLocations) {
        let local = 0, apart = 0, unsettled = 0, inRange = 0;
        // A necessary preliminary filter in HumanExchange, before any path search.
        const near = (p,q) => Math.hypot(p.Tile.X-q.Village.X,p.Tile.Y-q.Village.Y) <= 18;
        const ids = new Map(Adults.map(p => [p.Id,p]));
        for (const a of Adults) for (const id of a.Partners) {
            const b = ids.get(id);
            assert.ok(b && id !== a.Id && b.Partners.includes(a.Id));
            if (a.Id > id) continue;
            if (!a.Village || !b.Village) unsettled++;
            else if (xy(a.Village) === xy(b.Village)) local++;
            else {
                apart++;
                if (near(a,b) || near(b,a)) inRange++;
            }
        }
        const possible = local + apart + unsettled;
        const upper = opportunities(d.Humans,Second);
        assert.equal(possible,upper.eligible,tag.seed+' snapshot '+Second);
        if (Second === 7200) assert.equal(local,d.CompatiblePairsAtEnd);
        places.push({...tag,second:Second,adults:Adults.length,possible,local,apart,inRange,unsettled});
    }
}

function travel(tag,d,planned) {
    const events = k => d.FamilyEvents.filter(e => e.Kind === k);
    const feasible = events('Feasible');
    const first = new Map(feasible.map(e => [pair(e.First,e.Second),e.Time]));
    assert.equal(first.size,feasible.length);
    const moves = events('Move');
    assert.equal(d.Visits.length,events('Visit').length);
    const credited = new Set();
    const records = d.Visits.map(v => {
        const [initial] = v.Travel, guest = initial.Guest, host = initial.Host;
        assert.equal(v.Start,initial.Time);
        assert.ok(guest.Steps != null && host.Steps != null);
        if (planned) assert.ok(leisure(guest) && leisure(host));
        const moved = v.Outcome === 'Moved';
        const key = pair(v.Visitor,v.Host);
        const newPair = moved && first.get(key) >= v.End && !credited.has(key);
        if (newPair) credited.add(key);
        if (moved) {
            assert.ok(v.Arrival != null && v.Meeting != null && v.Greetings >= 2);
            assert.ok(moves.some(e => e.First === v.Visitor && e.Second === v.Host && e.Time === v.End));
        }
        // Only count samples before the first observed arrival. Terminal needs
        // can overlap and must not be interpreted as exclusive causes.
        const enRoute = v.Travel.filter(s => v.Arrival == null || s.Time < v.Arrival);
        return {...tag,start:round(v.Start),guest:v.Visitor,host:v.Host,source:xy(v.Source),
            destination:xy(v.Destination),site:xy(v.Site),shelter:+(xy(v.Site) !== xy(v.Destination)),
            guestSteps:guest.Steps,hostSteps:host.Steps,guestStockpile:v.GuestStockpileSteps ?? guest.Steps,
            hostStockpile:v.HostStockpileSteps ?? host.Steps,guestTask:guest.Task,hostTask:host.Task,
            busy:+(!leisure(guest) || !leisure(host)),guestHunger:round(guest.Hunger),hostHunger:round(host.Hunger),
            guestFatigue:round(guest.Fatigue),hostFatigue:round(host.Fatigue),
            hungry:+enRoute.some(s => s.Guest.Hunger >= 0.40),tired:+enRoute.some(s => s.Guest.Fatigue >= 0.46),
            danger:+enRoute.some(s => s.Guest.HasThreat || s.Host.HasThreat),
            arrival:round(v.Arrival),meeting:round(v.Meeting),end:round(v.End),
            initial:v.InitialGreetings,greetings:v.Greetings,barrier:v.Barrier,outcome:v.Outcome,newPair:+newPair};
    });
    visits.push(...records);
    assert.equal(records.filter(x => x.outcome === 'Moved').length,moves.length);
    const misses = records.filter(v => v.arrival === '');
    const afterMove = feasible.filter(e => moves.some(m => m.Time <= e.Time && [e.First,e.Second].includes(m.First)));
    return {invitations:records.length,shelters:sum(records,'shelter'),busy:sum(records,'busy'),
        arrivals:records.length-misses.length,meetings:records.filter(v => v.meeting !== '').length,
        hungryMisses:sum(misses,'hungry'),tiredMisses:sum(misses,'tired'),moves:moves.length,
        newHostPairs:credited.size,newMoverPairs:afterMove.length,uniquePairs:feasible.length};
}

for (const row of ref) {
    const [reference,seed] = row;
    const trial = reference === 'groups' ? 'routes-groups' : 'routes';
    let profiles, startingLedger;
    for (const stage of [reference,trial]) {
        const file = path.join(root,stage+'12-'+seed);
        if (!output && !fs.existsSync(file+'.json')) continue;
        const d = JSON.parse(fs.readFileSync(file+'.json'));
        assert.deepEqual([d.SimulationVersion,d.Seed,d.Width,d.Height,d.Seconds,d.Hz,d.Founders],
            ['non-ga-v4-'+stage,seed,256,256,7200,60,12]);
        const csv = fs.readFileSync(file+'.csv');
        const sha256 = crypto.createHash('sha256').update(csv).digest('hex');
        assert.equal(sha256,d.LifecycleSha256);
        const ledger = csv.toString().split(/\r?\n/).filter(s => s.includes(',arrival,Founder,0,'));
        const original = d.Humans.filter(p => p.Origin === 'Founder');
        assert.equal(original.length,12);
        const ids = original.map(p => [p.Id,p.Time,p.Sex,p.Attributes,p.Mask,p.InitialSkills]);
        if (stage === reference) {
            assert.equal(sha256,row.at(-1));
            profiles = ids;
            startingLedger = ledger;
        } else if (profiles || output) {
            assert.deepEqual(ids,profiles);
            assert.deepEqual(ledger,startingLedger);
        }
        const tag = {stage,seed};
        locations(tag,d);
        const trips = travel(tag,d,stage === trial);
        const c = d.FamilyChecks, litters = c.filter(x => x.LitterSize > 0);
        const kids = d.Humans.filter(p => p.Origin === 'Birth');
        assert.equal(sum(litters,'LitterSize'),kids.length);
        const counts = Object.fromEntries(stages.map(k => [k,0]));
        for (const x of litters) {
            assert.ok(x.Members + x.LitterSize <= x.Beds && x.FeasiblePairs > 0);
            const lost = stages.find(k => x[k] < 2);
            if (lost) counts[lost]++;
        }
        const multi = litters.filter(x => x.FeasiblePairs >= 2).length;
        assert.equal(Object.values(counts).reduce((a,b) => a+b,0)+multi,litters.length);
        losses.push({...tag,litters:litters.length,...counts,multi});
        const recent = c.filter(x => x.Time >= 7200 - 756);
        const mid = representation(d.Humans,original,3600);
        runs.push({...tag,founders:12,size:256,seconds:7200,...trips,
            lines3600:mid.lines,effective3600:mid.effective,births:kids.length,litters:litters.length,multi,overflow:0,
            depth:Math.max(...d.Humans.map(p => p.Depth)),alive:d.Humans.filter(p => p.End == null).length,
            recentBirths:sum(recent,'LitterSize'),ready:sum(c.filter(x => x.Time === c.at(-1).Time),'FeasiblePairs'),
            compatible:d.CompatiblePairsAtEnd,viable:+(d.CompatiblePairsAtEnd > 0 && recent.some(x => x.FeasiblePairs > 0)),
            replay:d.VerifiedReplay,sha256});
    }
}

for (const stage of ['meetings','routes','groups','routes-groups']) {
    const rows = runs.filter(x => x.stage === stage);
    if (!rows.length) continue;
    const totals = Object.fromEntries(Object.keys(rows[0]).slice(5,-2).map(k => [k,round(sum(rows,k))]));
    totals.depth = Math.max(...rows.map(x => x.depth));
    const trips = visits.filter(x => x.stage === stage);
    console.log(stage,rows.length,'worlds',rows.filter(x => x.alive).length,'with survivors',
        'mean guest steps',round(sum(trips,'guestSteps')/trips.length),JSON.stringify(totals));
}
if (output) {
    assert.equal(runs.length,40);
    for (const [name,rows] of [['summary',runs],['visits',visits],['locations',places],['constraints',losses]]) {
        const lines = [Object.keys(rows[0]), ...rows.map(r => Object.values(r))];
        fs.writeFileSync(path.join(output,name+'.csv'),lines.map(a => a.join(',')).join('\n')+'\n');
    }
}
