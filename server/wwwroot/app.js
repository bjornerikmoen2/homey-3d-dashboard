// The dashboard: what the server says about the devices, shown on the house and in a list. It only ever talks to its own server.
import{Scene}from'./scene.js';import{load}from'./house.js';
const $=s=>document.querySelector(s),root=document.documentElement,el=(tag,props={},...kids)=>{const e=document.createElement(tag);for(const[k,v]of Object.entries(props))if(v!=null&&v!==false)k==='on'?Object.entries(v).forEach(([n,f])=>e.addEventListener(n,f)):k in e&&k!=='style'?e[k]=v:e.setAttribute(k,v===true?'':v);e.append(...kids.filter(k=>k!=null&&k!==false));return e};
const svg=s=>{const t=document.createElement('template');t.innerHTML=s;return t.content.firstChild};
const BULB='<svg viewBox="0 0 24 24" fill="currentColor" aria-hidden="true"><path d="M12 2a7 7 0 0 0-4.2 12.6c.7.6 1.2 1.3 1.2 2.1V17h6v-.3c0-.8.5-1.5 1.2-2.1A7 7 0 0 0 12 2zM9.2 18.6h5.6v1.2a2 2 0 0 1-2 2h-1.6a2 2 0 0 1-2-2z"/></svg>',BACK='<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="M15 5l-7 7 7 7"/></svg>';
const PLUG='<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.4" stroke-linecap="round" aria-hidden="true"><path d="M12 3v8M7 6.200a8 8 0 1 0 10 0"/></svg>';
const VACUUM='<svg viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2.200" stroke-linecap="round" aria-hidden="true"><circle cx="12" cy="12" r="9.500"/><path d="M6.200 9.200a6.500 6.500 0 0 1 11.600 0"/><circle cx="12" cy="14" r="2.400" fill="currentColor" stroke="none"/></svg>';
const SKY={auto:['Daylight as it is now','<circle cx="12" cy="12" r="8" fill="none" stroke="currentColor" stroke-width="2"/><path d="M12 4a8 8 0 0 1 0 16z" fill="currentColor"/>'],day:['Always day','<circle cx="12" cy="12" r="4.6" fill="currentColor"/><path d="M12 2v3M12 19v3M2 12h3M19 12h3M5 5l2 2M17 17l2 2M19 5l-2 2M7 17l-2 2" stroke="currentColor" stroke-width="2" stroke-linecap="round"/>'],night:['Always night','<path d="M20 14.5A8.5 8.5 0 0 1 9.500 4a8.500 8.500 0 1 0 10.500 10.500z" fill="currentColor"/>']};
// the house: shapes, rooms, doors and views all come from its file, so that the same page can show any house
const house=await load('house.glb').catch(e=>{$('#panel').append(el('p',{className:'say'},'The house can\u2019t be shown: '+e.message+'.'));throw e}),{views}=house,rooms=new Map(house.rooms.map(r=>[r.id,r])),inside=Object.keys(views).filter(v=>v!=='out');
let devices=new Map(),energy=null,more={},kind='',view=localStorage.view in views?localStorage.view:house.start??'out',room=null,sky=localStorage.sky in SKY?localStorage.sky:'auto',ready=false;
let scene;try{scene=new Scene($('#view'),house)}catch(e){$('#view').replaceWith(el('p',{className:'say'},'This browser can\u2019t draw the house, but the list works.'));console.warn(e)}
if(scene)scene.back=[20,36,44];

