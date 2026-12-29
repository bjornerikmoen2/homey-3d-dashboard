// Draws the house: WebGL without a library. Everything is drawn only when something changed, so a tablet on the wall can rest.
import{Light,inside}from'./light.js';
const V=`attribute vec3 p;attribute vec3 n;attribute vec4 c;uniform mat4 m;varying vec3 N,P;varying vec4 C;void main(){N=n;P=p;C=c;gl_Position=m*vec4(p,1.);}`;
const F=`precision highp float;varying vec3 N,P;varying vec4 C;uniform sampler2D L;uniform vec4 grid;uniform vec3 sky,sun,dir,warm,far;uniform vec4 lev;uniform vec3 mid;
float light(vec2 q){float v=texture2D(L,(q-grid.xy)*grid.zw).r;return v*v*4.;}
void main(){vec3 n=normalize(N),b=C.rgb*C.rgb,c;float up=1.-smoothstep(lev.y,lev.y+1.6,P.z-lev.x),a=1.;
 if(C.a<.9){float l=light(P.xy-n.xy*.45)*up;c=b*(sky+sun*.5)*.6+warm*min(l,1.4)*.95;a=mix(.3+min(l,.5),1.,lev.w);}
 else{float l=light(P.xy+n.xy*.17)*up*(n.z>.5?1.:.8);if(lev.w>.5&&n.z>.1&&P.z-lev.x>1.5)l=0.;c=b*(sky*(.8+.2*n.z)+sun*max(dot(n,dir),0.)+warm*l*1.5);}
 c*=lev.z;float d=smoothstep(mid.z,mid.z*2.1,distance(P.xy,mid.xy));gl_FragColor=vec4(sqrt(mix(c,far,d)),a);}`;
