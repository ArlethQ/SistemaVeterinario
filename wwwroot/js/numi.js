/* Numi: articulated local WebGL mascot. No network calls or AI usage. */
(() => {
    'use strict';
    const scenes = new WeakMap();
    const walkers = new WeakSet();
    const reduced = matchMedia('(prefers-reduced-motion: reduce)');
    const white = [0.91, 0.94, 0.96], blue = [0.035, 0.24, 0.56];
    const navy = [0.015, 0.055, 0.12], black = [0.011, 0.022, 0.035], cyan = [0.03, 0.82, 1];
    function shader(gl, type, source) {
        const s = gl.createShader(type);
        gl.shaderSource(s, source); gl.compileShader(s);
        if (!gl.getShaderParameter(s, gl.COMPILE_STATUS)) throw new Error(gl.getShaderInfoLog(s));
        return s;
    }
    function mesh(gl, power) {
        const verts = [], indices = [], n = 28, m = 40;
        const pow = x => Math.sign(x) * Math.pow(Math.abs(x), power);
        for (let i = 0; i <= n; i++) {
            const a = -Math.PI / 2 + Math.PI * i / n;
            for (let j = 0; j <= m; j++) {
                const b = 2 * Math.PI * j / m;
                const x = pow(Math.cos(a)) * pow(Math.cos(b));
                const y = pow(Math.sin(a));
                const z = pow(Math.cos(a)) * pow(Math.sin(b));
                const normal = v => Math.sign(v) * Math.pow(Math.abs(v), 2 / power - 1);
                verts.push(x, y, z, normal(x), normal(y), normal(z));
                if (i < n && j < m) {
                    const k = i * (m + 1) + j;
                    indices.push(k, k + 1, k + m + 1, k + 1, k + m + 2, k + m + 1);
                }
            }
        }
        const v = gl.createBuffer(), i = gl.createBuffer();
        gl.bindBuffer(gl.ARRAY_BUFFER, v);
        gl.bufferData(gl.ARRAY_BUFFER, new Float32Array(verts), gl.STATIC_DRAW);
        gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, i);
        gl.bufferData(gl.ELEMENT_ARRAY_BUFFER, new Uint16Array(indices), gl.STATIC_DRAW);
        return { v, i, count: indices.length };
    }
    function create(canvas) {
        const gl = canvas.getContext('webgl', { alpha: true, antialias: true, premultipliedAlpha: false });
        if (!gl) return;
        const vs = shader(gl, gl.VERTEX_SHADER, `
            attribute vec3 p; attribute vec3 n;
            uniform vec3 center, scale; uniform mat3 rotation; uniform float aspect, halfHeight, centerY;
            varying vec3 norm; varying vec3 position;
            void main(){
                vec3 v=rotation*(p*scale)+center;
                norm=normalize(rotation*(n/scale));
                position=v;
                gl_Position=vec4(v.x/(halfHeight*aspect),(v.y-centerY)/halfHeight,-v.z/4.0,1.0);
            }`);
        const fs = shader(gl, gl.FRAGMENT_SHADER, `
            precision mediump float;
            uniform vec3 color; uniform float glow, gloss;
            varying vec3 norm; varying vec3 position;
            void main(){
                vec3 N=normalize(norm), L=normalize(vec3(-.6,.9,1.2));
                float diffuse=max(dot(N,L),0.0);
                float spec=pow(max(dot(N,normalize(L+vec3(0.,0.,1.))),0.0),32.0)*gloss;
                float rim=pow(1.0-max(N.z,0.0),2.0)*.13;
                vec3 c=color*(.43+.66*diffuse)+vec3(spec+rim*.35)+glow*color;
                gl_FragColor=vec4(clamp(c,0.0,1.0),1.);
            }`);
        const program = gl.createProgram();
        gl.attachShader(program, vs); gl.attachShader(program, fs); gl.linkProgram(program);
        if (!gl.getProgramParameter(program, gl.LINK_STATUS)) throw new Error(gl.getProgramInfoLog(program));
        gl.useProgram(program);
        const p = gl.getAttribLocation(program, 'p'), n = gl.getAttribLocation(program, 'n');
        const u = Object.fromEntries(['center','scale','rotation','aspect','halfHeight','centerY','color','glow','gloss'].map(k => [k, gl.getUniformLocation(program,k)]));
        const sphere = mesh(gl, 1), rounded = mesh(gl, .57);
        gl.enable(gl.DEPTH_TEST);
        gl.clearColor(0,0,0,0);
        let cursor = 0, gaze = 0, last = -Infinity, active = true, currentMesh;
        const host = canvas.closest('[data-numi-state]');
        let pointerAt = performance.now(), stateAt = pointerAt, previousState;
        const touch = () => { pointerAt = performance.now(); };
        const move = e => {
            const r = canvas.getBoundingClientRect();
            cursor = Math.max(-1, Math.min(1, (e.clientX - r.left - r.width/2) / Math.max(160, r.width)));
            touch();
        };
        host.addEventListener('pointermove', move);
        host.addEventListener('pointerenter', touch);
        host.addEventListener('focusin', touch);
        const observer = new IntersectionObserver(entries => { active = entries[0].isIntersecting; });
        observer.observe(canvas);
        const ry = (v,a) => [v[0]*Math.cos(a)+v[2]*Math.sin(a),v[1],-v[0]*Math.sin(a)+v[2]*Math.cos(a)];
        const rz = (v,a) => [v[0]*Math.cos(a)-v[1]*Math.sin(a),v[0]*Math.sin(a)+v[1]*Math.cos(a),v[2]];
        const add = (a,b) => a.map((v,i) => v+b[i]);
        let yaw = 0, lift = 0;
        function part(pos, size, color, opts = {}) {
            const model = opts.box ? rounded : sphere;
            if (model !== currentMesh) {
                gl.bindBuffer(gl.ARRAY_BUFFER, model.v);
                gl.vertexAttribPointer(p,3,gl.FLOAT,false,24,0); gl.enableVertexAttribArray(p);
                gl.vertexAttribPointer(n,3,gl.FLOAT,false,24,12); gl.enableVertexAttribArray(n);
                gl.bindBuffer(gl.ELEMENT_ARRAY_BUFFER, model.i);
                currentMesh = model;
            }
            const turn = opts.yaw || 0, roll = opts.roll || 0, pivot = opts.pivot || [0,0,0];
            const local = pos.map((v,i) => v-pivot[i]);
            const transform = v => ry(rz(ry(v,turn),roll),yaw);
            const c = ry(add(rz(ry(local,turn),roll),pivot),yaw);
            c[1] += lift;
            gl.uniform3fv(u.center,c); gl.uniform3fv(u.scale,size);
            gl.uniformMatrix3fv(u.rotation,false,new Float32Array([...transform([1,0,0]),...transform([0,1,0]),...transform([0,0,1])]));
            gl.uniform3fv(u.color,color); gl.uniform1f(u.glow,opts.glow || 0);
            gl.uniform1f(u.gloss,opts.gloss ?? .28); gl.drawElements(gl.TRIANGLES,model.count,gl.UNSIGNED_SHORT,0);
        }
        function line(points, radius, color, opts) {
            // Small overlapping beads form smooth illuminated curves on the face.
            for (let j=0;j<points.length;j++) part(points[j],[radius,radius,radius],color,{...opts,glow:1.1,gloss:0});
        }
        const arc = (x,y,z,w,h, sign, count=12) => Array.from({length:count+1},(_,i) => {
            const a=Math.PI*i/count; return [x+w*Math.cos(a),y+sign*h*Math.sin(a),z];
        });
        function render(now) {
            if (!canvas.isConnected || gl.isContextLost()) {
                observer.disconnect(); host.removeEventListener('pointermove',move);
                host.removeEventListener('pointerenter',touch); host.removeEventListener('focusin',touch);
                if (!gl.isContextLost()) {
                    for (const geom of [sphere,rounded]) { gl.deleteBuffer(geom.v); gl.deleteBuffer(geom.i); }
                    gl.deleteProgram(program); gl.deleteShader(vs); gl.deleteShader(fs);
                }
                scenes.delete(canvas); canvas.classList.remove('numi-rendered');
                return;
            }
            requestAnimationFrame(render);
            if (!active || document.hidden || host.dataset.numiChatOpen === 'true' || now-last < 40) return;
            const preview=host.dataset.numiPreview==='true', dragging=!preview&&!!host.closest('.ia-arrastrando'), state=dragging&&!reduced.matches?'surprise':host.dataset.numiState || 'idle', preferred=host.dataset.numiPreferred==='true', moving=!dragging&&(host.dataset.numiWalking === 'true' || state==='walk');
            const still=reduced.matches&&!preview;
            if (previousState !== state) { previousState=state; stateAt=now; pointerAt=now; }
            if (still && last !== -Infinity && canvas.dataset.pose === state && canvas.width === Math.round(canvas.getBoundingClientRect().width*Math.min(devicePixelRatio||1,2))) return;
            last=now; canvas.dataset.pose=state;
            const t=still ? 0 : now/1000;
            const sleeping=!still && !dragging && (state==='sleep' || (state==='idle' && !preferred && now-pointerAt>45000 && !moving));
            const talking=state==='replying', thinking=state==='thinking', happy=state==='success' && (preview || preferred || now-stateAt<2800);
            const wave=!still && !dragging && ((!preferred && host.matches(':hover')) || happy || state==='wave') && !moving;
            gaze += (cursor-gaze)*.1;
            yaw = still ? -.09 : dragging ? -.05 : moving ? Number(host.dataset.numiDirection || 1)*.55 : -.12+gaze*.18+Math.sin(t*.8)*.07;
            lift = still || dragging ? 0 : (happy ? Math.abs(Math.sin(t*7))*.075 : Math.sin(t*2)*.018);
            const rect=canvas.getBoundingClientRect(), dpr=Math.min(devicePixelRatio||1,2);
            const w=Math.max(1,Math.round(rect.width*dpr)), h=Math.max(1,Math.round(rect.height*dpr));
            if (canvas.width!==w || canvas.height!==h) { canvas.width=w; canvas.height=h; }
            gl.viewport(0,0,w,h); gl.clear(gl.COLOR_BUFFER_BIT|gl.DEPTH_BUFFER_BIT);
            const seasonal=new Date().getMonth()===11;
            gl.uniform1f(u.aspect,w/h);
            gl.uniform1f(u.halfHeight,seasonal?2.22:1.88);
            gl.uniform1f(u.centerY,seasonal ? .23 : 0);
            currentMesh=null;
            const sway=dragging&&!still?Math.max(-1,Math.min(1,Number(host.dataset.numiDragSway)||0)):0;
            // Boots, leg joints, waist, ceramic torso and glowing chest badge.
            for(const s of [-1,1]){
                const legPose=dragging&&!still?{roll:s*.11-sway*.28,pivot:[s*.25,-.91,0]}:{};
                part([s*.31,-1.49+(moving ? Math.sin(t*12)*s*.09 : 0),.13],[.28,.16,.35],navy,{...legPose,box:true});
                part([s*.31,-1.39+(moving ? Math.sin(t*12)*s*.09 : 0),.15],[.28,.22,.33],white,{...legPose,box:true});
                part([s*.30,-1.11+(moving ? Math.sin(t*12)*s*.055 : 0),0],[.17,.23,.19],white,legPose);
                part([s*.25,-.91,0],[.15,.15,.15],blue);
            }
            part([0,-.78,0],[.48,.25,.33],blue,{box:true});
            part([0,-.39,.01],[.58,.46,.39],white,{box:true});
            part([0,-.30,.37],[.28,.27,.065],navy,{box:true});
            part([0,-.30,.413],[.245,.23,.04],blue,{box:true,gloss:.7});
            const logo = [[-.12,-.43,.458],[-.12,-.18,.458],[.12,-.42,.458],[.12,-.17,.458]];
            for(let j=0;j<3;j++) line(Array.from({length:11},(_,i)=>logo[j].map((v,k)=>v+(logo[j+1][k]-v)*i/10)),.026,cyan,{});
            // Shoulder and forearm groups rotate around the shoulder.
            for (const s of [-1,1]){
                const pivot=[s*.61,-.18,0];
                const roll=dragging&&!still ? s*.19-sway*.20 : s*(moving ? .4+Math.sin(t*12)*.17 : (s===1&&wave ? 1.95+Math.sin(t*7)*.28 : .13+Math.sin(t*1.7)*.045));
                const o={roll,pivot};
                part(pivot,[.19,.19,.2],blue);
                part([s*.70,-.39,0],[.17,.27,.19],white,o);
                part([s*.72,-.62,.01],[.145,.14,.16],blue,o);
                part([s*.73,-.79,.035],[.16,.21,.18],white,o);
                part([s*.74,-.97,.045],[.145,.13,.15],navy,o);
                part([s*.74,-.99,.095],[.13,.13,.12],white,o);
                part([s*.64,-.95,.13],[.065,.09,.065],white,o);
            }
            part([0,.15,0],[.26,.18,.25],blue);
            const head={pivot:[0,.78,0],roll:still?0:(thinking?-.14: sleeping?.12:state==='curious'?Math.sin(t*2)*.18:state==='surprise'?-.11:Math.sin(t*1.4)*.035),yaw:still?0:gaze*.09};
            part([0,.89,0],[.83,.73,.55],white,{...head,box:true,gloss:.45});
            for(const s of [-1,1]){
                part([s*.82,.87,0],[.14,.35,.31],navy,head);
                part([s*.88,.87,0],[.11,.30,.27],blue,{...head,gloss:.55});
                part([s*.91,.87,0],[.075,.23,.22],[.05,.40,.73],head);
            }
            part([0,.90,.41],[.635,.49,.21],navy,{...head,box:true});
            part([0,.90,.49],[.59,.445,.16],black,{...head,box:true,gloss:.45});
            const blink=!still && t%5.7>5.48;
            const ring=(x,y,z,w,h)=>Array.from({length:30},(_,i)=>{const a=2*Math.PI*i/29;return[x+w*Math.cos(a),y+h*Math.sin(a),z];});
            for(const s of [-1,1]){
                const x=s*.28+gaze*.025,y=1.025;
                if(state==='surprise'&&!still)line(ring(x,y+.025,.655,.08,.11),.028,cyan,head);
                else {
                    const wink=state==='wink'&&s===-1&&Math.sin(t*3)>-.2;
                    const curious=state==='curious'?1+s*Math.sin(t*2)*.45:1;
                    line(arc(x,y,.655,.135,sleeping||blink||wink?.008:.10*curious,sleeping?-1:1),.034,cyan,head);
                }
            }
            if(state==='surprise'&&!still)line(ring(0,.70,.659,.076,.08),.025,cyan,head);
            else if(talking){
                const height=still?.05:.025+Math.abs(Math.sin(t*9))*.075;
                line(arc(0,.735,.659,.14,height,-1),.026,cyan,head);
            }else{
                line(arc(0,.75,.659,thinking?.095:.15,thinking?.026:.085,-1),.028,cyan,head);
            }
            if(seasonal){
                const red=[.48,.025,.05], fur=[.96,.94,.91];
                part([.05,1.66,-.02],[.67,.26,.49],red,{...head,box:true,gloss:0});
                part([.31,1.79,-.03],[.41,.22,.36],red,{...head,gloss:0});
                part([.61,1.62,.02],[.22,.27,.22],red,{...head,gloss:0});
                part([0,1.455,0],[.73,.13,.51],fur,{...head,box:true,gloss:0});
                part([.75,1.455,.04],[.15,.16,.15],fur,{...head,gloss:0});
            }
            canvas.classList.add('numi-rendered');
        }
        requestAnimationFrame(render);
        canvas.addEventListener('webglcontextlost', e => { e.preventDefault(); canvas.classList.remove('numi-rendered'); });
        canvas.addEventListener('webglcontextrestored', () => { if (!scenes.has(canvas)) mount(canvas); });
        return true;
    }
    const storageKey='hosvet.numi.preferences.v1';
    const expressions=['auto','idle','wave','walk','thinking','replying','sleep','success','wink','surprise','curious'];
    function preferences(){
        try {const v=JSON.parse(localStorage.getItem(storageKey)||'{}');return {visible:v.visible!==false,walk:v.walk===true,size:['small','large'].includes(v.size)?v.size:'normal',expression:expressions.includes(v.expression)?v.expression:'auto'};}
        catch{return {visible:true,walk:false,size:'normal',expression:'auto'};}
    }
    function savePreferences(visible,walk,size,expression){
        try {localStorage.setItem(storageKey,JSON.stringify({visible,walk,size:['small','large'].includes(size)?size:'normal',expression:expressions.includes(expression)?expression:'auto'}));}catch{}
    }
    function petWalk(host){
        if(!host||walkers.has(host)||!host.classList.contains('ia-fab'))return;
        walkers.add(host);
        let idleAt=performance.now(), next=idleAt+25000, origin=null, target=0, started=0, dir=1, frame=0;
        const activity=()=>{idleAt=performance.now();};
        const stop=()=>{origin=null;host.dataset.numiWalking='false';next=performance.now()+25000;};
        document.addEventListener('pointerdown',activity,true);
        document.addEventListener('keydown',activity,true);
        function tick(now){
            if(!host.isConnected){
                document.removeEventListener('pointerdown',activity,true);
                document.removeEventListener('keydown',activity,true);
                return;
            }
            requestAnimationFrame(tick);
            if(now-frame<40)return;frame=now;
            const blocked=host.dataset.numiWalk!=='true'||host.classList.contains('numi-compact')||
                host.dataset.numiChatOpen==='true'||host.dataset.numiConfigOpen==='true'||host.classList.contains('ia-arrastrando')||
                host.matches(':hover,:focus-within')||document.hidden||reduced.matches||
                innerWidth<900||document.querySelector('.modal.show,.swal2-container,.ia-backdrop');
            if(blocked||now-idleAt<10000){if(origin!==null)stop();return;}
            if(origin===null){
                if(now<next)return;
                const rect=host.getBoundingClientRect(), max=innerWidth-rect.width-12;
                dir=rect.left+70>max?-1:1;
                if(rect.left+dir*70<12){next=now+25000;return;}
                origin=rect.left;target=origin+dir*70;started=now;
                host.dataset.numiWalking='true';host.dataset.numiDirection=String(dir);
            }
            const progress=Math.min(1,(now-started)/1800);
            window.hosvetIaPasear?.(host,origin+(target-origin)*progress);
            if(progress===1)stop();
        }
        requestAnimationFrame(tick);
    }
    const greetingHosts = new WeakSet(), greetedUsers = new Set();
    function petGreeting(host) {
        if (!host || greetingHosts.has(host) || !host.classList.contains('ia-fab')) return;
        const bubble = host.querySelector('[data-numi-bubble]'), message = bubble?.querySelector('[data-numi-bubble-text]');
        if (!bubble || !message) return;
        greetingHosts.add(host);
        const started = performance.now();
        let lastActivity = started, lastMessage = -Infinity, expires = 0, idleSent = false, dragging = false;
        let hideTimer = 0, showFrame = 0;
        const blocked = () => !host.isConnected || document.hidden || host.classList.contains('numi-compact') ||
            host.dataset.numiChatOpen === 'true' || host.dataset.numiConfigOpen === 'true' ||
            !!document.querySelector('.modal.show,.swal2-container,.ia-backdrop,.numi-config-dialog');
        function place() {
            if (bubble.hidden) return;
            const rect = host.getBoundingClientRect(), w = bubble.offsetWidth, h = bubble.offsetHeight;
            const viewportWidth = window.innerWidth, viewportHeight = window.innerHeight;
            if (!w || !h) return;
            const left = Math.max(8, Math.min(viewportWidth - w - 8, rect.left + (rect.width - w) / 2));
            const above = rect.top >= h + 16 || viewportHeight - rect.bottom < h + 16;
            const top = Math.max(8, Math.min(viewportHeight - h - 8, above ? rect.top - h - 10 : rect.bottom + 10));
            bubble.style.left = (left - rect.left) + 'px';
            bubble.style.top = (top - rect.top) + 'px';
            bubble.style.setProperty('--numi-tail-x', Math.max(12, Math.min(w - 12, rect.left + rect.width / 2 - left)) + 'px');
            bubble.dataset.position = above ? 'above' : 'below';
        }
        function hide(immediate = false) {
            expires = 0;
            if (showFrame) cancelAnimationFrame(showFrame);
            showFrame = 0;
            bubble.classList.remove('is-visible');
            if (hideTimer) clearTimeout(hideTimer);
            if (immediate) { bubble.hidden = true; message.textContent = ''; }
            else hideTimer = setTimeout(() => { bubble.hidden = true; message.textContent = ''; hideTimer = 0; }, 220);
        }
        function say(text, duration = 5000, force = false) {
            if (blocked()) return false;
            const now = performance.now();
            if (!force && (expires || now - lastMessage < 20000)) return false;
            if (hideTimer) clearTimeout(hideTimer);
            if (showFrame) cancelAnimationFrame(showFrame);
            hideTimer = showFrame = 0;
            bubble.hidden = false;
            message.textContent = text;
            expires = now + duration; lastMessage = now;
            place();
            showFrame = requestAnimationFrame(() => { showFrame = 0; if (!blocked() && expires) bubble.classList.add('is-visible'); });
            return true;
        }
        const activity = () => { lastActivity = performance.now(); idleSent = false; };
        const hover = () => {
            if (!host.classList.contains('ia-arrastrando') && performance.now() - started > 1000)
                say('¿Necesitas ayuda?', 4000);
        };
        const onMove = () => {
            const moving = host.classList.contains('ia-arrastrando');
            if (moving && !dragging && !blocked() && performance.now() - lastMessage > 12000)
                say('¡Allá vamos!', 3000, true);
            dragging = moving;
            if (moving) place();
        };
        document.addEventListener('pointermove', activity, { passive: true });
        document.addEventListener('pointerdown', activity, true);
        document.addEventListener('keydown', activity, true);
        host.addEventListener('pointerenter', hover);
        host.addEventListener('pointermove', onMove);
        window.addEventListener('resize', place);
        const timer = setInterval(() => {
            if (!host.isConnected) {
                clearInterval(timer); hide(true);
                document.removeEventListener('pointermove', activity);
                document.removeEventListener('pointerdown', activity, true);
                document.removeEventListener('keydown', activity, true);
                host.removeEventListener('pointerenter', hover); host.removeEventListener('pointermove', onMove);
                window.removeEventListener('resize', place);
                return;
            }
            if (blocked()) { if (expires || !bubble.hidden) hide(true); return; }
            const now = performance.now(), user = host.dataset.numiUser || 'current';
            if (!greetedUsers.has(user) && now - started > 750) {
                greetedUsers.add(user);
                const name = (host.dataset.numiGreeting || '').trim();
                say(name && name !== 'doctor(a)' ? '¡Hola, ' + name + '! Soy Numi.' : '¡Hola! Soy Numi. ¿En qué puedo ayudarte?', 5000, true);
            }
            if (expires && now >= expires) hide();
            else if (expires) place();
            if (!host.classList.contains('ia-arrastrando')) dragging = false;
            if (!idleSent && now - lastActivity >= 90000 && !expires && now - lastMessage > 60000) {
                idleSent = say('Aquí estoy si me necesitas.', 4500);
            }
        }, 250);
    }
    async function mount(canvas, useThree=false){
        if(!canvas||scenes.has(canvas))return;
        scenes.set(canvas,true);
        petWalk(canvas.closest('[data-numi-state]'));
        petGreeting(canvas.closest('[data-numi-state]'));
        try {
            if(useThree){
                try{
                    const runtime=await import('./numi-three.js');
                    if(await runtime.mountThree(canvas))return;
                }catch{/* Keep the local fallback if the optional package/model cannot load. */}
            }
            if(!canvas.isConnected||!create(canvas))scenes.delete(canvas);
        }catch{scenes.delete(canvas);canvas.classList.remove('numi-rendered');}
    }
    window.hosvetNumi={mount,preferences,savePreferences};
})();