// ---------------------------------------------------------------- what a device says
const num=(n,d=0)=>n.toLocaleString('en-GB',{minimumFractionDigits:d,maximumFractionDigits:d}).replace('-','\u2212'),deg=t=>num(t,1)+'°',watt=w=>Math.abs(w)>=1000?num(w/1000,1)+' kW':num(w)+' W';
// a lamp gives light, and is counted as one. What else may be switched, such as a TV, has a button too, but "Turn off 3 lights" leaves it alone
const mayTurn=d=>d.may.includes('onoff'),isLamp=d=>d.lamp,hasButton=d=>isLamp(d)||mayTurn(d),isOn=d=>hasButton(d)&&d.ok&&(d.values.onoff??d.values.dim>0)===true,power=d=>isOn(d)?Math.max(.06,d.values.dim??1):0,viewOf=d=>rooms.get(d.room)?.view,all=f=>[...devices.values()].filter(f),lampsOn=(v,r)=>all(d=>isLamp(d)&&isOn(d)&&(!v||viewOf(d)===v)&&(!r||d.room===r));
// out of reach for now: everything when the server or every Homey is gone, otherwise what belongs to the Homey that is gone
let down=false,gone=[];const cut=x=>down||gone.includes(x.of);
const full=d=>rooms.has(d.room)?rooms.get(d.room).name+': '+d.name.toLowerCase():d.zone?d.zone+': '+d.name:d.name;
// a vacuum cleaner goes and charges by itself, so a low battery is nothing to look at
const isVacuum=d=>d.kind==='vacuumcleaner',doing=d=>d.values.vacuumcleaner_state??d.values.vacuum_state;
// its buttons are choices in a small menu at its icon. The icon is filled while it drives around
const hasMenu=d=>d.buttons.length>0&&!hasButton(d),drives=d=>d.ok&&/^(clean|spot|quick|train|manual|dock(ing)?$)/.test(doing(d)??'');
const lowBattery=d=>!isVacuum(d)&&(d.values.measure_battery<20||d.values.alarm_battery===true),battery=d=>typeof d.values.measure_battery==='number'?'Battery '+num(d.values.measure_battery)+'\u00a0%':'Low battery';
// solar panels and batteries that deliver power say so with a number below zero
const usage=w=>Math.abs(w)<2?'Off':w<0?'Delivers '+watt(-w):watt(w);
// [text, does it need a look?]
function says(d){const v=d.values,t=[];let bad=false;if(!d.ok)return['Doesn\u2019t answer',true];
  if(isVacuum(d)){const s=doing(d);if(s)t.push(d.words?.[s]??s.replaceAll('_',' '));if('measure_battery'in v)t.push(battery(d).toLowerCase())}
  if('alarm_contact'in v){t.push(v.alarm_contact?'Open':'Closed');bad||=v.alarm_contact}if('locked'in v){t.push(v.locked?'Locked':'Unlocked');bad||=!v.locked}
  if('alarm_smoke'in v){t.push(v.alarm_smoke?'Smoke!':'No smoke');bad||=v.alarm_smoke}if('alarm_water'in v){t.push(v.alarm_water?'Water!':'Dry');bad||=v.alarm_water}if('alarm_motion'in v)t.push(v.alarm_motion?'Somebody is there':'Quiet');
  if('measure_temperature'in v)t.push(deg(v.measure_temperature));if('target_temperature'in v)t.push('set to '+deg(v.target_temperature));if('measure_humidity'in v)t.push(num(v.measure_humidity)+'\u00a0% humidity');
  if('measure_power'in v)t.push(usage(v.measure_power));if(!t.length&&'onoff'in v)t.push(v.onoff?'On':'Off');if(lowBattery(d)){t.push(battery(d).toLowerCase());bad=true}return[t.join(', ')||'No readings',bad]}
// only what is wrong, in a few words
const why=d=>!d.ok?'Doesn\u2019t answer':d.values.alarm_smoke?'Smoke!':d.values.alarm_water?'Water!':battery(d);
const urgent=d=>d.values.alarm_smoke||d.values.alarm_water,needsLook=d=>!d.ok||urgent(d)||lowBattery(d);
const reading=(r,cap)=>all(d=>d.room===r&&d.ok&&typeof d.values[cap]==='number'&&!['freezer','fridge'].includes(d.kind)).sort((a,b)=>(b.kind==='sensor')-(a.kind==='sensor'))[0]?.values[cap];
const opened=(v,r)=>all(d=>d.ok&&d.values.alarm_contact&&(!v||viewOf(d)===v)&&(!r||d.room===r));
const lights=n=>n===0?'No lights on':n===1?'1 light on':n+' lights on';

// ---------------------------------------------------------------- switching
let noteTimer;const note=(t,ms=5000)=>{const n=$('#note');n.textContent=t;n.hidden=false;clearTimeout(noteTimer);noteTimer=setTimeout(()=>n.hidden=true,ms)};$('#note').onclick=e=>e.currentTarget.hidden=true;     // it may cover what is to be pressed next
const asked=new Map();     // what this page has just asked for, so that an older message can't make a slider jump back
// null when it is done, otherwise what is wrong, in words
const ask=async(what,body)=>{try{const r=await fetch('api/'+what,{method:'POST',headers:{'Content-Type':'application/json'},body:JSON.stringify(body)});return r.ok?null:(await r.json().catch(()=>null))?.wrong??'That didn\u2019t work.'}catch{return'No connection to the house.'}};
async function set(d,cap,value){const was={...d.values},key=d.id+cap;asked.set(key,Date.now());d.values[cap]=value;if(cap==='dim')d.values.onoff=value>0;if(cap==='onoff'&&value&&d.values.dim===0)d.values.dim=1;show(d);
  const wrong=await ask('set',{id:d.id,cap,value});if(!wrong)return true;asked.delete(key);d.values=was;show(d);note(full(d)+'. '+wrong);return false}
