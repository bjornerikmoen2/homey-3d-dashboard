"""Makes the example house, server/pretend/house.glb: python -X utf8 tools/make_example.py
Nobody lives there. Use it as a starting point for a house of your own; HOUSE.md says what the parts mean. Metres; the south-west corner of the house is 0, 0, and its ground floor is at height 0."""
import math,os,sys
sys.dont_write_bytecode=True
from house_glb import House,add,box,prism
UP,BZ,YARD,GAR=2.65,-2.5,-.4,-.35                  # floors: upstairs, basement; the lawn; the garage
H=dict(ground=2.4,up=2.3,base=2.25,garage=2.4)     # ceilings above the floor
FLOOR=dict(ground=0,up=UP,base=BZ,garage=GAR);CUT={k:FLOOR[k]+h for k,h in dict(ground=1.3,up=1.12,base=1.3,garage=1.3).items()}
WHITE,OUT,IN,CONC,TOP,WOOD,DARK,GLASS,DOOR='#f1eee6','#c9803f','#ece6da','#a7a59f','#3a3f45','#b98a5a','#4a4f56','#9fc6dc66','#e9e4d8'
part={k:{} for k in('ground','up','base','garage','yard','shell','shellup')};solid=dict(ground=[],up=[],base=[]);doors=[]
LIGHT=dict(ground='ground',up='up',base='base',garage='ground');FULL=dict(ground='shell',up='shellup',garage='shell')      # whose light, and the whole walls for the view from outside

def leaf(w,h,c,glass):
    """a door or window, with x along it from the hinge"""
    s={}
    if not glass:return box(s,0,w,-.022,.022,0,h,c)
    for b in((0,w,-.0199,.0199,0,.06),(0,w,-.0199,.0199,h-.06,h),(0,.06,-.02,.02,0,h),(w-.06,w,-.02,.02,0,h)):box(s,*b,c)
    return box(s,.06,w-.06,-.008,.008,.06,h,GLASS)
def wall(level,p,q,t,colours,*openings):
    """from p to q. colours = (left, right). openings: (from, to, bottom, top, kind, id, turn): metres along the wall; kind = open, door, glass, window or lift; it opens to the left when turn is above 0"""
    L=math.dist(p,q);d=((q[0]-p[0])/L,(q[1]-p[1])/L);n=(-d[1],d[0]);z,h=FLOOR[level],H[level];at=lambda s,o:(p[0]+d[0]*s+n[0]*o,p[1]+d[1]*s+n[1]*o)
    def piece(a,b,z0,z1):
        cut=CUT[level]-z
        for c,o0,o1 in((colours[0],0,t/2),(colours[1],-t/2,0)):
            Q=[at(a,o0),at(b,o0),at(b,o1),at(a,o1)]
            if level in FULL:prism(part[FULL[level]],Q,z+z0,z+z1,c)
            if z0<cut:prism(part[level],Q,z+z0,z+min(z1,cut-.01),c)
        Q=[at(a,-t/2),at(b,-t/2),at(b,t/2),at(a,t/2)]
        if z0<cut<=z1:prism(part[level],Q,z+cut-.01,z+cut,TOP)
        if z0<1.5<z1:solid[LIGHT[level]].append(Q)
    s=0
    for a,b,z0,z1,kind,*more in sorted(openings):
        if a>s:piece(s,a,0,h)
        if z0>0:piece(a,b,0,z0)
        if z1<h:piece(a,b,z1,h)
        if kind!='open':
            id,turn=more;doors.append(id);glass=kind in('glass','window');H_.door(id,{'glass':'door'}.get(kind,kind),level,at(a+.01,0),z+z0+.01,math.degrees(math.atan2(d[1],d[0])),turn,leaf(b-a-.02,z1-z0-.02,WHITE if glass else DOOR if kind=='door' else DARK,glass),id=='bedroom-window')
        s=b
    if s<L:piece(s,L,0,h)
def four(level,x0,x1,y0,y1,t,colours,south=(),east=(),north=(),west=()):
    """outer walls, each from its own corner to the next, anticlockwise, and white boards over the corners"""
    o=t/2
    for p,q,w in(((x0,y0+o),(x1-t,y0+o),south),((x1-o,y0),(x1-o,y1-t),east),((x1,y1-o),(x0+t,y1-o),north),((x0+o,y1),(x0+o,y0+t),west)):wall(level,p,q,t,colours,*w)
    if level in FULL:
        for x in(x0,x1):
            for y in(y0,y1):
                for to,top in((part[FULL[level]],FLOOR[level]+H[level]),(part[level],CUT[level])):box(to,x-.03 if x==x0 else x-t,x+t if x==x0 else x+.03,y-.03 if y==y0 else y-t,y+t if y==y0 else y+.03,FLOOR[level],top+.004,WHITE)
