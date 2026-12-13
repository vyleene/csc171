const fs = require('node:fs');
const path = require('node:path');
const assert = require('node:assert/strict');
const [control, candidate] = process.argv.slice(2);
function load(dir) {
    const [header, ...lines] = fs.readFileSync(path.join(dir,'summary.csv'),'utf8').trim().split(/\r?\n/);
    const keys = header.split(',');
    return lines.map(line=>Object.fromEntries(line.split(',').map((v,i)=>[keys[i],v]))).filter(r=>r.size==='256');
}
function founders(dir,i,positions) {
    const key = path.join(dir,'256-'+i);
    const profiles = JSON.parse(fs.readFileSync(key+'.json')).Humans.filter(h=>h.Origin==='Founder');
    const arrivals = fs.readFileSync(key+'.csv','utf8').split(/\r?\n/).filter(l=>l.includes(',"Human",arrival,Founder,'));
    return profiles.map(({End,Death,...h},j)=>positions ? [h,arrivals[j]] : h);
}
const before = load(control), after = load(candidate);
assert.equal(before.length,10);
assert.equal(after.length,10);
const layout = dir=>JSON.parse(fs.readFileSync(path.join(dir,'manifest.json'))).layout;
const positions = layout(control)===layout(candidate);
const metrics = ['viable','depth','births','afterFounders','founderParents','descendantOnly','multiple','litters','deprivation','hungrySamples','livingSamples'];
const lines = [['seed',...metrics].join(',')];
for (let i=0;i<10;i++) {
    const a=before[i], b=after[i];
    assert.equal(a.seed,b.seed);
    assert.equal(a.seconds,b.seconds);
    const first=founders(control,i,positions), second=founders(candidate,i,positions);
    const n=Math.min(first.length,second.length);
    assert.deepEqual(first.slice(0,n),second.slice(0,n),a.seed);
    lines.push([a.seed,...metrics.map(key=>Number(b[key])-Number(a[key]))].join(','));
}
fs.writeFileSync(path.join(candidate,'changes.csv'),lines.join('\n')+'\n');
console.log('Matched founder profiles'+(positions?' and locations':'')+' for all ten seeds.');