// the buttons are made anew when something changes, so which flow has just been started is remembered here
const started=new Set();async function startFlow(f){if(started.has(f.id))return;started.add(f.id);build();const wrong=await ask('start',{id:f.id});note(wrong?f.name+'. '+wrong:f.name+' is started.');setTimeout(()=>{started.delete(f.id);build()},wrong?0:1500)}
// a button on a device: what comes of it is told by the device itself, and that may take a while
const pressed=new Set();async function press(d,b){const key=d.id+' '+b.cap,from=menuOf;if(pressed.has(key))return;pressed.add(key);build();const wrong=await ask('press',{id:d.id,cap:b.cap});if(from===menuOf)menu.close();note(full(d)+'. '+(wrong??b.name+': sent.'));setTimeout(()=>{pressed.delete(key);build()},wrong?0:1500)}
const toggle=d=>!d.ok?note(full(d)+' doesn\u2019t answer.'):mayTurn(d)?set(d,'onoff',!d.values.onoff):note(full(d)+' can only be looked at for now.');
const slide=new Map();     // while a slider moves: at most seven messages a second, and always the last one
function dim(d,v){const s=slide.get(d.id);if(s){s.next=v;d.values.dim=v;d.values.onoff=v>0;show(d);return}slide.set(d.id,{});set(d,'dim',v);setTimeout(()=>{const n=slide.get(d.id)?.next;slide.delete(d.id);if(n!=null)dim(d,n)},140)}
const allOff=list=>Promise.all(list.map(d=>set(d,'onoff',false)));

// ---------------------------------------------------------------- the list
const panel=$('#panel'),parts=new Map(),row=(id,f)=>{const g=parts.get(id);parts.set(id,g?()=>{g();f()}:f)};     // device -> how to bring its rows up to date; it can be in the list twice
const offButton=on=>{const list=on.filter(d=>mayTurn(d)&&!cut(d));return list.length>1&&el('button',{className:'off',type:'button',on:{click:()=>allOff(list)}},`Turn off ${list.length} lights`)};
// a lamp, or something else with a button
function switchRow(d){const state=el('span'),sw=el('button',{className:'switch',type:'button',role:'switch',on:{click:()=>toggle(d)}},el('i',{},svg(isLamp(d)?BULB:PLUG)),el('b',{},d.name),state),li=el('li',{className:isLamp(d)?'light':'light plug'},sw);let r;
  if(d.may.includes('dim')){r=el('input',{type:'range',min:0,max:100,step:1,id:'dim-'+d.id,'aria-label':d.name+', brightness',on:{input:()=>dim(d,r.value/100)}});li.append(r)}
  row(d.id,()=>{const on=isOn(d);li.classList.toggle('on',on);sw.setAttribute('aria-checked',on);sw.disabled=!d.ok||!mayTurn(d)||cut(d);state.textContent=!d.ok?'Doesn\u2019t answer':!on?'Off':typeof d.values.dim==='number'?num(d.values.dim*100)+'\u00a0%':'On';if(r){r.disabled=!d.ok||cut(d);if(document.activeElement!==r||!held)r.value=Math.round((d.values.dim??0)*100);r.style.setProperty('--v',r.value+'%')}});return li}