def furnish(level,c,*boxes):
    """boxes: x0, x1, y0, y1, bottom and top above the floor"""
    for x0,x1,y0,y1,z0,z1 in boxes:box(part[level],x0,x1,y0,y1,FLOOR[level]+z0,FLOOR[level]+min(z1,CUT[level]-FLOOR[level]),c)
def slab(shape,corners,thick,c):
    """a sloping plate: four corners with their heights, anticlockwise from above"""
    lo,hi=[(x,y,z-thick) for x,y,z in corners],corners;f=lambda a,b,e,g:add(shape,c,(a,b,e),(a,e,g))
    f(*hi);f(*lo[::-1])
    for i in range(4):j=(i+1)%4;f(lo[i],lo[j],hi[j],hi[i])
def tree(x,y,h,c='#4f7f58'):
    ring=lambda r,k=.4:[(x+r*math.cos(i*math.pi/4+k),y+r*math.sin(i*math.pi/4+k)) for i in range(8)];prism(part['yard'],ring(.16),YARD,YARD+h*.2,'#7a5a3c')
    for z0,z1,r in((.14,.6,.24),(.38,.82,.18),(.6,1,.12)):
        P=[(*p,YARD+h*z0) for p in ring(h*r,z0)]
        for a,b in zip(P,P[1:]+P[:1]):add(part['yard'],c,(a,b,(x,y,YARD+h*z1)),(b,a,(x,y,YARD+h*z0)))

# ---------------------------------------------------------------- where the camera stands, and what it sees
P=lambda part,light='ground',shade=1:dict(part=part,light=light,shade=shade)
H_=House(start='ground',levels=dict(ground=0,up=UP,base=BZ),icon='M4 15 14 5l10 10M5 14v18h18V14M5 16h18M5 24h18M29 29V20l6-4 6 4v9z',views=[
 dict(id='out',name='Home',title='The whole place',icon='M4 15 14 5l10 10v14H4zM29 29V20l6-4 6 4v9z',light='ground',parts=[P('yard'),P('shell'),P('shellup','up')],box=[[-11.5,-2,-.4],[10.5,11,5.5]],turn=-118,tilt=30,far=26,doors=['ground','up','garage']),
 dict(id='up',name='Upstairs',icon='M7 14 14 7l7 7v1H7z',light='up',parts=[P('yard',shade=.34),P('ground',shade=.34),P('up','up')],box=[[-.2,-.2,UP],[10.2,8.2,UP+1.1]],turn=-100,tilt=58,far=14,cut=CUT['up'],tap=[[0,0,2.5],[10,8,7.5]]),
 dict(id='ground',name='Ground',title='Ground floor',icon='M6 17h16v6H6z',light='ground',parts=[P('yard'),P('ground')],box=[[-.4,-1.8,0],[10.4,9.5,1.3]],turn=-100,tilt=58,far=15,cut=CUT['ground'],tap=[[0,0,-.4],[10,8,2.5]]),
 dict(id='base',name='Basement',icon='M6 25h16v6H6z',light='base',parts=[P('base','base')],box=[[0,0,BZ],[10,8,BZ+1.3]],turn=-100,tilt=58,far=30,cut=CUT['base']),
 dict(id='garage',name='Garage',icon='M30.500 28v-7L35 17.500l4.500 3.500V28z',light='ground',parts=[P('yard'),P('garage')],box=[[-11.3,.2,-.35],[-4.7,7.5,.95]],turn=-100,tilt=56,far=14,cut=CUT['garage'],tap=[[-11,1,-.4],[-5,7,3.4]])])

