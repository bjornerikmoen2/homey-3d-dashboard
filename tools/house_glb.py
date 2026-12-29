"""Writes a house file for the dashboard: a plain GLB (glTF 2.0) with rooms, doors and views as custom properties ("extras"). HOUSE.md says what they mean.
Metres everywhere; x = east, y = north, z = up. A colour is '#rrggbb', or '#rrggbbaa' for glass. A shape is {colour: [triangle, ...]}, a triangle is three points.
tools/make_example.py shows how it is used."""
import json,math,struct

def add(shape,colour,*triangles):shape.setdefault(colour,[]).extend(triangles);return shape
def prism(shape,corners,z0,z1,colour):
    """an upright block on these corners, seen from above (convex)"""
    if area(corners)<0:corners=corners[::-1]
    lo,hi=[(*p,z0) for p in corners],[(*p,z1) for p in corners];n=len(corners)
    for i in range(n):j=(i+1)%n;add(shape,colour,(lo[i],lo[j],hi[j]),(lo[i],hi[j],hi[i]))
    for i in range(1,n-1):add(shape,colour,(hi[0],hi[i],hi[i+1]),(lo[0],lo[i+1],lo[i]))
    return shape
def box(shape,x0,x1,y0,y1,z0,z1,colour):return prism(shape,[(x0,y0),(x1,y0),(x1,y1),(x0,y1)],z0,z1,colour)
def area(P):return sum(a[0]*b[1]-b[0]*a[1] for a,b in zip(P,P[1:]+P[:1]))/2
def flat(P):
    """triangles that fill an outline with corners pointing in as well as out"""
    P=[p for i,p in enumerate(P) if math.dist(p,P[i-1])>1e-6]
    if area(P)<0:P=P[::-1]
    side=lambda a,b,c:(b[0]-a[0])*(c[1]-a[1])-(b[1]-a[1])*(c[0]-a[0]);I=list(range(len(P)));out=[]
    while len(I)>3:
        for k in range(len(I)):
            a,b,c=(P[I[k-1]],P[I[k]],P[I[(k+1)%len(I)]])
            if side(a,b,c)>1e-9 and not any(min(side(a,b,p),side(b,c,p),side(c,a,p))>=-1e-9 for p in(P[i] for i in I) if p not in(a,b,c)):break
        else:k=min(range(len(I)),key=lambda k:abs(side(P[I[k-1]],P[I[k]],P[I[(k+1)%len(I)]])));a,b,c=(P[I[k-1]],P[I[k]],P[I[(k+1)%len(I)]])      # only corners on a straight line are left
        out.append((a,b,c));del I[k]
    return[*out,tuple(P[i] for i in I)]

class House:
    """about = what goes on the scene: views, levels, icon, start, sun, made"""
    def __init__(self,**about):self.J=dict(asset={'version':'2.0','generator':'house-dashboard house_glb.py'},scene=0,scenes=[{'nodes':[],'extras':about}],nodes=[],meshes=[],materials=[],accessors=[],bufferViews=[]);self.B=bytearray();self.seen={}
    def part(self,name,shape):self._node(name,shape,dict(part=name))
    def room(self,id,name,view,outline,z,label=None):self._node(id,{'#ffffff20':[tuple((*p,z) for p in t) for t in flat(outline)]},dict(room=name,view=view,**({'label':label} if label else {})))
    def solid(self,level,outlines,z=0):
        """what stops lamplight on this level, seen from above"""
        self._node('stops-light-'+level,{'#80808040':[tuple((*p,z) for p in t) for P in outlines for t in flat(P)]},dict(solid=level))
    def door(self,id,kind,view,hinge,z,closed,turn,leaf,open=False):
        """leaf = its shape, with x along the leaf from the hinge, y through it, z up from its lower edge. closed = the way it points when it is closed, in degrees (0 = east, 90 = north). turn = how far it opens, + is anticlockwise"""
        a=math.radians(closed)/2;self._node(id,leaf,dict(door=kind,view=view,turn=turn,**({'open':True} if open else {})),translation=[hinge[0],z,-hinge[1]],rotation=[0,math.sin(a),0,math.cos(a)])
    def _material(self,c):
        if c not in self.seen:
            r,g,b,a=(int((c[1:]+'ff')[i:i+2],16)/255 for i in(0,2,4,6));lin=lambda v:round(((v+.055)/1.055)**2.4 if v>.04045 else v/12.92,6)
            self.seen[c]=len(self.J['materials']);self.J['materials'].append({'name':c,'pbrMetallicRoughness':{'baseColorFactor':[lin(r),lin(g),lin(b),round(a,3)],'metallicFactor':0,'roughnessFactor':.85},'doubleSided':True,**({'alphaMode':'BLEND'} if a<1 else {})})
        return self.seen[c]
    def _node(self,name,shape,extras,**place):
        J=self.J;prims=[]
        for c,T in shape.items():
            if not T:continue
            P=[(round(p[0],4),round(p[2],4),-round(p[1],4)) for t in T for p in t];index={};order=[index.setdefault(p,len(index)) for p in P];V=list(index);wide=len(V)>65535      # each corner once; normals follow from the triangles, as the format allows
            for data,target in((b''.join(struct.pack('<3f',*p) for p in V),34962),(struct.pack(f"<{len(order)}{'I' if wide else 'H'}",*order),34963)):
                J['bufferViews'].append(dict(buffer=0,byteOffset=len(self.B),byteLength=len(data),target=target));self.B+=data+b'\0'*(-len(data)%4)
            n=len(J['bufferViews']);f=[struct.unpack('<3f',struct.pack('<3f',*p)) for p in V];J['accessors']+=[dict(bufferView=n-2,componentType=5126,count=len(V),type='VEC3',min=[min(p[i] for p in f) for i in range(3)],max=[max(p[i] for p in f) for i in range(3)]),dict(bufferView=n-1,componentType=5125 if wide else 5123,count=len(order),type='SCALAR')]
            prims.append(dict(attributes=dict(POSITION=len(J['accessors'])-2),indices=len(J['accessors'])-1,material=self._material(c)))
        J['meshes'].append(dict(name=name,primitives=prims));J['scenes'][0]['nodes'].append(len(J['nodes']));J['nodes'].append(dict(name=name,mesh=len(J['meshes'])-1,extras=extras,**place))
    def save(self,path):
        J=json.dumps({**self.J,'buffers':[{'byteLength':len(self.B)}]},separators=(',',':'),ensure_ascii=False).encode();J+=b' '*(-len(J)%4);B=bytes(self.B)
        with open(path,'wb') as f:f.write(struct.pack('<4sII',b'glTF',2,28+len(J)+len(B))+struct.pack('<I4s',len(J),b'JSON')+J+struct.pack('<I4s',len(B),b'BIN\0')+B)
        return 28+len(J)+len(B)