function seeRow(d,name=d.name,short){const s=el('span'),li=el('li',{className:'see'},el('b',{style:'font-weight:500'},name),s);row(d.id,()=>{const[t,bad]=short?[short(d),true]:says(d);s.textContent=t;s.className=bad?'bad':''});return li}
// something with choices: the row looks like a lamp's, and opens the menu
function menuRow(d){
  const state=el('span'),open=el('button',{className:'switch choose',type:'button','aria-haspopup':'dialog','data-menu':d.id,on:{click:()=>showMenu(d,true)}},el('i',{},svg(VACUUM)),el('b',{},d.name),state,svg(BACK)),li=el('li',{className:'light plug'},open);
  row(d.id,()=>{li.classList.toggle('on',drives(d));open.disabled=!d.ok||cut(d);state.textContent=says(d)[0]});
  return li;
}
const rowOf=d=>hasButton(d)?switchRow(d):hasMenu(d)?menuRow(d):seeRow(d);
const go=(name,mid,n,click,warn)=>el('li',{},el('button',{className:'go',type:'button',on:{click}},el('b',{},name),el('span',{},mid??''),n?el('span',{className:'lit','aria-label':lights(n)},String(n)):el('span'),warn&&el('span',{className:'warn'},warn)));
function build(){const top=panel.scrollTop,key=view+'/'+(room?.id??''),same=panel.dataset.key===key;panel.dataset.key=key;parts.clear();const out=[];
  if(room){const mine=all(d=>d.room===room.id),lamps=mine.filter(isLamp),rest=mine.filter(d=>!isLamp(d)),t=reading(room.id,'measure_temperature'),h=reading(room.id,'measure_humidity');
    out.push(el('div',{className:'top'},el('button',{className:'back',type:'button','aria-label':'Back to '+views[view].name,on:{click:()=>pick(null)}},svg(BACK)),el('h1',{},room.name)));
    if(t!=null||h!=null)out.push(el('dl',{className:'air'},t!=null&&el('div',{},el('dt',{},'Temperature'),el('dd',{},deg(t))),h!=null&&el('div',{},el('dt',{},'Humidity'),el('dd',{},num(h)+'\u00a0%'))));
    if(lamps.length)out.push(el('h2',{},'Lights'),el('ul',{className:'rows two'},...lamps.map(switchRow)),offButton(lampsOn(null,room.id)));if(rest.length)out.push(el('h2',{},'Also here'),el('ul',{className:'rows'},...rest.map(rowOf)));if(!mine.length)out.push(el('p',{className:'sum'},'No devices in this room yet.'))}
  else{const on=lampsOn(view==='out'?null:view),list=house.rooms.filter(r=>r.view===view&&(view!=='out'||all(d=>d.room===r.id).length));
    out.push(el('div',{className:'top'},el('h1',{},views[view].title)),el('p',{className:'sum'},lights(on.length)));
    if(kind==='pretend'&&view==='out')out.push(el('p',{className:'made'},'All devices here are made up. Nothing is connected to a real home, so press anything you like.'));
    const look=view==='out'?all(needsLook):[],open=view==='out'?opened():[];
    if(look.length)out.push(el('h2',{},'Needs a look'),el('ul',{className:'rows'},...look.map(d=>seeRow(d,full(d),why))));
    if(open.length)out.push(el('h2',{},'Open now'),el('ul',{className:'rows'},...open.map(d=>seeRow(d,full(d),()=>'Open'))));
    if(view==='out')out.push(...people()||[],...flows()||[]);
    if(view==='out')out.push(inside.length>0&&el('h2',{},'Indoors'),el('ul',{className:'rows two'},...inside.map(v=>go(views[v].title,'',lampsOn(v).length,()=>goTo(v)))),list.length>0&&el('h2',{},'Outdoors'));
    out.push(el('ul',{className:'rows two'},...list.map(r=>{const t=reading(r.id,'measure_temperature'),w=opened(null,r.id);return go(r.name,t!=null?deg(t):'',lampsOn(null,r.id).length,()=>pick(r),w.length?w.map(d=>d.name+' open').join(', '):null)})),offButton(on));
    const lost=view==='out'?all(d=>!rooms.has(d.room)&&d.id!==thermometer()?.id):[];if(lost.length)out.push(el('h2',{},'Not placed in the house yet'),el('ul',{className:'rows'},...lost.map(rowOf)));
    if(view==='out')out.push(...messages()||[],energy&&electricity())}
  panel.replaceChildren(...out.filter(Boolean));parts.forEach(f=>f());panel.scrollTop=same?top:0;menuOf?.fresh()}
// what isn't about devices: who is home, flows to start, and what Homey has to say. A part that the key may not see is left out.
const of=x=>x.of?` (${x.of})`:'';
const people=()=>more.people?.length&&[el('h2',{},'Who is home'),el('ul',{className:'who'},...more.people.map(p=>el('li',{className:p.home?'in':''},el('b',{},p.name+of(p)),el('span',{},p.home?p.asleep?'Asleep':'Home':'Away'))))];
const flows=()=>more.flows&&[el('h2',{},'Flows'),more.flows.length?el('div',{className:'flows'},...more.flows.map(f=>el('button',{className:'flow',type:'button',disabled:started.has(f.id)||cut(f),on:{click:()=>startFlow(f)}},f.name+of(f)))):el('p',{className:'sum'},'Put a flow in a folder called \u201cDashboard\u201d in the Homey app, and it gets a button here.')];
const when=t=>{const d=new Date(t),at=d.toLocaleTimeString('en-GB',{hour:'2-digit',minute:'2-digit'}),days=Math.round((new Date().setHours(0,0,0,0)-new Date(d).setHours(0,0,0,0))/864e5);return days<=0?at:days===1?'Yesterday '+at:d.toLocaleDateString('en-GB',{day:'numeric',month:'short'})+' '+at};
let allMessages=false;const messages=()=>more.messages?.length&&[el('h2',{},'Messages'),el('ul',{className:'rows'+(allMessages?'':' short')},...more.messages.slice(0,allMessages?30:4).map(m=>el('li',{className:'message'},el('span',{},m.text+of(m)),el('time',{dateTime:m.when},when(m.when))))),(more.messages.length>4||more.messages.some(m=>m.text.length>100))&&el('button',{className:'off',type:'button',on:{click:()=>{allMessages=!allMessages;build()}}},allMessages?'Show less':'Show all '+more.messages.length)];
function electricity(){const e=energy,use=el('div',{className:'watt'},e.now!=null&&el('div',{},el('b',{id:'w-now'},watt(e.now)),el('span',{},'in use now')),e.today!=null&&el('div',{},el('b',{id:'w-day'},num(e.today,1)+' kWh'),el('span',{},'so far today')));if(!e.prices)return el('section',{},el('h2',{},'Electricity'),use);const h=new Date().getHours(),max=Math.max(...e.prices),min=Math.min(...e.prices),two=n=>String(n).padStart(2,'0'),say=el('p',{className:'say'}),tell=i=>say.replaceChildren(el('b',{},`${num(e.prices[i])} øre`),` per kWh ${i===h?'now':`from ${two(i)}:00 to ${two((i+1)%24)}:00`}`+(i===h?`. Lowest ${num(min)}, highest ${num(max)}`:''));tell(h);
  const bars=e.prices.map((p,i)=>el('i',{className:i===h?'now':'',style:`--h:${p/max*100}`,on:{pointerenter:()=>tell(i),pointerdown:()=>tell(i)}}));
  return el('section',{},el('h2',{},'Electricity'),use,say,
    el('div',{id:'price','aria-hidden':'true',on:{pointerleave:()=>tell(h)}},...bars),el('div',{id:'hours','aria-hidden':'true'},...['00','06','12','18','24'].map(t=>el('span',{},t))),
    el('table',{className:'sr'},el('caption',{},'Price of electricity today, øre per kWh'),...e.prices.map((p,i)=>el('tr',{},el('th',{},two(i)+':00'),el('td',{},num(p))))))}