# ---------------------------------------------------------------- walls, doors and windows
W=lambda a,b,id,z0=.9,z1=2.1,turn=-80:(a,b,z0,z1,'window',id,turn);D=lambda a,b,id,turn=95:(a,b,0,2.05,'door',id,turn);OPEN=lambda a,b:(a,b,0,2.1,'open')
four('ground',0,10,0,8,.2,(IN,OUT),south=[W(1.3,3.5,'living-window-south',.5),D(5.7,6.65,'front-door'),W(8.3,9.1,'bathroom-window',1.3)],east=[W(2.9,3.9,'office-window'),W(5.4,6.9,'kitchen-window')],north=[(2,3.1,0,2.1,'glass','terrace-door',-100),W(6.2,8.6,'living-window-north',.5)],west=[W(1.2,3,'living-window-west',.5),W(4.8,6.4,'living-window-west-2',.5)])
wall('ground',(4.9,.2),(4.9,7.8),.12,(IN,IN),OPEN(.3,1.2),OPEN(5.2,6.6));wall('ground',(4.96,4.4),(9.8,4.4),.12,(IN,IN),OPEN(1.25,2.2));wall('ground',(7.4,.2),(7.4,4.34),.12,(IN,IN),D(.7,1.5,'bathroom-door',-88),D(2.9,3.7,'office-door',-88));wall('ground',(7.46,2.3),(9.8,2.3),.12,(IN,IN))
four('up',0,10,0,8,.2,(IN,OUT),south=[W(1.5,3.2,'kids-window'),W(5.6,6.6,'landing-window')],east=[W(1.6,2.4,'shower-window',1.2),W(5.4,6.9,'guest-window')],north=[W(2.4,3.6,'guest-window-2'),W(6.8,8.4,'bedroom-window')],west=[W(2,3.4,'bedroom-window-2')])
wall('up',(4.9,.2),(4.9,7.8),.12,(IN,IN),D(1.7,2.5,'kids-door',88),D(3.1,3.9,'bedroom-door',88));wall('up',(.2,3),(4.84,3),.12,(IN,IN));wall('up',(4.96,4.4),(9.8,4.4),.12,(IN,IN),D(1.3,2.1,'guest-door',88));wall('up',(7.4,.2),(7.4,4.34),.12,(IN,IN),D(.8,1.6,'shower-door',-88))
four('base',0,10,0,8,.2,(CONC,CONC),west=[W(2,2.8,'basement-window',1.4,1.9)])
wall('base',(4.9,.2),(4.9,7.8),.12,(CONC,CONC),D(.8,1.7,'utility-door',88));wall('base',(4.96,4.4),(9.8,4.4),.12,(CONC,CONC),D(1.2,2.1,'storage-door',88))
four('garage',-11,-5,1,7,.15,(IN,OUT),south=[(1.5,4.5,0,2.1,'lift','garage-door',0)],east=[D(4.4,5.3,'side-door',-95)],west=[W(.6,1.5,'workshop-window'),W(3.2,4.4,'garage-window')])
wall('garage',(-10.85,4.9),(-5.15,4.9),.12,(IN,IN),D(3.9,4.8,'workshop-door',88))

# ---------------------------------------------------------------- rooms, and their floors
R=lambda x0,x1,y0,y1:[(x0,y0),(x1,y0),(x1,y1),(x0,y1)]
for view,c,rooms in(('ground','#c79a63',[('living-room','Living room',R(.2,4.84,.2,7.8)),('hall','Hall',R(4.96,7.34,.2,4.34)),('bathroom','Bathroom',R(7.46,9.8,.2,2.24)),('office','Office',R(7.46,9.8,2.36,4.34)),('kitchen','Kitchen',R(4.96,9.8,4.46,7.8))]),
 ('up','#d3b083',[('kids-room','Kids\u2019 room',R(.2,4.84,.2,2.94)),('bedroom','Bedroom',R(.2,4.84,3.06,7.8)),('landing','Landing',R(4.96,7.34,.2,4.34)),('shower-room','Shower room',R(7.46,9.8,.2,4.34)),('guest-room','Guest room',R(4.96,9.8,4.46,7.8))]),
 ('base','#8f8e8a',[('utility-room','Utility room',R(.2,4.84,.2,7.8)),('cellar','Cellar',R(4.96,9.8,.2,4.34)),('storage','Storage',R(4.96,9.8,4.46,7.8))]),
 ('garage','#9b9a96',[('garage','Garage',R(-10.85,-5.15,1.15,4.84)),('workshop','Workshop',R(-10.85,-5.15,4.96,6.85))])):
    z=FLOOR[view];x0,x1,y0,y1=(0,10,0,8) if view!='garage' else(-11,-5,1,7);box(part[view],x0,x1,y0,y1,z-.2,z,c)
    for id,name,P_ in rooms:
        H_.room(id,name,view,P_,z)
        if id in('bathroom','shower-room'):box(part[view],P_[0][0],P_[2][0],P_[0][1],P_[2][1],z,z+.004,'#9fb4b8')
for id,name,P_,z in(('porch','Porch',R(5,7.4,-1.6,0),-.08),('terrace','Terrace',R(1,9,8,11.3),-.1),('driveway','Driveway',R(-10.5,-5.5,-7,1),YARD)):H_.room(id,name,'out',P_,z)

