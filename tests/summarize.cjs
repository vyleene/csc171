const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const dir = process.argv[2];
const read = file => fs.readFileSync(path.join(dir, file), 'utf8');
const config = JSON.parse(read('manifest.json'));
const [header, ...reference] = fs.readFileSync(path.join(__dirname, '../docs/simulation-reference-3fc6501.csv'), 'utf8').trim().split(/\r?\n/);
const columns = header.split(',');
const stages = columns.slice(columns.indexOf('AdultPairs'), -1);
const count = (list, predicate) => list.filter(predicate).length;
const unique = list => new Set(list).size;
const rows = [];
const opportunities = [];
const milestones = [];
const intervals = [];
const adults = [];
const jobs = [];
const differences = [];
for (const [index, spec] of [config.runs].flat().entries()) {
    const key = spec.size + '-' + index;
    const run = JSON.parse(read(key + '.json'));
    const ledger = read(key + '.csv').trimEnd().split('\r\n').slice(1);
    const hash = require('node:crypto').createHash('sha256').update(read(key + '.csv')).digest('hex');
    assert.equal(hash, run.LifecycleSha256);
    assert.equal(run.Seed, spec.seed);
    assert.equal(run.Founders, config.founders);
    assert.equal(run.Height, +spec.size);
    assert.equal(run.Width, +spec.size);
    assert.equal(run.Seconds, +spec.seconds);
    assert.equal(run.Hz, 60);
    assert.equal(!!run.UseVillageJobs, !!config.villageJobs);
    assert.equal((run.Genetics ?? 'NonGA').toLowerCase(), (config.genetics ?? 'NonGA').toLowerCase());
    assert.ok(run.VerifiedReplay);
    for (const [job, samples] of Map.groupBy(run.JobSamples ?? [], s => s.Job)) {
        const seconds = task => samples.find(s => s.Task === task)?.Seconds ?? 0;
        const total = samples.reduce((n, s) => n + s.Seconds, 0);
        const primary = seconds(job), hauling = seconds('Hauling'), unclaimed = seconds(null);
        jobs.push({seed:run.Seed, size:run.Width, job, primary,
            cover:total-primary-hauling-unclaimed, hauling, unclaimed});
    }
    const people = run.Humans;
    const founders = people.filter(h => h.Origin === 'Founder').map(h => h.Id);
    assert.equal(founders.length, run.Founders);
    const litters = run.FamilyChecks.filter(c => c.LitterSize);
    const births = people.filter(h => h.Origin === 'Birth');
    let alive = 0, peak = 0;
    for (const line of ledger) {
        if (!line.includes(',"Human",')) continue;
        alive += line.includes(',death,') ? -1 : 1;
        peak = Math.max(peak, alive);
    }
    const recent = count(births, h => h.Time >= run.Seconds - 756);
    const compatible = run.CompatiblePairsAtEnd;
    const parents = births.flatMap(h => [h.Mother,h.Father]);
    if (run.DistinctPairs) {
        assert.equal(run.FamilyPolicy.toLowerCase(), config.families);
        assert.equal(run.Grouped, config.layout === 'groups');
        const reserve = value => value === true ? 'always' : String(value || 'standard').toLowerCase();
        assert.equal(reserve(run.HousingReserve ?? run.ReserveFoodForExpansion), reserve(config.reserve));
        const late = run.FamilyChecks.filter(c=>c.Time >= 1404 && c.Living);
        const byTime = Map.groupBy(late,c=>c.Time);
        const times = [...byTime.values()];
        const visits = run.Visits;
        const events = name => count(run.FamilyEvents,e=>e.Kind===name);
        const summary = {
            seed:run.Seed, size:run.Width, descendantsReproducing:unique(parents.filter(id=>!founders.includes(id))),
            postFounderChecks:times.length, noCompatibleAnywhere:count(times,x=>x[0].CompatibleAnywhere===0),
            onlyApart:count(times,x=>x[0].CompatibleAnywhere>0 && !x.some(c=>c.CompatibleLocal)),
            invitations:visits.length, arrivals:count(visits,v=>v.Arrival!=null), moves:events('Move'),
            firstFeasibleAfterMove:events('FirstFeasibleAfterMove'), settlements:events('Settlement'),
            independent:events('Independent'), mergers:events('Merger'), readyAtEnd:run.ReadyAtEnd,
        };
        for (const stage of [...stages.slice(1,-2),'Tiles','Passed'])
            summary['pairs'+stage] = run.DistinctPairs[stage] || 0;
        opportunities.push(summary);
        let prior = {Births:0, RetainedDead:0, _livingSamples:0, _hungrySamples:0};
        for (const s of run.Intervals) {
            intervals.push({seed:run.Seed,size:run.Width,second:s.Second,alive:s.Alive,
                births:s.Births-prior.Births,deaths:s.RetainedDead-prior.RetainedDead,
                retainedDead:s.RetainedDead, livingSamples:s._livingSamples-prior._livingSamples,
                hungrySamples:s._hungrySamples-prior._hungrySamples});
            prior=s;
        }
        for (const [id, start] of Object.entries(run.Adulthood)) {
            const delay = data => data[id] == null ? '' : Math.max(0,Math.round(data[id]-start));
            adults.push({seed:run.Seed,size:run.Width,id,start,encounter:delay(run.FirstEncounter),
                bond:delay(run.FirstBond),home:delay(run.FirstHome),child:delay(run.FirstChild)});
        }
        for (const {Adults,FounderLines,...s} of run.AdultLocations)
            milestones.push({seed:run.Seed,size:run.Width,...s,adults:Adults.length,lines:FounderLines.length});
    }
    const row = {
        seed: run.Seed, size: run.Width, seconds: run.Seconds, births: births.length, litters: litters.length,
        multiple: count(litters, c => c.FeasiblePairs > 1), depth: Math.max(...people.map(h => h.Depth)),
        peak, alive, lastBirth: births.length ? Math.round(births.at(-1).Time) : '',
        extinct: alive ? '' : Math.ceil(Math.max(...people.map(h => h.End)) - 1e-6),
        recent, compatible, viable: +(recent > 0 && compatible > 0),
        oldAge: count(people,h=>h.Death==='OldAge'), deprivation: count(people,h=>h.Death==='Deprivation'),
        predation: count(people,h=>h.Death==='Predation'),
        overflow: count(litters,c=>c.Members+c.LitterSize>c.Beds),
        founderParents: unique(parents.filter(id=>founders.includes(id))),
        descendantOnly: count(litters,c=>!founders.includes(c.Mother)&&!founders.includes(c.Father)),
        afterFounders: count(births,c=>c.Time>=1404),
        livingSamples: run.LivingSamples, hungrySamples: run.HungrySamples, events: ledger.length,
        arrivals: count(ledger,l=>l.includes(',arrival,')), bornOrHatched: count(ledger,l=>l.includes(',birth,')),
        deaths: count(ledger,l=>l.includes(',death,')), sha256: hash
    };
    for (const stage of stages) row[stage] = 0;
    for (const check of run.FamilyChecks) row[stages.find(s=>check[s]===0) ?? 'Passed']++;
    if (config.set === 'Reference') {
        const expected = reference[index].split(',');
        columns.forEach((field,i)=>{
            if (String(row[field]) !== expected[i]) differences.push([run.Seed,field,row[field],expected[i]]);
        });
    }
    rows.push(row);
}
const escape = value => /[",\r\n]/.test(value) ? '"' + value.replaceAll('"','""') + '"' : value;
function write(name, data, keys = Object.keys(data[0])) {
    fs.writeFileSync(path.join(dir,name+'.csv'), [keys.join(','),...data.map(r=>keys.map(c=>escape(String(r[c]))).join(','))].join('\n')+'\n');
}
write('summary',rows,columns);
if (jobs.length) write('jobs', jobs);
if (opportunities.length) {
    write('opportunities', opportunities);
    if (milestones.length) write('milestones', milestones);
    if (intervals.length) write('intervals', intervals);
    if (adults.length) write('adults', adults);
}
const worlds = rows.filter(r=>r.size===256 && r.seconds===7200);
if (worlds.length===10) {
    const sum = name => worlds.reduce((n,w)=>n+w[name],0);
    const result = {viable:sum('viable'), depth:Math.max(...worlds.map(w=>w.depth)), multiple:sum('multiple'),
        litters:sum('litters'), overflow:sum('overflow'), replays:worlds.length};
    result.pass = {viable:result.viable>=8, depth:result.depth>=6,
        choice:result.litters>0 && result.multiple/result.litters>=0.4,
        beds:!result.overflow, replay:result.replays===10};
    console.log(result);
    fs.writeFileSync(path.join(dir,'thresholds.json'), JSON.stringify(result,null,2)+'\n');
}
assert.deepEqual(differences, [], 'Reference differences [seed, field, actual, expected]: '+JSON.stringify(differences));
