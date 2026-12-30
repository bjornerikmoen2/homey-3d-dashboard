// Reads the house file: a GLB (glTF 2.0) with rooms, doors and views as custom properties. HOUSE.md in the project says what they mean.
// Here everything is in metres with x = east, y = north, z = up, as in Blender. In the file itself y is up; that is turned here.
import{inside}from'./light.js';
const CELL=.1,EDGE=8,deg=Math.PI/180;     // squares of the light map, and how far light reaches past the outermost room
export async function load(url){const r=await fetch(url);if(!r.ok)throw Error(`it isn\u2019t there (${r.status})`);return read(await r.arrayBuffer())}

const times=(a,b)=>{const m=[];for(let c=0;c<4;c++)for(let r=0;r<4;r++)m.push(a[r]*b[c*4]+a[4+r]*b[c*4+1]+a[8+r]*b[c*4+2]+a[12+r]*b[c*4+3]);return m};
function place(n){if(n.matrix)return n.matrix;const[x,y,z,w]=n.rotation??[0,0,0,1],[a,b,c]=n.scale??[1,1,1],[p,q,r]=n.translation??[0,0,0];
  return[(1-2*(y*y+z*z))*a,2*(x*y+z*w)*a,2*(x*z-y*w)*a,0,2*(x*y-z*w)*b,(1-2*(x*x+z*z))*b,2*(y*z+x*w)*b,0,2*(x*z+y*w)*c,2*(y*z-x*w)*c,(1-2*(x*x+y*y))*c,0,p,q,r,1]}