# ---------------------------------------------------------------- what stands in the rooms
SOFA,TABLE,BED,STEEL,GREEN,RED,BLUE='#6f7d86','#a9743f','#e8e3da','#c9ced1','#6d9a78','#b5523f','#4d7ea8'
furnish('ground',SOFA,(.3,1.2,1.4,4.2,0,.42),(.3,.55,1.4,4.2,.42,.8),(1.2,2.4,3.4,4.2,0,.42));furnish('ground','#d8cfbf',(1.5,3.6,1.5,3.2,.005,.02));furnish('ground',TABLE,(2,3,2,2.7,.3,.38),(1.4,3.4,5.7,6.7,.68,.74),(4.35,4.75,2.2,4,0,.45));furnish('ground',DARK,(4.55,4.6,2.4,3.8,.55,1.25))
furnish('ground',WOOD,*[(x,x+.42,y,y+.42,0,.45) for x in(1.6,2.7) for y in(5.15,6.85)]);furnish('ground',GREEN,(.4,.8,7.2,7.6,0,1.1))
furnish('ground',WHITE,(9.2,9.8,4.6,7.8,0,.86),(6.9,9.2,4.46,4.98,0,.86));furnish('ground',DARK,(9.18,9.8,4.6,7.8,.86,.9),(6.9,9.2,4.46,5,.86,.9));furnish('ground',STEEL,(9.3,9.7,5.8,6.5,.9,.92),(5.02,5.62,7.15,7.75,0,1.3));furnish('ground',TABLE,(6,7.6,5.8,6.6,.7,.75));furnish('ground',WOOD,*[(x,x+.4,y,y+.4,0,.45) for x in(6.1,7) for y in(5.35,6.65)])
furnish('ground',WHITE,(9.1,9.75,.3,2.1,0,.55),(7.55,8.05,.25,.65,0,.8),(8.2,8.6,.25,.85,0,.42));furnish('ground',TABLE,(8.6,9.75,3.5,4.3,.7,.74));furnish('ground',DARK,(9,9.5,4.05,4.1,.8,1.15),(8.85,9.25,2.95,3.35,.42,.5));furnish('ground',BLUE,(7.55,8.05,2.45,3,0,1.25))
for i in range(12):furnish('ground',WOOD,(5,5.9,4.26-(i+1)*.21,4.26-i*.21,0,(i+1)*.2))
furnish('up',BED,(.3,2.3,4.6,6.2,0,.5),(.35,1.25,.3,2.2,0,.45),(5.1,6.6,6,7.7,0,.5));furnish('up',BLUE,(1.1,2.3,4.62,6.18,.5,.56),(.36,1.24,.32,1.5,.45,.5));furnish('up',RED,(5.12,6.58,6.02,7.1,.5,.56),(2.4,3.6,.6,1.6,.005,.02));furnish('up',WOOD,(.3,.7,4.1,4.5,0,.45),(.3,.7,6.3,6.7,0,.45),(3.2,4.8,7.2,7.75,0,1.1),(4.2,4.75,.3,1.3,0,.9),(8.7,9.75,4.55,5.15,.7,.74));furnish('up',WHITE,(8.9,9.75,3.3,4.25,0,.12),(7.55,8.05,3.6,4.2,0,.8),(9.2,9.75,.3,.9,0,.42))
for x0,x1,y0,y1 in((5,5.06,1.8,4.3),(5,5.95,1.74,1.8)):furnish('up',WHITE,(x0,x1,y0,y1,.85,.92))
furnish('base',WHITE,(.3,.9,.4,1,0,.85),(.3,.9,1.1,1.7,0,.85));furnish('base',STEEL,(.35,.95,6.9,7.5,0,1.3));furnish('base',WOOD,(9.3,9.75,4.7,7.6,0,1.3),(5.1,7,7.3,7.75,0,1.2));furnish('base',WHITE,(8,8.9,7.1,7.75,0,.85));furnish('base',CONC,*[(8.9,9.8,.3+i*.25,.55+i*.25,0,(i+1)*.12) for i in range(10)])
furnish('garage',BLUE,(-9.2,-7.4,1.5,4.5,.25,.85),(-9.05,-7.55,2,3.9,.85,1.3));furnish('garage',DARK,*[(x,x+.22,y,y+.62,0,.62) for x in(-9.25,-7.57) for y in(1.75,3.65)]);furnish('garage',WOOD,(-10.8,-8,6.2,6.8,.8,.88),(-10.75,-10.6,6.3,6.7,0,.8),(-8.2,-8.05,6.3,6.7,0,.8));furnish('garage',RED,(-6,-5.25,2,3.6,0,.9))

