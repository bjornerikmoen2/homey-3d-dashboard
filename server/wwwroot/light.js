// How lamplight spreads, seen from above: one value for each square of 10 cm on every storey. Walls and closed doors stop it, open doorways and windows let it through.
// What a lamp reaches is worked out once (and again when a door moves). Switching and dimming then only adds these pictures up, which takes well under a millisecond.
const REACH=80,FALL=14;     // squares: how far a lamp reaches, and how soon it fades
const inside=(P,x,y)=>{let c=false;for(let i=0,j=P.length-1;i<P.length;j=i++){const[a,b]=P[i],[d,e]=P[j];if((b>y)!==(e>y)&&x<(d-a)*(y-b)/(e-b)+a)c=!c}return c};
export{inside};
export class Light{
  constructor(grid){this.g=grid;this.fixed={...grid.solid};this.solid={...grid.solid};this.cache=new Map()}
  // closed doors: [{at:[x,y], a (the way it points), w}]
  doors(level,list){const{g}=this,s=this.fixed[level].slice();for(const d of list){const c=Math.cos(d.a),k=Math.sin(d.a);for(let t=0;t<=d.w;t+=.05)for(const o of[-.03,.03]){const i=Math.floor((d.at[0]+c*t-k*o-g.x)/g.cell),j=Math.floor((d.at[1]+k*t+c*o-g.y)/g.cell);if(i>=0&&j>=0&&i<g.nx&&j<g.ny)s[j*g.nx+i]=1}}
    this.solid[level]=s;for(const key of this.cache.keys())if(key.startsWith(level+'/'))this.cache.delete(key)}
  reach(level,x,y,room){const key=level+'/'+x+'/'+y+'/'+(room?.id??'');let p=this.cache.get(key);if(!p)this.cache.set(key,p=this.#reach(level,x,y,room));return p}
  #reach(level,x,y,room){
    const{nx,ny,cell}=this.g,s=this.solid[level],cx=(x-this.g.x)/cell,cy=(y-this.g.y)/cell,x0=Math.max(0,Math.floor(cx-REACH)),y0=Math.max(0,Math.floor(cy-REACH)),w=Math.min(nx,Math.ceil(cx+REACH))-x0,h=Math.min(ny,Math.ceil(cy+REACH))-y0;let d=new Float32Array(w*h);
    const poly=room&&room.view!=='out'?room.P:null,area=poly?Math.abs(poly.reduce((t,a,i)=>{const b=poly[(i+1)%poly.length];return t+a[0]*b[1]-b[0]*a[1]},0))/2:0,fill=poly?.5/(1+area/14):0;     // light thrown back by the walls of the lamp's own room
    for(let j=0;j<h;j++)for(let i=0;i<w;i++){const px=x0+i+.5,py=y0+j+.5;if(s[(y0+j)*nx+x0+i])continue;const dx=cx-px,dy=cy-py,r=Math.hypot(dx,dy);if(r>=REACH)continue;
      let open=1;const n=Math.ceil(r*1.3);for(let k=1;k<n;k++){if(r-k/1.3<1.6)break;const q=k/n;if(s[(py+dy*q|0)*nx+(px+dx*q|0)]){open=0;break}}
      let v=0;if(open){const e=1-(r/REACH)**2;v=e*e/(1+(r/FALL)**2)}if(poly&&inside(poly,this.g.x+px*cell,this.g.y+py*cell))v+=fill;d[j*w+i]=v}
    for(let pass=0;pass<2;pass++){const o=new Float32Array(w*h);for(let j=1;j<h-1;j++)for(let i=1;i<w-1;i++){if(s[(y0+j)*nx+x0+i])continue;let t=0,c=0;for(let b=-1;b<2;b++)for(let a=-1;a<2;a++)if(!s[(y0+j+b)*nx+x0+i+a]){t+=d[(j+b)*w+i+a];c++}o[j*w+i]=t/c}d=o}      // soft edges
    const o=d.slice();for(let j=1;j<h-1;j++)for(let i=1;i<w-1;i++)if(s[(y0+j)*nx+x0+i]){let m=0;for(let b=-1;b<2;b++)for(let a=-1;a<2;a++)m=Math.max(m,d[(j+b)*w+i+a]);o[j*w+i]=m}      // up to the wall itself
    return{x0,y0,w,h,d:o}}
  // lamps: [{x,y,room,power 0–1}] -> bytes for a texture (square root of a quarter of the light)
  picture(level,lamps){const{nx,ny}=this.g,sum=this.sum??=new Float32Array(nx*ny),out=new Uint8Array(nx*ny);sum.fill(0);
    for(const l of lamps){if(l.power<.004)continue;const p=this.reach(level,l.x,l.y,l.room);for(let j=0;j<p.h;j++){let a=(p.y0+j)*nx+p.x0,b=j*p.w;for(let i=0;i<p.w;i++)sum[a++]+=p.d[b++]*l.power}}
    for(let i=0;i<out.length;i++)if(sum[i]>0)out[i]=Math.min(255,Math.sqrt(sum[i]/4)*255);return out}
}