// ---------------------------------------------------------------- the menu with a device's choices, at its icon in the list or on the house
const menu=el('dialog',{id:'menu',on:{click:e=>e.target===menu&&menu.close(),close:()=>{menuOf=null}}});     // a press beside it lands on the dialog itself
document.body.append(menu);
let menuOf=null;     // whose choices are shown: how to bring them up to date, and where its icon is
function showMenu(d,inList){
  if(!d.ok)return note(full(d)+' doesn\u2019t answer.');
  const state=el('p'),choices=d.buttons.map(b=>el('button',{type:'button',on:{click:()=>press(d,b)}},b.name));
  menuOf={
    inList,
    icon:()=>inList?panel.querySelector(`[data-menu="${CSS.escape(d.id)}"] i`):placed.find(m=>m.id===d.id)?.e,
    fresh(){
      const now=devices.get(d.id);if(!now||!hasMenu(now))return menu.close();
      state.textContent=says(now)[0];
      choices.forEach((c,i)=>c.disabled=!now.ok||cut(now)||pressed.has(d.id+' '+d.buttons[i].cap));
      if(inList)placeMenu();
    }};
  menu.setAttribute('aria-label',full(d));
  menu.replaceChildren(el('div',{},el('h2',{tabIndex:-1,autofocus:true},d.name),state,...choices));
  menu.showModal();menuOf.fresh();placeMenu();
}
// under the icon, or over it when there is no room, and always inside the screen
function placeMenu(){
  const at=menuOf?.icon()?.getBoundingClientRect();if(!at?.width)return;
  const w=menu.offsetWidth,h=menu.offsetHeight,under=at.bottom+10,over=at.top-10-h,inside=(v,size,all)=>Math.max(12,Math.min(all-size-12,v));
  menu.style.left=inside(menuOf.inList?at.left:at.left+at.width/2-w/2,w,innerWidth)+'px';
  menu.style.top=inside(under+h>innerHeight-12&&over>=12?over:under,h,innerHeight)+'px';
}

// ---------------------------------------------------------------- on the house
const marks=$('#marks');let placed=[];
const spot=(d,i,n)=>{if(d.at)return d.at;const r=rooms.get(d.room);const a=i/Math.max(1,n)*6.28;return[r.at[0]+Math.cos(a)*.7,r.at[1]+Math.sin(a)*.7,r.z+(isVacuum(d)?.1:1.2)]};
const leaf=id=>house.doors.find(m=>m.id===id),middle=m=>[m.at[0]+Math.cos(m.a)*m.w/2,m.at[1]+Math.sin(m.a)*m.w/2,Math.min((m.z[0]+m.z[1])/2,m.z[0]+1)];
function mark(){placed=[];const out=[];if(!scene)return;
  const here=house.rooms.filter(r=>r.view===view);
  for(const r of here){const mine=all(d=>d.room===r.id),bare=mine.filter(d=>!d.at);
    for(const d of mine.filter(hasButton)){const b=el('button',{className:isLamp(d)?'lamp':'lamp plug',type:'button',on:{click:()=>toggle(d)}},svg(isLamp(d)?BULB:PLUG));const f=()=>{b.disabled=cut(d);b.classList.toggle('on',isOn(d));b.classList.toggle('gone',!d.ok);b.style.setProperty('--p',power(d));b.setAttribute('aria-pressed',isOn(d));b.setAttribute('aria-label',full(d))};f();out.push(b);placed.push({e:b,p:spot(d,bare.indexOf(d),bare.length),lamp:true,f,id:d.id})}
    for(const d of mine.filter(hasMenu)){
      const b=el('button',{className:'lamp plug',type:'button','aria-haspopup':'dialog',on:{click:()=>showMenu(d)}},svg(VACUUM));
      const f=()=>{b.disabled=cut(d);b.classList.toggle('on',drives(d));b.classList.toggle('gone',!d.ok);b.setAttribute('aria-label',full(d)+'. '+says(d)[0])};
      f();out.push(b);placed.push({e:b,p:spot(d,bare.indexOf(d),bare.length),lamp:true,f,id:d.id})}
    for(const d of mine){if(d.opens&&d.ok&&d.values.alarm_contact&&leaf(d.opens)){const e=el('div',{className:'thing open'},d.name+' open');out.push(e);placed.push({e,p:middle(leaf(d.opens))})}else if(room===r&&d.at&&!hasButton(d)&&!hasMenu(d)){const e=el('div',{className:'thing'},d.name);out.push(e);placed.push({e,p:d.at})}}
    if(!room&&(view!=='out'||mine.length)){const t=reading(r.id,'measure_temperature'),e=el('button',{className:'tag'+(mine.some(d=>d.values.alarm_motion)?' moving':''),type:'button',on:{click:()=>pick(r)}},el('b',{},r.name),t!=null&&el('span',{},deg(t)));out.push(e);placed.push({e,p:[...r.at,r.z+.1],tag:true})}}
  marks.replaceChildren(...out);for(const m of placed){m.w=m.e.offsetWidth;m.h=m.e.offsetHeight}scene.dirty=true}
