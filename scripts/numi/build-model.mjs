/** Build a small, editable glTF 2.0 robot from the supplied Numi reference.
 * Run: node scripts/numi/build-model.mjs. Import the GLB into Blender to refine it.
 * Units are arbitrary, Y up, +Z forward. Parts are rigid/pivoted, not skinned.
 */
import { mkdirSync, writeFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';
import { dirname } from 'node:path';

const chunks = [], views = [], accessors = [], meshes = [], nodes = [], materials = [], animations = [];
let byteOffset = 0;
function acc(data, type, componentType = 5126, target, min, max) {
    const b = Buffer.from(data.buffer, data.byteOffset, data.byteLength);
    const padded = Buffer.alloc((b.length + 3) & ~3);
    b.copy(padded); chunks.push(padded);
    const view = views.push({buffer:0,byteOffset,byteLength:b.length,...(target?{target}:{})})-1;
    byteOffset += padded.length;
    return accessors.push({bufferView:view,componentType,count:data.length/({SCALAR:1,VEC3:3,VEC4:4}[type]),type,...(min?{min,max}:{})})-1;
}
function mat(name, baseColorFactor, metallicFactor, roughnessFactor, emissiveFactor) {
    return materials.push({name,pbrMetallicRoughness:{baseColorFactor:[...baseColorFactor,1],metallicFactor,roughnessFactor},...(emissiveFactor?{emissiveFactor}:{})})-1;
}
const ceramic=mat('Cerámica blanca',[.94,.96,.99],.13,.25);
const blue=mat('Azul Numérica',[.023,.18,.48],.48,.28);
const navy=mat('Juntas azul oscuro',[.011,.035,.08],.26,.34);
const screen=mat('Cristal negro',[.006,.012,.018],.18,.16);
const neon=mat('Luz cian',[.02,.62,.94],.12,.2,[.02,.72,1]);
const red=mat('Gorro navideño',[.45,.025,.045],0,.83);
const fur=mat('Borde blanco del gorro',[.96,.94,.9],0,.94);
const geoCache=new Map(), meshCache=new Map();
function model(power, material) {
    const key=power+':'+material;
    if(meshCache.has(key))return meshCache.get(key);
    if(!geoCache.has(power)){
        const pos=[], norm=[], idx=[], rows=28, cols=40;
        const p=x=>Math.sign(x)*Math.pow(Math.abs(x),power);
        for(let i=0;i<=rows;i++){
            const a=-Math.PI/2+Math.PI*i/rows;
            for(let j=0;j<=cols;j++){
                const b=2*Math.PI*j/cols;
                const v=[p(Math.cos(a))*p(Math.cos(b)),p(Math.sin(a)),p(Math.cos(a))*p(Math.sin(b))];
                const n=v.map(x=>Math.sign(x)*Math.pow(Math.abs(x),2/power-1));
                const length=Math.hypot(...n)||1;
                pos.push(...v);norm.push(...n.map(x=>x/length));
                if(i<rows&&j<cols){const k=i*(cols+1)+j;idx.push(k,k+cols+1,k+1,k+1,k+cols+1,k+cols+2);}
            }
        }
        geoCache.set(power,{attributes:{POSITION:acc(new Float32Array(pos),'VEC3',5126,34962,[-1,-1,-1],[1,1,1]),NORMAL:acc(new Float32Array(norm),'VEC3',5126,34962)},indices:acc(new Uint16Array(idx),'SCALAR',5123,34963)});
    }
    const mesh=meshes.push({primitives:[{...geoCache.get(power),material}]})-1;
    meshCache.set(key,mesh);return mesh;
}
function node(name, parent, transform={}) {
    const i=nodes.push({name,...transform})-1;
    if(parent!==null)(nodes[parent].children??=[]).push(i);
    return i;
}
const quat=(a,axis='z')=>axis==='x'?[Math.sin(a/2),0,0,Math.cos(a/2)]:axis==='y'?[0,Math.sin(a/2),0,Math.cos(a/2)]:[0,0,Math.sin(a/2),Math.cos(a/2)];
const part=(name,parent,position,scale,material,box=false,angle=0)=>node(name,parent,{mesh:model(box?.57:1,material),translation:position,scale,...(angle?{rotation:quat(angle)}:{})});
const root=node('Numi',null);
const body=node('Cuerpo',root,{translation:[0,0,0]});
part('Cadera',body,[0,-.76,0],[.48,.25,.33],blue,true);
part('Torso',body,[0,-.38,0],[.58,.46,.39],ceramic,true);
part('Marco N',body,[0,-.30,.37],[.28,.27,.065],navy,true);
part('Placa N',body,[0,-.30,.413],[.245,.23,.04],blue,true);
function stroke(name,parent,points,radius,material){
    // Capsules/ellipsoids between points avoid a disconnected dot appearance.
    for(let k=1;k<points.length;k++){
        const a=points[k-1],b=points[k],d=b.map((v,i)=>v-a[i]),len=Math.hypot(...d);
        part(name,parent,a.map((v,i)=>(v+b[i])/2),[radius,len/2+radius,radius],material,false,-Math.atan2(d[0],d[1]));
    }
}
stroke('N luminosa',body,[[-.12,-.43,.46],[-.12,-.18,.46],[.12,-.42,.46],[.12,-.17,.46]],.027,neon);
const arms=[], legs=[];
for(const side of [-1,1]){
    const prefix=side<0?'Izquierdo':'Derecho';
    const leg=node('Pierna '+prefix,body,{translation:[side*.27,-.84,0]});legs.push(leg);
    part('Junta de cadera',leg,[0,0,0],[.16,.15,.15],blue);
    part('Pierna cerámica',leg,[side*.03,-.27,0],[.17,.24,.19],ceramic);
    part('Suela',leg,[side*.04,-.64,.13],[.28,.16,.35],navy,true);
    part('Bota',leg,[side*.04,-.54,.15],[.28,.22,.33],ceramic,true);
    const arm=node('Brazo '+prefix,body,{translation:[side*.61,-.18,0]});arms.push(arm);
    part('Hombro',arm,[0,0,0],[.19,.19,.2],blue);
    part('Brazo',arm,[side*.09,-.21,0],[.17,.27,.19],ceramic);
    part('Codo',arm,[side*.11,-.44,.01],[.145,.14,.16],blue);
    part('Antebrazo',arm,[side*.12,-.61,.035],[.16,.21,.18],ceramic);
    part('Muñeca',arm,[side*.13,-.79,.045],[.145,.13,.15],navy);
    part('Palma',arm,[side*.13,-.81,.095],[.13,.13,.12],ceramic);
    for(let f=0;f<3;f++)part('Dedo',arm,[side*(.05+f*.07),-.90,.11],[.038,.08,.052],ceramic);
}
part('Cuello',body,[0,.15,0],[.26,.18,.25],blue);
const head=node('Cabeza',body,{translation:[0,.78,0]});
part('Carcasa',head,[0,.11,0],[.83,.73,.55],ceramic,true);
for(const side of [-1,1]){
    part('Auricular base',head,[side*.82,.09,0],[.14,.35,.31],navy);
    part('Auricular azul',head,[side*.88,.09,0],[.11,.30,.27],blue);
    part('Auricular exterior',head,[side*.91,.09,0],[.075,.23,.22],blue);
}
part('Marco pantalla',head,[0,.12,.41],[.635,.49,.21],navy,true);
part('Visor',head,[0,.12,.49],[.59,.445,.16],screen,true);
const arc=(x,y,z,w,h,sign)=>Array.from({length:17},(_,i)=>{const a=Math.PI*i/16;return[x+w*Math.cos(a),y+sign*h*Math.sin(a),z];});
const eyes=node('Ojos',head,{translation:[0,.245,.655]});
const eyeParts=[];
for(const side of [-1,1]){
    const eye=node(side<0?'Ojo izquierdo':'Ojo derecho',eyes,{translation:[side*.28,0,0]});eyeParts.push(eye);
    stroke('Ojo',eye,arc(0,0,0,.135,.10,1),.034,neon);
}
const mouth=node('Boca',head,{translation:[0,-.03,.659]});
stroke('Sonrisa',mouth,arc(0,0,0,.15,.085,-1),.028,neon);
const surprised=node('Cara sorpresa',head,{translation:[0,0,.659],scale:[.001,.001,.001]});
function oval(x,y,w,h){
    return Array.from({length:25},(_,i)=>{const a=2*Math.PI*i/24;return[x+w*Math.cos(a),y+h*Math.sin(a),0];});
}
for(const side of [-1,1])stroke('Ojo redondo',surprised,oval(side*.28,.245,.082,.113),.028,neon);
stroke('Boca redonda',surprised,oval(0,-.075,.079,.085),.023,neon);
const hat=node('Gorro navideño',head,{translation:[0,.65,0]});
part('Gorro',hat,[.05,.23,-.02],[.67,.26,.49],red,true,-.1);
part('Punta',hat,[.31,.36,-.03],[.41,.22,.36],red,false,-.5);
part('Punta caída',hat,[.61,.19,.02],[.22,.27,.22],red,false,.55);
part('Borde',hat,[0,.025,0],[.73,.13,.51],fur,true,-.1);
part('Pompón',hat,[.75,.025,.04],[.15,.16,.15],fur);
function clip(name, tracks){
    const samplers=[],channels=[];
    for(const [target,path,times,values] of tracks){
        const input=acc(new Float32Array(times),'SCALAR',5126,undefined,[Math.min(...times)],[Math.max(...times)]);
        const output=acc(new Float32Array(values.flat()),path==='rotation'?'VEC4':'VEC3');
        channels.push({sampler:samplers.length,target:{node:target,path}});
        samplers.push({input,output,interpolation:'LINEAR'});
    }
    animations.push({name,samplers,channels});
}
const rot=(target,times,angles,axis)=>[target,'rotation',times,angles.map(a=>quat(a,axis))];
const scale=(target,times,values)=>[target,'scale',times,values];
const trans=(target,times,values)=>[target,'translation',times,values];
clip('idle',[rot(head,[0,2,4],[0,.027,0]),scale(eyes,[0,3.65,3.8,4],[[1,1,1],[1,1,1],[1,.05,1],[1,1,1]]),trans(body,[0,2,4],[[0,0,0],[0,.025,0],[0,0,0]])]);
clip('wave',[rot(arms[1],[0,.35,.65,.95,1.25,1.6],[0,1.8,1.5,1.92,1.65,0]),rot(head,[0,.7,1.6],[0,-.08,0])]);
clip('walk',[rot(legs[0],[0,.3,.6],[-.35,.35,-.35],'x'),rot(legs[1],[0,.3,.6],[.35,-.35,.35],'x'),rot(arms[0],[0,.3,.6],[.23,-.23,.23],'x'),rot(arms[1],[0,.3,.6],[-.23,.23,-.23],'x'),trans(body,[0,.15,.3,.45,.6],[[0,0,0],[0,.04,0],[0,0,0],[0,.04,0],[0,0,0]])]);
clip('thinking',[rot(head,[0,1,2],[0,-.13,0]),rot(arms[1],[0,1,2],[.1,.70,.1])]);
clip('replying',[scale(mouth,[0,.18,.36],[[1,.35,1],[1,1.3,1],[1,.35,1]]),rot(head,[0,.36],[.01,-.01])]);
clip('sleep',[scale(eyes,[0,2],[[1,.08,1],[1,.08,1]]),rot(head,[0,2],[.13,.15]),trans(body,[0,1,2],[[0,-.035,0],[0,-.055,0],[0,-.035,0]])]);
clip('success',[trans(body,[0,.28,.56,.84,1.2],[[0,0,0],[0,.13,0],[0,0,0],[0,.1,0],[0,0,0]]),rot(arms[1],[0,.28,.84,1.2],[0,1.7,1.7,0])]);
clip('wink',[scale(eyeParts[0],[0,.25,.65,.95,1.3],[[1,1,1],[1,.07,1],[1,.07,1],[1,1,1],[1,1,1]]),rot(head,[0,.45,1.3],[0,-.09,0])]);
clip('surprise',[scale(eyes,[0,.17,1.25,1.5],[[1,1,1],[.001,.001,.001],[.001,.001,.001],[1,1,1]]),scale(mouth,[0,.17,1.25,1.5],[[1,1,1],[.001,.001,.001],[.001,.001,.001],[1,1,1]]),scale(surprised,[0,.17,1.25,1.5],[[.001,.001,.001],[1,1,1],[1,1,1],[.001,.001,.001]]),rot(head,[0,.2,1.5],[0,-.13,0],'x'),trans(body,[0,.2,.5,1.5],[[0,0,0],[0,.09,0],[0,0,0],[0,0,0]])]);
clip('curious',[rot(head,[0,.6,1.4,2],[0,.19,-.13,0]),scale(eyeParts[0],[0,.6,1.4,2],[[1,1,1],[.8,.55,1],[1.12,1.25,1],[1,1,1]]),scale(eyeParts[1],[0,.6,1.4,2],[[1,1,1],[1.12,1.25,1],[.8,.55,1],[1,1,1]])]);
// Internal drag pose: a single held pose (the live drag controller adds inertia).
const hangingTimes=[0,1];
clip('hang',[
    rot(head,hangingTimes,[0,0]),
    rot(arms[0],hangingTimes,[-.19,-.19]),
    rot(arms[1],hangingTimes,[.19,.19]),
    rot(legs[0],hangingTimes,[-.11,-.11]),
    rot(legs[1],hangingTimes,[.11,.11]),
    scale(eyes,hangingTimes,[[.001,.001,.001],[.001,.001,.001]]),
    scale(mouth,hangingTimes,[[.001,.001,.001],[.001,.001,.001]]),
    scale(surprised,hangingTimes,[[1,1,1],[1,1,1]]),
    trans(body,hangingTimes,[[0,0,0],[0,0,0]])
]);
const json={asset:{version:'2.0',generator:'Numérica | Numi procedural model'},scene:0,scenes:[{nodes:[root]}],nodes,meshes,materials,animations,buffers:[{byteLength:byteOffset}],bufferViews:views,accessors};
const raw=Buffer.from(JSON.stringify(json)),jsonChunk=Buffer.alloc((raw.length+3)&~3,0x20);raw.copy(jsonChunk);
const bin=Buffer.concat(chunks),header=Buffer.alloc(12),jh=Buffer.alloc(8),bh=Buffer.alloc(8);
header.writeUInt32LE(0x46546c67,0);header.writeUInt32LE(2,4);header.writeUInt32LE(12+8+jsonChunk.length+8+bin.length,8);
jh.writeUInt32LE(jsonChunk.length,0);jh.writeUInt32LE(0x4e4f534a,4);bh.writeUInt32LE(bin.length,0);bh.writeUInt32LE(0x004e4942,4);
const destination=fileURLToPath(new URL('../../wwwroot/models/numi/numi.glb',import.meta.url));mkdirSync(dirname(destination),{recursive:true});
writeFileSync(destination,Buffer.concat([header,jh,jsonChunk,bh,bin]));
console.log('Numi GLB:',nodes.length,'parts,',animations.length,'animation clips,',destination);
