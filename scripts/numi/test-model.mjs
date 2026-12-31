/** Structural smoke test for generated model, without Blender or network. */
import {readFileSync} from 'node:fs';
import assert from 'node:assert/strict';
const b=readFileSync(new URL('../../wwwroot/models/numi/numi.glb',import.meta.url));
assert.equal(b.readUInt32LE(0),0x46546c67);assert.equal(b.readUInt32LE(4),2);assert.equal(b.readUInt32LE(8),b.length);
const len=b.readUInt32LE(12);assert.equal(b.readUInt32LE(16),0x4e4f534a);
const doc=JSON.parse(b.subarray(20,20+len).toString());
const binStart=28+len;assert.equal(b.readUInt32LE(24+len),0x004e4942);
assert.equal(doc.buffers[0].byteLength,b.length-binStart);
for(const v of doc.bufferViews)assert.ok(v.byteOffset+v.byteLength<=doc.buffers[0].byteLength);
for(const a of doc.accessors){
    const bytes=a.componentType===5123?2:4, dim={SCALAR:1,VEC3:3,VEC4:4}[a.type];
    assert.ok(a.count*bytes*dim<=doc.bufferViews[a.bufferView].byteLength);
}
for(const m of doc.meshes)for(const p of m.primitives){
    const i=doc.accessors[p.indices], v=doc.bufferViews[i.bufferView], count=doc.accessors[p.attributes.POSITION].count;
    for(let k=0;k<i.count;k++)assert.ok(b.readUInt16LE(binStart+v.byteOffset+k*2)<count);
}
for(const clip of doc.animations)for(const channel of clip.channels){
    assert.ok(doc.nodes[channel.target.node]);const sampler=clip.samplers[channel.sampler];
    assert.equal(doc.accessors[sampler.input].count,doc.accessors[sampler.output].count);
}
assert.deepEqual(doc.animations.map(a=>a.name),['idle','wave','walk','thinking','replying','sleep','success','wink','surprise','curious','hang']);
console.log('Modelo GLB válido estructuralmente: '+doc.nodes.length+' nodos; '+doc.animations.length+' animaciones.');