const AROUND=[[0,0]];for(const d of[14,28,42,56])for(let i=0;i<8;i++)AROUND.push([Math.sin(i*Math.PI/4)*d*1.3,Math.cos(i*Math.PI/4)*d]);
// called after every drawing: lamps stay where they are, but step apart when they would cover each other; names step aside for them
function put(){const taken=[],lamps=placed.filter(m=>m.lamp);for(const m of lamps)m.s=scene.project(m.p);
  for(let n=0;n<8;n++)for(let i=0;i<lamps.length;i++)for(let j=0;j<i;j++){const a=lamps[i],b=lamps[j];if(!a.s||!b.s)continue;let x=a.s[0]-b.s[0],y=a.s[1]-b.s[1],d=Math.hypot(x,y);const far=(a.w+b.w)/2+3;if(d>=far)continue;if(d<1){x=1;y=0;d=1}const k=(far-d)/2/d;a.s=[a.s[0]+x*k,a.s[1]+y*k];b.s=[b.s[0]-x*k,b.s[1]-y*k]}
  const hits=(x,y,m)=>taken.some(t=>Math.abs(t.x-x)<(t.w+m.w)/2+3&&Math.abs(t.y-y)<(t.h+m.h)/2+2);
  for(const m of[...placed].sort((a,b)=>!!b.lamp-!!a.lamp||!!a.tag-!!b.tag)){const s=m.lamp?m.s:scene.project(m.p);if(!s||s[1]<scene.free.y-4||s[1]>scene.free.y+scene.free.h+40){m.e.style.visibility='hidden';continue}let[x,y]=s;if(!m.lamp){const o=AROUND.find(([a,b])=>!hits(s[0]+a,s[1]+b,m));if(!o&&m.tag){m.e.style.visibility='hidden';continue}x+=o?.[0]??0;y+=o?.[1]??0}
    if(m.tag){const f=scene.free;if(y>f.y+f.h-m.h/2){m.e.style.visibility='hidden';continue}x=Math.max(f.x+m.w/2+4,Math.min(f.x+f.w-m.w/2-4,x))}taken.push({x,y,w:m.w,h:m.h});m.e.style.visibility='';m.e.style.transform=`translate(${(x-m.w/2).toFixed(1)}px,${(y-m.h/2).toFixed(1)}px)`}
  if(menuOf&&!menuOf.inList)placeMenu()}
function lampsIn(){scene?.setLamps(all(d=>isLamp(d)&&rooms.has(d.room)).map(d=>{const r=rooms.get(d.room),bare=all(x=>x.room===d.room&&!x.at),p=spot(d,bare.indexOf(d),bare.length);return{id:d.id,x:p[0],y:p[1],level:views[r.view].light,room:r,power:power(d)}}))}

