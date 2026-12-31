const assert = require('node:assert/strict');
const fs = require('node:fs');
const path = require('node:path');
const vm = require('node:vm');
const source = fs.readFileSync(path.join(__dirname,'../../wwwroot/js/numi.js'),'utf8');
const start = source.indexOf('    const greetingHosts');
const end = source.indexOf('    async function mount',start);
let now = 0, id = 0;
const timers = new Map(), frames = new Map(), intervals = new Map();
const events = new Map(), docEvents = new Map(), winEvents = new Map();
const classes = new Set(['ia-fab']), bubbleClasses = new Set();
const message = {textContent:''};
const bubble = { hidden:true, offsetWidth:180, offsetHeight:45, dataset:{}, style:{setProperty(){}},
    querySelector:()=>message, classList:{add:c=>bubbleClasses.add(c), remove:c=>bubbleClasses.delete(c)} };
const host = { isConnected:true, dataset:{numiUser:'42',numiGreeting:'Arleth'}, querySelector:()=>bubble,
    classList:{contains:c=>classes.has(c)}, getBoundingClientRect:()=>({left:860,top:550,right:980,bottom:703,width:120,height:153}),
    addEventListener:(n,f)=>events.set(n,f),removeEventListener:n=>events.delete(n) };
const document = {hidden:false, querySelector:()=>null,addEventListener:(n,f)=>docEvents.set(n,f),removeEventListener:n=>docEvents.delete(n)};
const window = {innerWidth:1000,innerHeight:750,addEventListener:(n,f)=>winEvents.set(n,f),removeEventListener:n=>winEvents.delete(n)};
const context = {performance:{now:()=>now},window,document,
    setInterval:f=>{intervals.set(++id,f);return id},clearInterval:i=>intervals.delete(i),
    setTimeout:(f,ms)=>{timers.set(++id,{f,at:now+ms});return id},clearTimeout:i=>timers.delete(i),
    requestAnimationFrame:f=>{frames.set(++id,f);return id},cancelAnimationFrame:i=>frames.delete(i)};
vm.runInNewContext(source.slice(start,end)+'\npetGreeting(host);', {...context,host});
function tick(ms) {
    now+=ms;
    for(const f of [...intervals.values()])f();
    for(const [key,f] of [...frames]){frames.delete(key);f();}
    for(const [key,t] of [...timers])if(t.at<=now){timers.delete(key);t.f();}
}
tick(800); assert.equal(message.textContent,'¡Hola, Arleth! Soy Numi.');
assert.equal(bubble.hidden,false); assert.ok(bubbleClasses.has('is-visible'));
assert.equal(bubble.dataset.position,'above'); assert.ok(860+parseFloat(bubble.style.left)+180<=992);
tick(5000);tick(250);assert.equal(bubble.hidden,true);
tick(20000);events.get('pointerenter')();tick(16);assert.equal(message.textContent,'¿Necesitas ayuda?');
tick(4500);tick(250);tick(12000);classes.add('ia-arrastrando');events.get('pointermove')();tick(16);
assert.equal(message.textContent,'¡Allá vamos!');
host.dataset.numiChatOpen='true';tick(250);assert.equal(bubble.hidden,true);
classes.delete('ia-arrastrando');host.dataset.numiChatOpen='false';tick(100000);
assert.equal(message.textContent,'Aquí estoy si me necesitas.');
host.isConnected=false;tick(250);assert.equal(intervals.size,0);assert.equal(docEvents.size,0);assert.equal(bubble.hidden,true);
console.log('Burbuja: saludo, posición, cierre automático, interacciones, diálogo e inactividad OK.');
