const assert = require('node:assert/strict');
const fs = require('node:fs');
const vm = require('node:vm');
const path = require('node:path');
const js = fs.readFileSync(path.join(__dirname, '../../wwwroot/js/hosvet.js'), 'utf8');
const begin = js.indexOf('(() => {', js.indexOf('window.hosvetIaScroll'));
const end = js.indexOf('})();', begin) + 5;
let now = 0, next = 0, reduced = false;
const frames = new Map(), listeners = new Map(), classes = new Set(), values = new Map(), storage = new Map();
const el = {
    isConnected: true, offsetWidth: 120, offsetHeight: 180, dataset: {},
    style: { left: '100px', top: '100px', setProperty: (k,v) => values.set(k,v), removeProperty: k => values.delete(k) },
    classList: { contains: c => classes.has(c), add: c => classes.add(c), remove: c => classes.delete(c) },
    getBoundingClientRect() { return {left: parseFloat(this.style.left), top: parseFloat(this.style.top)}; }
};
const handle = { addEventListener: (name, fn) => listeners.set(name, fn), setPointerCapture() {} };
const sandbox = {
    window: { innerWidth: 1000, innerHeight: 800, addEventListener() {}, matchMedia: () => ({get matches(){return reduced;}}) },
    localStorage: { getItem: k => storage.get(k), setItem: (k,v) => storage.set(k,v) },
    performance: {now: () => now}, requestAnimationFrame: fn => { frames.set(++next,fn); return next; },
    cancelAnimationFrame: id => frames.delete(id)
};
vm.runInNewContext(js.slice(begin,end), sandbox);
sandbox.window.hosvetIaMover(el,handle);
const send=(name,x,y)=>listeners.get(name)({pointerId:1, isPrimary:true, button:0, clientX:x, clientY:y});
const advance=ms=>{now+=ms; const queued=[...frames.values()]; frames.clear(); queued.forEach(fn=>fn(now));};
send('pointerdown',150,150); send('pointermove',153,150);
assert.equal(classes.has('ia-arrastrando'),false,'Small movement is a click');
advance(16); send('pointermove',230,150); advance(16);
assert.ok(Number(el.dataset.numiDragSway)>0,'Body trails rightward drag');
assert.equal(el.style.left,'180px');
advance(16); send('pointermove',130,150);
for(let i=0;i<3;i++)advance(16);
assert.ok(Number(el.dataset.numiDragSway)<0,'Body trails leftward drag');
for(let i=0;i<40;i++)advance(16);
assert.ok(Math.abs(Number(el.dataset.numiDragSway))<.01,'Holding still settles without looping');
send('pointerup',130,150);
assert.equal(classes.has('ia-arrastrando'),false);
assert.equal(frames.size,0);
assert.equal(el.dataset.numiDragSway,undefined);
assert.equal(values.has('--numi-drag-tilt'),false);
assert.equal(el.style.left,'80px');
assert.ok(storage.has('hosvet.ia.posicion.v1'));
reduced=true;
send('pointerdown',130,150); send('pointermove',180,150); advance(16);
assert.equal(frames.size,0,'Reduced motion avoids inertia');
send('pointercancel',180,150);
assert.equal(classes.has('ia-arrastrando'),false);
console.log('Arrastre: inercia, reposo, posición, cancelación y movimiento reducido: OK.');
