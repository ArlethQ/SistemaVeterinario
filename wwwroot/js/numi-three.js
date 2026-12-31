// Optional local renderer; no CDN or external API at runtime.
export async function mountThree(canvas) {
    const THREE=await import('../lib/numi/three/build/three.module.js');
    const {GLTFLoader}=await import('../lib/numi/three/examples/jsm/loaders/GLTFLoader.js');
    const gltf=await new GLTFLoader().loadAsync(new URL('../models/numi/numi.glb',import.meta.url).href);
    if(!canvas.isConnected)return false;
    const host=canvas.closest('[data-numi-state]');
    const preview=host.dataset.numiPreview==='true';
    const renderer=new THREE.WebGLRenderer({canvas,alpha:true,antialias:true});
    renderer.setClearColor(0,0);renderer.setPixelRatio(Math.min(devicePixelRatio||1,2));
    renderer.outputColorSpace=THREE.SRGBColorSpace;
    renderer.toneMapping=THREE.ACESFilmicToneMapping;renderer.toneMappingExposure=1.35;
    const scene=new THREE.Scene(), model=gltf.scene;
    scene.add(model);scene.add(new THREE.HemisphereLight(0xeffbff,0x384959,2.3));
    const key=new THREE.DirectionalLight(0xffffff,3);key.position.set(-3,5,5);scene.add(key);
    const fill=new THREE.DirectionalLight(0x89c9ff,1.4);fill.position.set(4,2,2);scene.add(fill);
    const rim=new THREE.DirectionalLight(0x81baf0,2);rim.position.set(0,3,-4);scene.add(rim);
    const hat=model.getObjectByName('Gorro_navideño') || model.getObjectByName('Gorro navideño');
    if(hat)hat.visible=new Date().getMonth()===11;
    const surpriseFace=model.getObjectByName('Cara_sorpresa') || model.getObjectByName('Cara sorpresa');
    if(surpriseFace)surpriseFace.visible=false;
    const limb = name => model.getObjectByName(name.replace(' ', '_')) || model.getObjectByName(name);
    const hangingLimbs = [[limb('Brazo Izquierdo'), .20], [limb('Brazo Derecho'), .20], [limb('Pierna Izquierdo'), .28], [limb('Pierna Derecho'), .28]];
    const camera=new THREE.OrthographicCamera(-1.5,1.5,2,-2,.1,20);
    const mixer=new THREE.AnimationMixer(model), clips=new Map(gltf.animations.map(clip=>[clip.name,clip]));
    const media=matchMedia('(prefers-reduced-motion: reduce)');
    let active=true,last=0,current=null,state='',actionAt=0,pointerAt=performance.now(),gaze=0,target=0,seenSemantic='';
    let successPlayed=false, wavePlayed=false, oldW=0,oldH=0,persistentState=false;
    const point=e=>{pointerAt=performance.now();const r=canvas.getBoundingClientRect();target=Math.max(-1,Math.min(1,(e.clientX-r.left-r.width/2)/Math.max(r.width,120)));};
    const enter=()=>{pointerAt=performance.now();wavePlayed=false;};
    host.addEventListener('pointermove',point);host.addEventListener('pointerenter',enter);host.addEventListener('focusin',enter);
    const io=new IntersectionObserver(entries=>{active=entries[0].isIntersecting;});io.observe(canvas);
    function choose(name,now){
        const persist=preview||host.dataset.numiPreferred==='true';
        if(name===state&&persistentState===persist)return;
        persistentState=persist;
        state=name;actionAt=now;
        const clip=clips.get(name)||clips.get('idle');if(!clip)return;
        const next=mixer.clipAction(clip);next.reset().setEffectiveWeight(1).setEffectiveTimeScale(1).play();
        if(!preview&&host.dataset.numiPreferred!=='true'&&(name==='wave'||name==='success'))next.setLoop(THREE.LoopOnce,1);
        else next.setLoop(THREE.LoopRepeat,Infinity);
        next.clampWhenFinished=true;
        if(current&&current!==next)current.crossFadeTo(next,.18,false);
        current=next;
    }
    function render(now){
        if(!canvas.isConnected){
            io.disconnect();host.removeEventListener('pointermove',point);host.removeEventListener('pointerenter',enter);host.removeEventListener('focusin',enter);
            mixer.stopAllAction();mixer.uncacheRoot(model);
            const geos=new Set(),mats=new Set();model.traverse(o=>{if(o.geometry)geos.add(o.geometry);if(o.material)mats.add(o.material);});
            geos.forEach(g=>g.dispose());mats.forEach(m=>m.dispose());renderer.dispose();return;
        }
        requestAnimationFrame(render);
        if(!active||document.hidden||host.dataset.numiChatOpen==='true'||now-last<40)return;
        const dt=Math.min((now-last)/1000,.08);last=now;
        const semantic=host.dataset.numiState||'idle',dragging=!preview&&host.classList.contains('ia-arrastrando'),walking=!dragging&&host.dataset.numiWalking==='true';
        if(seenSemantic!==semantic){seenSemantic=semantic;successPlayed=false;pointerAt=now;}
        let wanted=semantic;
        if(preview)wanted=semantic;
        else if(dragging)wanted='hang';
        else if(walking)wanted='walk';
        else if(host.dataset.numiPreferred==='true')wanted=semantic;
        else if(semantic==='success'){
            if(!successPlayed){successPlayed=true;wanted='success';}
            else wanted=state==='success'&&now-actionAt<1300?'success':'idle';
        }else if(semantic==='idle'){
            if(state==='wave'&&now-actionAt<1600)wanted='wave';
            else if(now-pointerAt>45000)wanted='sleep';
            else if(host.matches(':hover')&&!wavePlayed){wavePlayed=true;wanted='wave';}
        }
        if(media.matches&&!preview)wanted='idle';
        choose(wanted,now);
        if(surpriseFace)surpriseFace.visible=wanted==='surprise'||(wanted==='hang'&&clips.has('hang'));
        if(!media.matches||preview)mixer.update(dt);else mixer.update(0);
        gaze+=(target-gaze)*.08;
        model.rotation.y=media.matches?-.1:(dragging?-.05:walking?Number(host.dataset.numiDirection||1)*.55:-.15+gaze*.22);
        const w=canvas.clientWidth,h=canvas.clientHeight;if(!w||!h)return;
        const half=hat?.visible?2.22:1.88;
        camera.left=-half*w/h;camera.right=half*w/h;camera.top=half;camera.bottom=-half;
        const middle=hat?.visible ? .23 : 0;
        camera.position.set(0,middle,7);camera.lookAt(0,middle,0);camera.updateProjectionMatrix();
        if(w!==oldW||h!==oldH){oldW=w;oldH=h;renderer.setSize(w,h,false);}
        // Apply inertia for this rendered frame only, without accumulating on the mixer's pose.
        const pose=[];
        if(wanted==='hang'&&clips.has('hang')&&!media.matches){
            const sway=Math.max(-1,Math.min(1,Number(host.dataset.numiDragSway)||0));
            for(const [joint,amount] of hangingLimbs)if(joint){pose.push([joint,joint.rotation.z]);joint.rotation.z-=sway*amount;}
        }
        try { renderer.render(scene,camera);canvas.classList.add('numi-rendered'); }
        finally { for(const [joint,z] of pose)joint.rotation.z=z; }
    }
    requestAnimationFrame(render);
    return true;
}