// ---------------------------------------------------------------- keeping everything up to date
// the one outside: named in the layout, or else a device without a room that is called so. Whole words only, or a sensor in the router cabinet would do
let outside=null;const measures=d=>typeof d?.values.measure_temperature==='number';
function thermometer(){if(outside){const d=devices.get(outside);return measures(d)?d:undefined}return all(d=>!rooms.has(d.room)&&measures(d)&&/\b(outside|outdoors?)\b/i.test(d.name+' '+d.zone))[0]}
function head(){const t=thermometer();$('#out').textContent=t?deg(t.values.measure_temperature):'–';$('#power').textContent=energy?.now!=null?watt(energy.now):'–';for(const b of $('#views').querySelectorAll('li'))b.classList.toggle('lit',lampsOn(b.dataset.v==='out'?null:b.dataset.v).length>0)}
// a finger or the mouse holds a slider: the list must not be made anew under it (":active" doesn't tell for a finger that has moved)
let held=false;panel.addEventListener('pointerdown',e=>{held=e.target.type==='range'});for(const n of['pointerup','pointercancel','blur'])addEventListener(n,()=>held=false);
let later;const soon=()=>{later??=setTimeout(()=>{later=null;if(slide.size||held)return soon();build();mark();head()},60)};
// one device changed: its own row and lamp at once, everything that counts or sums up a moment later
function show(d){parts.get(d.id)?.();placed.find(m=>m.id===d.id)?.f();scene?.power(d.id,power(d));if(d.opens)scene?.setOpen(d.opens,!!d.values.alarm_contact);if(scene)scene.dirty=true;soon()}
function everything(){lampsIn();if(scene)for(const d of devices.values())if(d.opens)scene.setOpen(d.opens,!!d.values.alarm_contact);build();mark();head()}
function pick(r){room=r;scene?.show(view,r);build();mark();if(!r)panel.scrollTop=0}
function goTo(v){view=v;room=null;localStorage.view=v;for(const b of $('#views').querySelectorAll('button'))b.parentNode.dataset.v===v?b.setAttribute('aria-current','true'):b.removeAttribute('aria-current');const turned=scene&&scene.view!==v;scene?.show(v,null,turned);build();mark()}
// a small section through the house, with this part of it filled in when a light is on there. The drawing comes from the house file, so it is only used as the line of a path
const NS='http://www.w3.org/2000/svg',section=d=>{const s=document.createElementNS(NS,'svg');s.setAttribute('viewBox','0 0 44 34');s.setAttribute('aria-hidden','true');for(const[c,l]of[['f',d],['o',house.icon]]){const p=document.createElementNS(NS,'path');p.setAttribute('class',c);p.setAttribute('d',l);s.append(p)}return s};
$('#views').append(el('ul',{},...Object.values(views).map(({id,name,icon})=>el('li',{'data-v':id},el('button',{type:'button',on:{click:()=>goTo(id)}},icon&&house.icon&&section(icon),name)))));

let homes=1;
// server: is the server itself out of reach? names: the Homeys that it has no connection to
function lost(server,names=[]){
  const all=server||names.length>=homes,changed=all!==down||names.join()!==gone.join();
  down=all;gone=names;
  document.body.classList.toggle('lost',down);
  $('#lost').hidden=!down&&!names.length;
  $('#lost').textContent=`No connection to ${down?'the house':names.join(' and ')}. Trying again\u2026`;
  if(changed&&ready)soon();
}
// The browser connects again by itself when the line breaks, but gives up for good after an answer such as 502 from a proxy.
// And a line that has been silent for long may be dead without anybody knowing. In both cases a new one is made, and it begins with everything.
const SILENT=45000,LATER=5000;
function live(){
  const s=new EventSource('api/live');let quiet;
  const again=ms=>{clearTimeout(quiet);s.close();setTimeout(live,ms)};
  const alive=()=>{clearTimeout(quiet);quiet=setTimeout(()=>{lost(true);again(0)},SILENT)};
  const hear=(kind,f)=>s.addEventListener(kind,e=>{alive();f(JSON.parse(e.data))});
  alive();
  hear('home',h=>{
    homes=h.homes;lost(false,h.lost);
    kind=h.kind;energy=h.energy;more=h.more;outside=h.outside;devices=new Map(h.devices.map(d=>[d.id,d]));
    $('#pretend').hidden=kind!=='pretend';everything();
    if(!ready){ready=true;goTo(view)}
  });
  hear('change',c=>{
    const d=devices.get(c.id);
    if(!d||Date.now()-(asked.get(c.id+c.cap)??0)<900||slide.has(c.id)&&c.cap!=='measure_power')return;
    if(c.cap==='available')d.ok=c.value;else if(c.value==null)delete d.values[c.cap];else d.values[c.cap]=c.value;
    show(d);
  });
  hear('energy',e=>{
    energy=e;head();const now=$('#w-now'),day=$('#w-day');
    if(now&&energy?.now!=null)now.textContent=watt(energy.now);
    if(day&&energy?.today!=null)day.textContent=num(energy.today,1)+' kWh';
  });
  // a new message is also said aloud for a while, whatever is on the screen
  hear('more',m=>{
    const had=!!more.messages,old=new Set(more.messages?.map(m=>m.id));more=m;soon();
    const news=had&&more.messages?.find(m=>!old.has(m.id)&&Date.now()-new Date(m.when)<120000);
    if(news&&!started.size)note(news.text+of(news),12000);
  });
  hear('lost',l=>lost(false,l.lost));
  hear('still',()=>{});     // nothing new, but the line is alive
  s.onerror=()=>{lost(true);if(s.readyState===EventSource.CLOSED)again(LATER)};
}