const sub=(a,b)=>a.map((x,i)=>x-b[i]),dot=(a,b)=>a[0]*b[0]+a[1]*b[1]+a[2]*b[2],cross=(a,b)=>[a[1]*b[2]-a[2]*b[1],a[2]*b[0]-a[0]*b[2],a[0]*b[1]-a[1]*b[0]],unit=a=>{const l=Math.hypot(...a)||1;return a.map(x=>x/l)},mix=(a,b,t)=>a+(b-a)*t;
const FOV=.62;
export class Scene{
  constructor(canvas,house){this.cv=canvas;this.h=house;const gl=this.gl=canvas.getContext('webgl',{antialias:true});if(!gl)throw Error('no WebGL');
    this.light=new Light(house.grid);this.lamps=[];this.open=new Map(house.doors.map(m=>[m.id,m.now]));this.view=house.start;this.day=0;this.free={x:0,y:0,w:innerWidth,h:innerHeight};this.cam=null;this.moved=false;this.dirty=true;this.after=()=>{};
    this.#setup();canvas.addEventListener('webglcontextlost',e=>e.preventDefault());canvas.addEventListener('webglcontextrestored',()=>{this.#setup();this.relight()});
    const tick=t=>{if(this.#step(t)||this.dirty){this.dirty=false;this.#draw()}requestAnimationFrame(tick)};requestAnimationFrame(tick)}
  #setup(){const{gl,h}=this,sh=(t,s)=>{const o=gl.createShader(t);gl.shaderSource(o,s);gl.compileShader(o);if(!gl.getShaderParameter(o,gl.COMPILE_STATUS))throw Error(gl.getShaderInfoLog(o));return o},pr=this.pr=gl.createProgram();
    gl.attachShader(pr,sh(gl.VERTEX_SHADER,V));gl.attachShader(pr,sh(gl.FRAGMENT_SHADER,F));gl.linkProgram(pr);gl.useProgram(pr);this.u={};for(const k of['m','L','grid','sky','sun','dir','warm','far','lev','mid'])this.u[k]=gl.getUniformLocation(pr,k);this.a=['p','n','c'].map(k=>gl.getAttribLocation(pr,k));this.a.forEach(a=>gl.enableVertexAttribArray(a));
    this.sets={};for(const k in h.sets)this.sets[k]=h.sets[k].map((x,i)=>this.#buffer(x,i));
    this.tex={};for(const k in h.grid.solid){const t=this.tex[k]=gl.createTexture();gl.bindTexture(gl.TEXTURE_2D,t);for(const[p,v]of[[gl.TEXTURE_MIN_FILTER,gl.LINEAR],[gl.TEXTURE_MAG_FILTER,gl.LINEAR],[gl.TEXTURE_WRAP_S,gl.CLAMP_TO_EDGE],[gl.TEXTURE_WRAP_T,gl.CLAMP_TO_EDGE]])gl.texParameteri(gl.TEXTURE_2D,p,v);this.#upload(k,new Uint8Array(h.grid.nx*h.grid.ny))}
    this.leaves={};this.doorsMoved()}
  #buffer(tris,glass,old){const{gl}=this,n=tris.length*3,b=new ArrayBuffer(n*20),f=new Float32Array(b),s=new Int8Array(b),u=new Uint8Array(b);let i=0;for(const[a,p,d,c]of tris){const N=unit(cross(sub(p,a),sub(d,a)));for(const v of[a,p,d]){f.set(v,i*5);s.set(N.map(x=>Math.round(x*127)),i*20+12);u.set([...c,glass?100:255],i*20+16);i++}}
    const o=old?.b??gl.createBuffer();gl.bindBuffer(gl.ARRAY_BUFFER,o);gl.bufferData(gl.ARRAY_BUFFER,b,gl.STATIC_DRAW);return{b:o,n}}
  #upload(k,bytes){const{gl}=this,{nx,ny}=this.h.grid;gl.bindTexture(gl.TEXTURE_2D,this.tex[k]);gl.pixelStorei(gl.UNPACK_ALIGNMENT,1);gl.texImage2D(gl.TEXTURE_2D,0,gl.LUMINANCE,nx,ny,0,gl.LUMINANCE,gl.UNSIGNED_BYTE,bytes)}
  // ---- doors and windows
  setOpen(id,open){if(this.open.get(id)===open)return;this.open.set(id,open);const m=this.h.doors.find(m=>m.id===id);if(m)this.doorsMoved(this.h.views[m.view].light)}
  doorsMoved(only){const{views,doors,levels}=this.h;for(const level in levels){if(only&&only!==level)continue;this.light.doors(level,doors.filter(m=>views[m.view].light===level&&!m.glass&&m.kind!=='window'&&!this.open.get(m.id)))}
    for(const[k,v]of Object.entries(views)){const s=[[],[]];for(const m of doors)if(v.doors.includes(m.view))this.#leaf(m,v.cut,s);this.leaves[k]=s.map((x,i)=>this.#buffer(x,i,this.leaves[k]?.[i]))}
    this.relight(only)}
  // a door as it is now, with everything above the cut taken off
  #leaf(m,cut,s){const open=this.open.get(m.id),[z0,z1]=m.z,up=m.kind==='lift'&&open,a=m.a+(open&&!up?m.turn*Math.PI/180:0),c=Math.cos(a),k=Math.sin(a),at=([t,o,z])=>[m.at[0]+c*t-k*o,m.at[1]+k*t+c*o,Math.min(z,cut)];
    if(up){if(z1>cut)return;const f=(...q)=>s[0].push([...q.slice(0,3).map(at),m.T[0][3]],[...[q[0],q[2],q[3]].map(at),m.T[0][3]]),P=[z1-.05,z1].map(z=>[[0,-.9,z],[m.w,-.9,z],[m.w,.9,z],[0,.9,z]]);f(...P[1]);f(...P[0].slice().reverse());for(let i=0;i<4;i++){const j=(i+1)%4;f(P[0][i],P[0][j],P[1][j],P[1][i])}return}     // a garage door lies under the ceiling
    for(const[p,q,r,col,glass,low]of m.T)if(low<cut)s[+glass].push([at(p),at(q),at(r),col])}
  // ---- lamps: [{id,x,y,z,level,room,power}]; power moves softly towards what it should be
  setLamps(list){const was=new Map(this.lamps.map(l=>[l.id,l.now]));this.lamps=list.map(l=>({...l,now:was.get(l.id)??l.power}));this.relight()}
  power(id,p){const l=this.lamps.find(l=>l.id===id);if(l)l.power=p}
  relight(only){for(const k in this.tex)if(!only||only===k)this.#upload(k,this.light.picture(k,this.lamps.filter(l=>l.level===k).map(l=>({x:l.x,y:l.y,room:l.room,power:l.now}))));this.dirty=true}
  // ---- the camera
  #dir(c){return[Math.cos(c.az)*Math.cos(c.el),Math.sin(c.az)*Math.cos(c.el),Math.sin(c.el)]}
  #axes(c){const d=this.#dir(c),f=d.map(x=>-x),s=unit(cross(f,[0,0,1])),u=cross(s,f);return{e:c.t.map((x,i)=>x+d[i]*c.r),f,s,u}}
  // turns and moves the camera so that a box fills the free part of the screen
  #fit([lo,hi],az,el){const c={t:lo.map((x,i)=>(x+hi[i])/2),az,el,r:20},P=[];for(let i=0;i<8;i++)P.push([i&1?hi[0]:lo[0],i&2?hi[1]:lo[1],i&4?hi[2]:lo[2]]);const k=Math.tan(FOV/2),A=this.free.w/this.free.h;
    for(let n=0;n<12;n++){const x=this.#axes(c);let l=9,r=-9,b=9,t=-9;for(const p of P){const q=sub(p,x.e),z=dot(q,x.f),h=dot(q,x.s)/z/k/A,v=dot(q,x.u)/z/k;l=Math.min(l,h);r=Math.max(r,h);b=Math.min(b,v);t=Math.max(t,v)}
      const mx=(l+r)/2*k*A*c.r,my=(b+t)/2*k*c.r;c.t=c.t.map((v,i)=>v+x.s[i]*mx+x.u[i]*my);c.r*=Math.max((r-l)/2,(t-b)/2)/.93}return c}
  show(view,room,jump){this.view=view;this.room=room??null;this.moved=false;const v=this.h.views[view];let box=v.box,el=v.el;if(room){const xs=room.P.map(p=>p[0]),ys=room.P.map(p=>p[1]),m=.7;box=[[Math.min(...xs)-m,Math.min(...ys)-m,room.z],[Math.max(...xs)+m,Math.max(...ys)+m,room.z+1]];el=view==='out'?.75:1.08}
    this.#go(this.#fit(box,v.az,el),jump)}
  #go(to,jump){const still=jump||!this.cam||matchMedia('(prefers-reduced-motion:reduce)').matches;if(still){this.cam=to;this.trip=null}else{const from={...this.cam};from.az+=Math.round((to.az-from.az)/2/Math.PI)*2*Math.PI;this.trip={from,to,t0:performance.now()}}this.dirty=true}
  turn(dx,dy){this.#touched();this.cam.az-=dx*.006;this.cam.el=Math.min(1.5,Math.max(.12,this.cam.el+dy*.005))}
  pan(dx,dy){this.#touched();const c=this.cam,k=c.r*2*Math.tan(FOV/2)/this.free.h,C=Math.cos(c.az),S=Math.sin(c.az),v=dy*k/Math.max(.35,Math.sin(c.el));c.t[0]+=S*dx*k-C*v;c.t[1]+=-C*dx*k-S*v;const[lo,hi]=this.h.views.out.box;for(const i of[0,1])c.t[i]=Math.min(hi[i]+13,Math.max(lo[i]-13,c.t[i]))}
  zoom(k){this.#touched();this.cam.r=Math.min(110,Math.max(4,this.cam.r*k))}
  #touched(){this.trip=null;this.moved=true;this.dirty=true;this.cam={...this.cam,t:[...this.cam.t]}}
  #step(t){let busy=false;if(this.trip){const{from,to,t0}=this.trip,q=Math.min(1,(t-t0)/650),e=q<0?0:q<.5?4*q**3:1-(2-2*q)**3/2;this.cam={t:from.t.map((v,i)=>mix(v,to.t[i],e)),az:mix(from.az,to.az,e),el:mix(from.el,to.el,e),r:from.r*(to.r/from.r)**e};if(q>=1)this.trip=null;busy=true}
    const lit=new Set();for(const l of this.lamps)if(l.now!==l.power){l.now+=(l.power-l.now)*.25;if(Math.abs(l.now-l.power)<.004)l.now=l.power;lit.add(l.level)}for(const k of lit)this.relight(k);
    if(this.sunTo!=null&&this.day!==this.sunTo){this.day+=Math.sign(this.sunTo-this.day)*Math.min(.05,Math.abs(this.sunTo-this.day));busy=true}return busy||lit.size>0}
  #matrix(){const c=this.cam,x=this.#axes(c),W=innerWidth,H=innerHeight,f=this.free,k=1/Math.tan(FOV/2),n=.5,z=400,sx=f.w/W,sy=f.h/H,ox=(f.x+f.w/2)/W*2-1,oy=1-(f.y+f.h/2)/H*2,A=f.w/f.h,row=(a,b)=>[...a.map((v,i)=>v+b[i]),0];
    const R=x.s.map(v=>v*k/A*sx),U=x.u.map(v=>v*k*sy),B=x.f,w=-dot(B,x.e),X=[...R.map((v,i)=>v+B[i]*ox),-dot(R,x.e)+ox*w],Y=[...U.map((v,i)=>v+B[i]*oy),-dot(U,x.e)+oy*w],q=(z+n)/(z-n),Z=[...B.map(v=>v*q),w*q-2*z*n/(z-n)],T=[...B,w];
    this.M=[X,Y,Z,T];const m=[];for(let i=0;i<4;i++)m.push(X[i],Y[i],Z[i],T[i]);return m}
  // where a point of the house is on the screen, in pixels
  project(p){const q=this.M?.map(r=>r[0]*p[0]+r[1]*p[1]+r[2]*p[2]+r[3]);return q&&q[3]>.1?[(q[0]/q[3]+1)/2*innerWidth,(1-q[1]/q[3])/2*innerHeight]:null}
  #ray(px,py){const f=this.free,x=this.#axes(this.cam),k=Math.tan(FOV/2),h=((px-f.x)/f.w*2-1)*k*f.w/f.h,v=(1-(py-f.y)/f.h*2)*k;return{e:x.e,d:unit(x.f.map((w,i)=>w+x.s[i]*h+x.u[i]*v))}}
  // what is under a finger: a room of this view, or (from outside) the building
  pick(px,py){const{e,d}=this.#ray(px,py);if(this.view==='out'){let best=1e9,hit=null;for(const{id,tap}of Object.values(this.h.views)){if(!tap)continue;const[lo,hi]=tap;let a=0,b=1e9;for(let i=0;i<3;i++){const p=(lo[i]-e[i])/d[i],q=(hi[i]-e[i])/d[i];a=Math.max(a,Math.min(p,q));b=Math.min(b,Math.max(p,q))}if(a<b&&a<best){best=a;hit={view:id}}}if(hit)return hit}
    for(const r of this.h.rooms){if(r.view!==this.view||d[2]>=0)continue;const t=(r.z-e[2])/d[2];if(inside(r.P,e[0]+d[0]*t,e[1]+d[1]*t))return{room:r}}return null}
  #draw(){if(!this.cam)return;const{gl,cv,u,h}=this,W=innerWidth,H=innerHeight,r=Math.min(devicePixelRatio||1,2);if(cv.width!==Math.round(W*r)||cv.height!==Math.round(H*r)){cv.width=Math.round(W*r);cv.height=Math.round(H*r)}
    const v=h.views[this.view],t=this.day,mix3=(a,b)=>a.map((x,i)=>mix(x,b[i],t)),far=this.back.map(x=>(x/255)**2);gl.viewport(0,0,cv.width,cv.height);gl.clearColor(...this.back.map(x=>x/255),1);gl.clear(gl.COLOR_BUFFER_BIT|gl.DEPTH_BUFFER_BIT);gl.enable(gl.DEPTH_TEST);gl.useProgram(this.pr);
    const g=h.grid;gl.uniformMatrix4fv(u.m,false,this.#matrix());gl.uniform1i(u.L,0);gl.uniform4f(u.grid,g.x,g.y,1/(g.nx*g.cell),1/(g.ny*g.cell));gl.uniform3f(u.sky,...mix3([.085,.115,.17],[.62,.66,.7]));gl.uniform3f(u.sun,...mix3([.06,.085,.13],[.5,.47,.4]));gl.uniform3f(u.dir,...unit([-.45,-.6,.9]));gl.uniform3f(u.warm,...mix3([1.05,.7,.34],[.5,.36,.18]));gl.uniform3f(u.far,...far);
    const b=v.box;gl.uniform3f(u.mid,(b[0][0]+b[1][0])/2,(b[0][1]+b[1][1])/2,v.far);
    const parts=[...v.parts.map(([s,l,k])=>[this.sets[s],l,k]),[this.leaves[this.view],v.light,1]];
    for(const pass of[0,1]){if(pass){gl.enable(gl.BLEND);gl.blendFunc(gl.SRC_ALPHA,gl.ONE_MINUS_SRC_ALPHA);gl.depthMask(false)}for(const[s,l,k]of parts){const q=s[pass];if(!q.n)continue;gl.bindTexture(gl.TEXTURE_2D,this.tex[l]);gl.uniform4f(u.lev,h.levels[l],2.5,k,v.full?1:0);gl.bindBuffer(gl.ARRAY_BUFFER,q.b);gl.vertexAttribPointer(this.a[0],3,gl.FLOAT,false,20,0);gl.vertexAttribPointer(this.a[1],3,gl.BYTE,true,20,12);gl.vertexAttribPointer(this.a[2],4,gl.UNSIGNED_BYTE,true,20,16);gl.drawArrays(gl.TRIANGLES,0,q.n)}}
    gl.disable(gl.BLEND);gl.depthMask(true);this.after()}
}
