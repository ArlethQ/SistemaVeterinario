// Smoke test de la lógica de renderizado local, no sustituye una prueba visual.
const vm=require('node:vm'),fs=require('node:fs'),assert=require('node:assert/strict');
const callbacks=[], classes=new Set(),storage=new Map();
let draws=0;
const gl=new Proxy({}, {get(_o,key){
    if(key==='getShaderParameter'||key==='getProgramParameter')return()=>true;
    if(key==='isContextLost')return()=>false;
    if(key==='drawElements')return()=>{draws++;};
    if(key==='getAttribLocation')return()=>0;
    if(key==='getUniformLocation')return()=>({});
    if(String(key).startsWith('create'))return()=>({});
    if(String(key).toUpperCase()===key)return 1;
    return()=>{};
}});
const host={dataset:{numiState:'idle'},classList:{contains:()=>false},addEventListener(){},removeEventListener(){},closest(){return null;},matches(){return false;},getAttribute(){return 'false';}};
const canvas={isConnected:true,dataset:{},width:120,height:153,closest:()=>host,getContext:()=>gl,getBoundingClientRect:()=>({width:120,height:153,left:0}),addEventListener(){},classList:{add:c=>classes.add(c),remove:c=>classes.delete(c)}};
const sandbox={window:{},matchMedia:()=>({matches:false}),requestAnimationFrame:fn=>callbacks.push(fn),performance:{now:()=>0},document:{hidden:false},devicePixelRatio:1,IntersectionObserver:class{observe(){} disconnect(){}},localStorage:{getItem:k=>storage.get(k),setItem:(k,v)=>storage.set(k,v)},console};
vm.runInNewContext(fs.readFileSync(require('node:path').join(__dirname,'../../wwwroot/js/numi.js'),'utf8'),sandbox);
(async()=>{
    await sandbox.window.hosvetNumi.mount(canvas);
    for(const state of ['idle','thinking','replying','success','wink','surprise','curious','walk','sleep','wave']){
        host.dataset.numiState=state;
        callbacks.shift()(100+draws*50);
        assert.ok(classes.has('numi-rendered'));
    }
    assert.ok(draws>100,'Se dibujaron las piezas del robot.');
    sandbox.window.hosvetNumi.savePreferences(false,true,'large','wink');
    assert.equal(sandbox.window.hosvetNumi.preferences().visible,false);
    assert.equal(sandbox.window.hosvetNumi.preferences().walk,true);
    assert.equal(sandbox.window.hosvetNumi.preferences().size,'large');
    assert.equal(sandbox.window.hosvetNumi.preferences().expression,'wink');
    sandbox.window.hosvetNumi.savePreferences(true,false,'bad','bad');
    assert.equal(sandbox.window.hosvetNumi.preferences().size,'normal');
    assert.equal(sandbox.window.hosvetNumi.preferences().expression,'auto');
    canvas.isConnected=false;callbacks.shift()(100000);
    assert.ok(!classes.has('numi-rendered'));
    console.log('Estados del renderizador local y preferencias: OK (WebGL simulado).');
})().catch(err=>{console.error(err);process.exitCode=1;});