# the foundation, and the band between the floors
for name in('ground','shell'):box(part[name],0,10,0,8,YARD,-.2 if name=='ground' else 0,CONC)
box(part['shell'],-11,-5,1,7,YARD-.02,GAR,CONC)
box(part['shell'],-.01,10.01,-.01,8.01,H['ground'],UP,WHITE)

# ---------------------------------------------------------------- roofs and garden
E,TOPZ,X=UP+H['up'],7.5,.45;s=part['shellup'];k=(TOPZ-E)/4                      # eaves, ridge, how far the roof reaches past the walls
for c,z in((DARK,.2),):slab(s,[(-X,-X,E-k*X+z),(10+X,-X,E-k*X+z),(10+X,4,TOPZ+z),(-X,4,TOPZ+z)],.18,c);slab(s,[(10+X,8+X,E-k*X+z),(-X,8+X,E-k*X+z),(-X,4,TOPZ+z),(10+X,4,TOPZ+z)],.18,c)
for x,o in((.02,1),(9.98,-1)):t=((x,0,E),(x,4,TOPZ),(x,8,E));add(s,OUT,t if o<0 else t[::-1])
box(s,6.6,7.2,4.6,5.2,6.6,8.3,'#8d6a5a');s=part['shell'];E,TOPZ=GAR+H['garage'],3.3;k=(TOPZ-E)/3
slab(s,[(-11-X,7+X,E-k*X+.15),(-11-X,1-X,E-k*X+.15),(-8,1-X,TOPZ+.15),(-8,7+X,TOPZ+.15)],.14,DARK);slab(s,[(-5+X,1-X,E-k*X+.15),(-5+X,7+X,E-k*X+.15),(-8,7+X,TOPZ+.15),(-8,1-X,TOPZ+.15)],.14,DARK)
for y,o in((1.02,1),(6.98,-1)):t=((-11,y,E),(-5,y,E),(-8,y,TOPZ));add(s,OUT,t if o>0 else t[::-1])
for x in(5.06,7.24):box(s,x,x+.1,-1.55,-1.45,-.08,2.35,WHITE)
slab(s,[(4.8,-1.75,2.35),(7.6,-1.75,2.35),(7.6,.05,2.62),(4.8,.05,2.62)],.12,DARK)
y=part['yard']
for z,c,P_ in((YARD-.05,'#b9c18a',R(-60,60,-60,60)),(YARD-.02,'#8fae6b',R(-15,15,-8,16)),(YARD,'#8d8f8f',R(-10.5,-5.5,-60,1)),(YARD,'#a9a59b',R(-5.5,6.8,-4.2,-3)),(YARD+.002,'#a9a59b',R(5.6,6.8,-3,-1.6))):add(y,c,*[tuple((*P_[i],z) for i in t) for t in((0,1,2),(0,2,3))])
box(y,5,7.4,-1.6,0,YARD,-.08,WOOD);box(y,5.4,7,-1.95,-1.6,YARD,-.24,WOOD);box(y,1,9,8,11.3,YARD,-.1,WOOD)
box(y,3,5,9.2,10.1,.55,.62,TABLE);box(y,3.2,4.8,9.4,9.9,-.1,.55,'#8a6440')
for yy in(8.6,10.35):box(y,3,5,yy,yy+.35,.28,.34,TABLE);box(y,3.2,4.8,yy+.1,yy+.25,-.1,.28,'#8a6440')
for b in((-15,-10.9,-8,-7.4),(-5.1,15,-8,-7.4),(14.4,15,-7.4,16),(-15,14.4,15.4,16),(-15,-14.4,-7.4,15.4)):box(y,*b,YARD,.55,'#5f8a5a')
for x,yy,h in((12.3,11.8,5.2),(-12.6,12.4,6.2),(-3,13.4,4.6),(12.6,-4.6,4.4),(-13,-4.8,5),(8.8,14,3.6)):tree(x,yy,h)

for name,shape in part.items():H_.part(name,shape)
for level,Q in solid.items():H_.solid(level,Q,FLOOR[level])
out=os.path.join(os.path.dirname(os.path.abspath(__file__)),'..','server','pretend','house.glb')
print({k:sum(map(len,s.values())) for k,s in part.items()},'triangles;',len(doors),'doors and windows;',H_.save(out)//1024,'kB')