// a mirrored object (a scale below zero): its triangles come out inside out, and must be turned back
const mirrored=M=>M[0]*(M[5]*M[10]-M[6]*M[9])-M[4]*(M[1]*M[10]-M[2]*M[9])+M[8]*(M[1]*M[6]-M[2]*M[5])<0;
const tenth=v=>Math.round(v*1e4)/1e4;     // to a tenth of a millimetre, or 0.99 would come back as 0.99000001
const say=v=>typeof v==='string'&&/^\s*[[{]/.test(v)?JSON.parse(v):v;     // Blender's custom properties can't hold lists of lists: there they are written as text
const tint=m=>{const c=m?.pbrMetallicRoughness?.baseColorFactor??[1,1,1,1];return{rgb:c.slice(0,3).map(v=>Math.round((v<=.0031308?v*12.92:1.055*v**(1/2.4)-.055)*255)),glass:c[3]<.99&&m?.alphaMode==='BLEND'}};
const TYPE={5120:['getInt8',1],5121:['getUint8',1],5122:['getInt16',2],5123:['getUint16',2],5125:['getUint32',4],5126:['getFloat32',4]};

export function read(file){
  const d=new DataView(file);if(file.byteLength<20||d.getUint32(0,true)!==0x46546c67)throw Error('it isn\u2019t a GLB file');if(d.getUint32(4,true)!==2)throw Error('it isn\u2019t glTF version 2');
  let J,bin=0;for(let at=12;at+8<=file.byteLength;){const n=d.getUint32(at,true),t=d.getUint32(at+4,true);if(t===0x4e4f534a)J=JSON.parse(new TextDecoder().decode(new Uint8Array(file,at+8,n)));else if(t===0x004e4942)bin=at+8;at+=8+n}
  if(!J?.nodes)throw Error('there is nothing in it');if(J.extensionsRequired?.length)throw Error('it needs '+J.extensionsRequired.join(', ')+'. Export it without compression');
  const numbers=(i,size)=>{const a=J.accessors[i],v=J.bufferViews[a.bufferView],[get,bytes]=TYPE[a.componentType],step=v.byteStride??size*bytes,from=bin+(v.byteOffset??0)+(a.byteOffset??0),out=[];for(let k=0;k<a.count;k++){const p=[];for(let c=0;c<size;c++)p.push(d[get](from+k*step+c*bytes,true));out.push(p)}return out};
  const sets={},rooms=[],doors=[],solid={},scene=J.scenes?.[J.scene??0]??{nodes:J.nodes.map((_,i)=>i)};
  // what a node says goes for everything under it, until another node says something else
  const walk=(i,M,to)=>{const n=J.nodes[i],x=n.extras??{};M=times(M,place(n));const[second,third]=mirrored(M)?[2,1]:[1,2];
    if(x.part!=null)to={part:sets[x.part]??=[[],[]],view:x.view??to.view};
    else if(x.room!=null)rooms.push(to={room:true,id:n.name,name:String(x.room),view:x.view??to.view,label:say(x.label),T:[]});
    else if(x.door!=null)doors.push(to={door:true,id:n.name,kind:x.door,view:x.view??to.view,turn:+(x.turn??90),now:!!x.open,at:[M[12],-M[14]],a:Math.atan2(-M[2],M[0]),T:[]});
    else if(x.solid!=null)to={solid:solid[x.solid]??=[],view:to.view};else if(x.view!=null)to={...to,view:x.view};
    if(n.mesh!=null)for(const p of J.meshes[n.mesh].primitives){if((p.mode??4)!==4)continue;const c=tint(J.materials?.[p.material]),P=numbers(p.attributes.POSITION,3).map(([a,b,c])=>[M[0]*a+M[4]*b+M[8]*c+M[12],-(M[2]*a+M[6]*b+M[10]*c+M[14]),M[1]*a+M[5]*b+M[9]*c+M[13]].map(tenth)),I=p.indices!=null?numbers(p.indices,1).flat():P.map((_,k)=>k);
      for(let k=0;k+2<I.length;k+=3){const t=[P[I[k]],P[I[k+second]],P[I[k+third]]];if(to.part)to.part[+c.glass].push([...t,c.rgb]);else if(to.solid)to.solid.push(t);else to.T?.push([...t,c.rgb,c.glass])}}
    for(const k of n.children??[])walk(k,M,to)};
  for(const i of scene.nodes??[])walk(i,[1,0,0,0,0,1,0,0,0,0,1,0,0,0,0,1],{});
  for(const r of rooms){r.P=outline(r.T);if(r.P.length<3)throw Error(`the room "${r.id}" has no floor`);const xs=r.P.map(p=>p[0]),ys=r.P.map(p=>p[1]);r.z=r.T[0][0][2];r.at=r.label??[(Math.min(...xs)+Math.max(...xs))/2,(Math.min(...ys)+Math.max(...ys))/2].map(tenth)}
  // a door in its own directions: along the leaf from the hinge, through it, and up
  for(const o of doors){const c=Math.cos(o.a),k=Math.sin(o.a);o.T=o.T.map(([a,b,e,rgb,glass])=>[...[a,b,e].map(p=>{const x=p[0]-o.at[0],y=p[1]-o.at[1];return[c*x+k*y,c*y-k*x,p[2]]}),rgb,glass]);const P=o.T.flatMap(t=>t.slice(0,3));if(!P.length)throw Error(`the door "${o.id}" has no shape`);o.w=Math.max(...P.map(p=>p[0]));o.z=[Math.min(...P.map(p=>p[2])),Math.max(...P.map(p=>p[2]))];o.glass=o.T.some(t=>t[4]);pieces(o.T)}
  const about=Object.fromEntries(Object.entries(scene.extras??{}).map(([k,v])=>[k,say(v)])),views=look(about,sets,rooms);
  for(const[what,list]of[['room',rooms],['door',doors]])for(const x of list)if(!views[x.view])throw Error(`the ${what} "${x.id}" is in the view "${x.view}", and there is no such view`);
  const levels=about.levels??{};for(const l of Object.values(views).flatMap(v=>[v.light,...v.parts.map(p=>p[1])]))if(levels[l]==null){const z=rooms.filter(r=>r.view!=='out'&&views[r.view].light===l).map(r=>r.z);levels[l]=z.length?Math.min(...z):0}     // the height of its floor
  return{sets,rooms,doors,views,levels,grid:map(rooms,solid,levels),icon:about.icon,start:views[about.start]?about.start:Object.keys(views).find(k=>k!=='out'),sun:about.sun??{}}}

// Triangles that touch belong to one solid piece, such as the leaf or a rail across it. Each gets the lowest point of its piece: a piece that begins below the cut is cut off there, one that begins above it isn't drawn
function pieces(T){const up=new Map(),root=k=>{while(up.get(k)!==k)k=up.get(k);return k},low=new Map();for(const t of T){t.key=t.slice(0,3).map(p=>p.map(v=>v.toFixed(4)).join());for(const k of t.key)if(!up.has(k))up.set(k,k);for(const k of t.key)up.set(root(k),root(t.key[0]))}
  for(const t of T){const r=root(t.key[0]);low.set(r,Math.min(low.get(r)??1e9,t[0][2],t[1][2],t[2][2]))}for(const t of T){t.push(low.get(root(t.key[0])));delete t.key}}

// the edge of a flat floor made of triangles: the sides that belong to one triangle only, one after the other
function outline(T){const key=p=>Math.round(p[0]*1000)+','+Math.round(p[1]*1000),next=new Map(),at=new Map(),sides=new Set();
  for(const t of T){const p=t.slice(0,3),k=p.map(key),turn=(p[1][0]-p[0][0])*(p[2][1]-p[0][1])-(p[1][1]-p[0][1])*(p[2][0]-p[0][0]);if(Math.abs(turn)<1e-9)continue;p.forEach((q,i)=>at.set(k[i],[q[0],q[1]]));for(let i=0;i<3;i++)sides.add(turn>0?k[i]+' '+k[(i+1)%3]:k[(i+1)%3]+' '+k[i])}
  for(const s of sides){const[a,b]=s.split(' ');if(!sides.has(b+' '+a))next.set(a,b)}
  let best=[];while(next.size){const out=[];let k=next.keys().next().value;while(next.has(k)){out.push(at.get(k));const n=next.get(k);next.delete(k);k=n}if(out.length>best.length)best=out}return best}

// the views as the file describes them. What it leaves out follows from the rooms, so a simple house needs no description at all
function look(about,sets,rooms){const ids=[...new Set(['out',...rooms.map(r=>r.view).filter(Boolean)])],list=about.views??ids.map(id=>({id})),name=id=>id==='out'?'Home':id[0].toUpperCase()+id.slice(1),views={};
  const around=(R,h)=>{const P=R.flatMap(r=>r.P),z=R.map(r=>r.z);return P.length?[[Math.min(...P.map(p=>p[0]))-1,Math.min(...P.map(p=>p[1]))-1,Math.min(...z)],[Math.max(...P.map(p=>p[0]))+1,Math.max(...P.map(p=>p[1]))+1,Math.max(...z)+h]]:null},of=id=>rooms.filter(r=>r.view===id),high=id=>of(id).some(r=>r.z>-1);
  for(const v of list){const out=v.id==='out',box=v.box??around(out?rooms.filter(r=>r.z>-1):of(v.id),out?3:1.3)??[[-5,-5,0],[5,5,3]],parts=(v.parts??(out?Object.keys(sets).filter(s=>!ids.includes(s)||high(s)):[v.id])).map(p=>typeof p==='string'?{part:p}:p),light=v.light??(out?'ground':v.id);
    for(const p of parts)if(!sets[p.part])throw Error(`the view "${v.id}" shows "${p.part}", and there is no such part`);
    views[v.id]={id:v.id,name:v.name??name(v.id),title:v.title??(out?'The whole place':v.name??name(v.id)),icon:v.icon,light,parts:parts.map(p=>[p.part,p.light??light,p.shade??1]),box,az:(v.turn??(out?-150:-100))*deg,el:(v.tilt??(out?35:56))*deg,far:v.far??1.3*Math.hypot(box[1][0]-box[0][0],box[1][1]-box[0][1]),full:out,cut:out?99:v.cut??box[1][2],doors:v.doors??(out?ids.filter(high):[v.id]),tap:v.tap??(!out&&!about.views&&high(v.id)?around(of(v.id),2.6):null)}}
  if(!views.out)throw Error('it has no view called "out", the whole place');return views}

// what stops light, seen from above: one byte for each square of 10 cm, for every level
function map(rooms,solid,levels){const P=[...rooms.flatMap(r=>r.P),...Object.values(solid).flat(2)],low=i=>P.reduce((m,p)=>Math.min(m,p[i]),1e9),top=i=>P.reduce((m,p)=>Math.max(m,p[i]),-1e9),x=Math.floor(low(0)-EDGE),y=Math.floor(low(1)-EDGE),nx=Math.round((Math.ceil(top(0)+EDGE)-x)/CELL),ny=Math.round((Math.ceil(top(1)+EDGE)-y)/CELL),out={};
  for(const l of Object.keys(levels)){const m=out[l]=new Uint8Array(nx*ny);for(const t of solid[l]??[]){const T=t.map(p=>[p[0],p[1]]),a=T.map(p=>(p[0]-x)/CELL),b=T.map(p=>(p[1]-y)/CELL);
    for(let j=Math.max(0,Math.floor(Math.min(...b))-1);j<=Math.min(ny-1,Math.max(...b)+1);j++)for(let i=Math.max(0,Math.floor(Math.min(...a))-1);i<=Math.min(nx-1,Math.max(...a)+1);i++){if(m[j*nx+i])continue;
      hit:for(const u of[.1,.5,.9])for(const v of[.1,.5,.9])if(inside(T,x+(i+u)*CELL,y+(j+v)*CELL)){m[j*nx+i]=1;break hit}}}}     // nine points in the square, so that thin walls have no holes
  return{x,y,nx,ny,cell:CELL,solid:out}}