// ---------------------------------------------------------------- the light outside
// Height of the sun, roughly; good enough to know day from night. The house file may say where on earth it is, in whole degrees; otherwise it is in southern Norway.
function sun(t=new Date()){const{lat=60,lon=10}=house.sun,day=(t-Date.UTC(t.getUTCFullYear(),0,0))/864e5,hour=t.getUTCHours()+t.getUTCMinutes()/60+lon/15,r=Math.PI/180,tilt=-23.44*Math.cos(2*Math.PI*(day+10)/365.25)*r;return Math.asin(Math.sin(lat*r)*Math.sin(tilt)+Math.cos(lat*r)*Math.cos(tilt)*Math.cos((hour-12)*15*r))/r}
function light(){const d=sky==='day'?1:sky==='night'?0:Math.min(1,Math.max(0,(sun()+5)/9)),bright=d>.45;root.classList.toggle('day',bright);const b=$('#sky');b.replaceChildren(svg(`<svg viewBox="0 0 24 24" aria-hidden="true">${SKY[sky][1]}</svg>`));b.title=SKY[sky][0];b.setAttribute('aria-label','Light outside: '+SKY[sky][0]);
  if(scene){const back=getComputedStyle(root).getPropertyValue('--bg').trim();scene.back=[1,3,5].map(i=>parseInt(back.slice(i,i+2),16));document.querySelector('meta[name=theme-color]').content=back;const to=bright?Math.max(.55,d):Math.min(.3,d);if(!ready)scene.day=to;scene.sunTo=to;scene.dirty=true}}
$('#sky').onclick=()=>{sky={auto:'day',day:'night',night:'auto'}[sky];localStorage.sky=sky;light();note(SKY[sky][0])};
function clock(){const t=new Date();$('#clock').textContent=t.toLocaleTimeString('en-GB',{hour:'2-digit',minute:'2-digit'});$('#date').textContent=t.toLocaleDateString('en-GB',{weekday:'long',day:'numeric',month:'long'})}
clock();light();setInterval(clock,5000);setInterval(light,60000);

// ---------------------------------------------------------------- size, fingers, mouse
function size(){const W=innerWidth,H=innerHeight,tall=H>W;if(tall)root.style.setProperty('--sheet',Math.round(W<700?Math.max(250,H*.42):Math.max(320,H*.36))+'px');if(!scene)return;const css=getComputedStyle(root),px=k=>parseFloat(css.getPropertyValue(k))||0,header=px('--head');
  scene.free=tall?{x:0,y:header,w:W,h:H-header-px('--foot')-px('--sheet')}:{x:0,y:header,w:W-px('--side'),h:H-header-(H<=480?54:96)};if(!scene.moved)scene.show(view,room,true);scene.dirty=true}
addEventListener('resize',size);size();if(scene)scene.after=put;
const cv=$('#view'),fingers=new Map();let apart=0,start=null;let idle;
const rest=()=>{clearTimeout(idle);idle=setTimeout(()=>{menu.close();if(scene?.moved)scene.show(view,room)},90000)};addEventListener('pointerdown',rest);     // on a wall: the view goes back by itself after a minute and a half
if(scene){cv.oncontextmenu=e=>e.preventDefault();
  cv.onpointerdown=e=>{cv.setPointerCapture(e.pointerId);fingers.set(e.pointerId,[e.clientX,e.clientY]);apart=0;start=fingers.size===1?[e.clientX,e.clientY,e.timeStamp]:null};
  cv.onpointermove=e=>{const o=fingers.get(e.pointerId);if(!o)return;const dx=e.clientX-o[0],dy=e.clientY-o[1];if(start&&Math.hypot(e.clientX-start[0],e.clientY-start[1])<8)return;start=null;fingers.set(e.pointerId,[e.clientX,e.clientY]);
    if(fingers.size===2){const[a,b]=[...fingers.values()],d=Math.hypot(a[0]-b[0],a[1]-b[1]);if(apart)scene.zoom(apart/d);apart=d;scene.pan(dx/2,dy/2)}else if(fingers.size===1)e.buttons&2||e.shiftKey?scene.pan(dx,dy):scene.turn(dx,dy)};
  cv.onpointerup=e=>{fingers.delete(e.pointerId);apart=0;if(start&&e.timeStamp-start[2]<600){const p=scene.pick(e.clientX,e.clientY);if(p?.view)goTo(p.view);else if(p?.room){if(p.room!==room)pick(p.room)}else if(room)pick(null)}start=null};cv.onpointercancel=e=>{fingers.delete(e.pointerId);start=null};
  cv.addEventListener('wheel',e=>{e.preventDefault();scene.zoom(Math.exp(e.deltaY*.001));rest()},{passive:false})}
addEventListener('keydown',e=>{if(e.key==='Escape'&&room&&!menu.open)pick(null)});
live();
window.__dash={scene,get devices(){return devices},get view(){return view},get room(){return room?.id},goTo,pick:id=>pick(rooms.get(id)??null)};     // for the tests
