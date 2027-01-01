"""Offline deterministic survey. Metres in Unity x,z, elevation above training datum.
Regenerate with Python 3, numpy, scipy and pillow. No network or external artwork.
"""
from pathlib import Path
import numpy as np, re
from PIL import Image
from scipy import ndimage as nd
from scipy.interpolate import PchipInterpolator
from scipy.spatial import Delaunay

root=Path(__file__).resolve().parents[2]
out=root/'Assets/Resources/Headlands'
out.mkdir(exist_ok=True)
core=root/'Assets/Scripts/Core'
rng=np.random.default_rng(401056)
def smooth(t):
    t=np.clip(t,0,1)
    return t*t*(3-2*t)
def field(n,axis=641):
    return nd.zoom(rng.normal(size=(n,n)),axis/n,order=3,mode='reflect')
def coord(n):
    return np.mgrid[-2000:2000:complex(n),-2000:2000:complex(n)]
Z,X=coord(641)
# North-to-south spline with two navigable estuaries.
knots=[(-2000,-265),(-1700,-170),(-1470,48),(-1220,-72),(-930,78),(-685,42),(-445,163),(-260,106),(-145,83),(-60,72),(30,94),(153,90),(300,150),(550,338),(755,260),(980,385),(1160,325),(1420,555),(1600,495),(2000,735)]
curve=PchipInterpolator(*zip(*knots))
zs=np.arange(-2000,2001,25)
xs=np.round(curve(zs),3)
def river(x,z):
    j=np.clip(np.floor((z+2000)/25).astype(int),0,len(xs)-2)
    d=xs[j+1]-xs[j]
    t=(z-zs[j])/25
    return np.abs(x-xs[j]-d*t)/np.sqrt(1+(d/25)**2)
# Road control points (x,z,y). Each link contributes to the road grade and map.
roads=[]
def route(*points,width=5.5):
    for a,b in zip(points,points[1:]):
        roads.append((a,b,width))
C=(-345,30,0); W=(-940,-230,12); A=(-1140,865,20)
E=(1030,950,17); H=(1420,-880,2); M=(-1150,-1100,24); I=(620,-820,9)
for x in [-150,-30,30,155]:
    route((x,-225,0),(x,225,0))
for z in [-150,30,150]:
    route((-225,z,0),(225,z,0))
route(C,(-225,30,0))
route(C,(-521,-42,5),(-688,-160,12),W,(-1030,-475,17),(-1055,-740,23),M)
route(C,(-370,275,4),(-535,550,16),(-826,762,24),A,(-1330,552,22),(-1290,235,16),(-1070,-20,13),W)
route((225,30,0),(460,67,6),(700,213,11),(956,277,15),(1140,520,19),E)
route((956,277,15),(1165,42,12),(1240,-280,9),(1380,-549,5),H)
route(H,(1170,-939,4),(949,-877,8),I,(510,-515,6),(341,-310,3),(225,-150,0))
route(M,(-916,-1240,20),(-570,-1278,14),(-236,-1190,0),(105,-1190,0),(370,-1145,7),I)
route((-535,550,16),(-223,745,11),(93,875,0),(547,875,0),(795,920,15),E)
route((-150,-225,0),(-366,-421,7),(-617,-524,11),(-1030,-475,17))
# Secondary streets serve both frontages. A separate full-size runway and apron.
districts=[C,A,H,M,E,W,I]
for a in districts:
    x,z,y=a
    route((x-140,z,y),a,(x+140,z,y),width=4.8)
    route((x,z-146,y),a,(x,z+146,y),width=4.8)
    route((x-110,z-105,y),(x-110,z+105,y),(x+110,z+105,y),(x+110,z-105,y),(x-110,z-105,y),width=4.2)
route((-1480,1025,20),(-780,1025,20),width=16)
route((-1140,1011,20),(-1140,1025,20),width=8)
route((1560,-880,2),(1620,-880,2),width=6)
route((0,-35,0),(0,-335,0),width=12)
route((0,-150,0),(30,-150,0))
# Incised folded ranges. Domain-warped ridges, benches, talus and sheltered bays.
wx=X+field(13)*32+field(44)*9
wz=Z+field(14)*33+field(42)*9
def dome(x,z,u,v,angle):
    a=np.deg2rad(angle)
    dx,dz=wx-x,wz-z
    return np.exp(-(((dx*np.cos(a)+dz*np.sin(a))/u)**2+((dz*np.cos(a)-dx*np.sin(a))/v)**2))
spine=0
for peak in [(-535,1380,600,265,-16,244),(55,1480,260,320,20,317),(-864,338,231,187,-40,136),(-1510,-590,313,178,70,151),(-520,-880,350,185,30,152),(584,510,201,166,45,126),(1525,375,185,480,-23,220),(824,-292,268,347,30,179),(650,-1460,490,211,16,195),(-278,-1460,305,179,-43,108)]:
    spine+=peak[-1]*dome(*peak[:-1])
folds=0
for n,w in [(14,.22),(26,.16),(55,.10),(109,.06),(221,.028)]:
    folds+=w*(1-np.minimum(1,np.abs(field(n))))
coast=1785-((np.abs(wx)*.97)**3+(np.abs(wz)*.97)**3)**(1/3)+field(21)*52+field(80)*11
coast=np.minimum(coast,1960-np.maximum(abs(X),abs(Z)))
coast-=260*dome(1740,-850,220,390,0)+245*dome(-1780,75,305,340,0)+206*dome(580,-1800,265,284,0)
coast=np.maximum(coast,180-np.maximum(abs(X-1420),abs(Z+880)))
shelf=smooth(coast/155)
base=12+field(12)*6+field(40)*2.5+field(114)*.8
height=-3.2+np.clip(coast*.115,-13,6)+shelf*(np.maximum(2,base)+spine*(.45+folds))
height+=smooth(coast/48)*(1-shelf)*smooth(field(15)+.35)*(25+folds*115)
# Solve a shared grade under each road junction; avoid a second floating road mesh.
def corridor(n):
    step=4000/(n-1)
    dist=np.full((n,n),9999.,np.float32)
    grade=np.zeros_like(dist)
    for a,b,w in roads:
        x,z,h=a; dx,dz,dh=np.subtract(b,a)
        lo,hi=[np.clip(np.rint((np.array(f(a[:2],b[:2]))+2000+sgn*(145 if n==641 else 32))/step).astype(int),0,n-1) for f,sgn in [(np.minimum,-1),(np.maximum,1)]]
        sub=np.s_[lo[1]:hi[1]+1,lo[0]:hi[0]+1]
        zz,xx=np.ogrid[lo[1]:hi[1]+1,lo[0]:hi[0]+1]
        u=xx*step-2000-x; v=zz*step-2000-z
        t=np.clip((u*dx+v*dz)/(dx*dx+dz*dz),0,1)
        d=np.hypot(u-dx*t,v-dz*t)-w
        inside=d<dist[sub]
        grade[sub][inside]=(h+t*dh)[inside]
        dist[sub][inside]=d[inside]
    return dist,grade
dist,grade=corridor(641)
height=grade+(height-grade)*smooth((dist-11)/103)
for x,z,y in districts:
    height=y+(height-y)*smooth((np.hypot(X-x,Z-z)-181)/131)
def box(x,z,w,d,y,falloff):
    global height
    height=y+(height-y)*smooth(np.maximum(abs(X-x)-w,abs(Z-z)-d)/falloff)
box(-1140,1025,370,40,20,110)
box(1595,-880,32,14,2,26)
box(0,0,228,229,0,80)
box(0,-180,28,170,0,36)
rd=river(X,Z)
height*=smooth((rd-22)/106)
height=np.where(rd<15,-2.15*(1-smooth((rd-7)/8)),height)
height=np.where(rd<123, height+(-15-height)*smooth((abs(Z)-1660)/180)*(1-smooth((rd-65)/58)),height)
# Preserve the original ordered records. Crate contents depend on sequence, not just model name.
file=core/'GameBootstrap.cs'
source=file.read_text()
pattern=r'\("((?:Bld|Nb)_\w+)", ([\d.]+)f, -?[\d.]+f, -?[\d.]+f, ([\d.]+)f\)'
entries=re.findall(pattern,source)
assert len(entries)==108
sites={}
# Reserve wide frontages for industrial buildings. Towers are distributed across districts.
for i in sorted(range(len(entries)),key=lambda i:-float(entries[i][1])):
    name,size,yaw=entries[i]
    radius=float(size)*.77+2
    pool=[1,6,2,3] if 'Hangar' in name else [0,4,5,2,3,6,1]
    if 'Tower' in name: pool=[1,2,3,4,5,6,0]
    order=np.roll(pool,i%len(pool))
    for k in order:
        x,z,y=districts[k]
        cand=np.array([(x+dx,z+dz) for dx in range(-138,139,6) for dz in range(-138,139,6) if dx*dx+dz*dz<145**2])
        u,v=cand.T
        gap=nd.map_coordinates(dist,[(v+2000)/6.25,(u+2000)/6.25],order=1)
        ok=(gap>radius+1.5)&(gap<radius+11)&(river(u,v)>radius+75)
        ok&=~((abs(u)<226+radius)&(abs(v)<225+radius))
        for sx,sz,sr,sy in sites.values():
            ok &= (u-sx)**2+(v-sz)**2 > (radius+sr+8)**2
        if ok.any():
            xx,zz=cand[rng.choice(np.flatnonzero(ok))]
            sites[i]=int(xx),int(zz),radius,y
            break
    assert i in sites,(name,i)
# Keep the training ring playable when the safe zone contracts to the centre.
for i,(x,z) in {0:(-59,63),1:(-76,-61),2:(-120,-103),3:(-118,-6),
                4:(192,61),5:(-59,-116),20:(-61,116)}.items():
    sites[i]=(x,z,sites[i][2],0)
for x,z,r,y in sites.values():
    height=y+(height-y)*smooth((np.hypot(X-x,Z-z)-r-9)/14)
# All interiors and loot share a level footing. Smooth roads only away from river beds.
assert np.isfinite(height).all() and height.max()<327.67
height=np.rint(height*100).astype('<i2')
assert height.min()>=-1800
(out/'Relief.bytes').write_bytes(height.tobytes())
it=iter(range(len(entries)))
def moved(m):
    x,z,_,_=sites[next(it)]
    return f'("{m[1]}", {m[2]}f, {x}f, {z}f, {m[3]}f)'
file.write_text(re.sub(pattern,moved,source))
cs='''// Generated by Tools/art/bake_headlands.py. Metres in the shared x/z coordinate system.
using UnityEngine;

namespace WarZone
{
    internal static class HeadlandRoutes
    {
        internal static readonly Vector2[] Towns = {
'''
for x,z,y in districts: cs+=f'            new Vector2({x},{z}),\n'
cs+='        };\n        internal static readonly Vector4[] Roads = {\n'
for a,b,w in roads: cs+=f'            new Vector4({a[0]},{a[1]},{b[0]},{b[1]}),\n'
cs+='        };\n        internal static readonly float[] Channel = {\n'
for i in range(0,len(xs),8): cs+='            '+','.join(f'{x:g}f' for x in xs[i:i+8])+',\n'
(core/'HeadlandRoutes.cs').write_text(cs+'        };\n    }\n}\n')
# One signed distance map for roads, sand, sea depth and forest ecology.
# Driveways stop before the building footprint. Maintain a clear approach to each plot.
streets=len(roads)
for x,z,r,y in sites.values():
    def projection(segment):
        a,b,w=segment
        q=np.array(a[:2])
        v=np.array(b[:2])-q
        p=q+v*np.clip(np.dot([x,z]-q,v)/np.dot(v,v),0,1)
        return (np.linalg.norm(p-[x,z])-w,p)
    _,p=min(map(projection,roads[:streets]),key=lambda pair:pair[0])
    end=np.array([x,z])+(p-[x,z])*(r-1)/np.linalg.norm(p-[x,z])
    route((*p,y),(*end,y),width=2.25)
paved,_=corridor(2048)
dist,_=corridor(641)
# Save a low-cost fallback that also works when the URP ground shader is unsupported.
(out/'Paving.bytes').write_bytes(np.packbits(dist<0,bitorder='little').tobytes())
damp=field(38)*.17+field(95)*.085+.59
def expand(a):
    return nd.zoom(a,2048/641,order=1)
# Recompute the actual shore after grading roads, harbour and river mouths.
land=height>=-320
littoral=(nd.distance_transform_edt(land)-nd.distance_transform_edt(~land))*6.25
rgb=np.stack([.5-paved/32,.5+expand(littoral)/210,expand(damp)],axis=-1)
Image.fromarray(np.uint8(np.clip(rgb[::-1]*255,0,255))).save(out/'Survey.png')
# Byte cells encode clearance for all LODs, independent of device quality.
free=(dist>5)&(rd>17)&(height> -40)&(height<15000)&(np.hypot(*np.gradient(height.astype(float)/625))<.76)
for x,z,r,y in sites.values(): free&=np.hypot(X-x,Z-z)>r+6
free&=~((abs(X)<32)&(Z<44)&(Z>-340))
free&=np.hypot(X+120,Z-120)>41
free&=~((abs(X+1140)<370)&(abs(Z-1025)<31))
# Grass and road clearance are independent from forest thinning.
grass=(dist>4.5)&(rd>13)&(height>-20)&(height<12300)
for x,z,r,y in sites.values():grass&=np.hypot(X-x,Z-z)>r+5
# Clear the retained training props and racing surface. Avoid plants in the pier deck.
protected=((abs(X)<25)&(abs(Z)<34))|(np.hypot(X+120,Z-120)<34)|((X>1600)&(abs(Z+880)<40))
free&=~protected
grass&=~protected
# Landform ledges and loose scree, authored once, no per-frame placement search.
# Retain buffer around the taxiway, training props, bridges, plots and pier.
rock_mask=(dist>14)&(rd>31)&(height>-350)&(height<21900)
rock_mask&=~((abs(X)<48)&(Z>-365)&(Z<56))
rock_mask&=~((X>1530)&(abs(Z+880)<68))
rock_mask&=np.hypot(X+120,Z-120)>53
for x,z,r,y in sites.values():rock_mask&=np.hypot(X-x,Z-z)>r+15
rocks=[]
for mask,count,scale in [(rock_mask&(abs(littoral)<56),180,7),(rock_mask&(height>4400),200,6),
                         (rock_mask&(height<4300),202,2.1),(rock_mask&(rd<52),92,1.55),
                         (rock_mask&(X**2+Z**2<215**2),38,1.25)]:
    cells=np.argwhere(mask)
    for j,i in cells[rng.choice(len(cells),count,replace=False)]:
        for k in range(rng.integers(1,4)):
            size=scale*rng.uniform(.7,1.56)/(1+k*.65)
            rx=X[j,i]+rng.uniform(-1,1)*k*scale*.48
            rz=Z[j,i]+rng.uniform(-1,1)*k*scale*.48
            rocks.append([rx,rz,size,rng.uniform(0,360),rng.integers(0,4)])
            if size>2.5: free[max(0,j-1):j+2,max(0,i-1):i+2]=False
np.asarray(rocks,dtype='<f4').tofile(out/'Talus.bytes')
print(len(rocks),'rocks')
density=np.uint8(np.clip((damp-.19)*1.9,.08,1)*127)*free+grass.astype('uint8')*128
# Exclude vegetation cells intersecting the enlarged, rotated building footprints.
for i,(name,size,yaw) in enumerate(entries):
    x,z,_,_=sites[i]
    half=float(size)*(.5 if name=='Bld_Tower' else .54)*1.25
    angle=np.deg2rad(float(yaw))
    c,s=np.cos(angle),np.sin(angle)
    span=abs(c)+abs(s)
    dx,dz=X-x,Z-z
    density[(np.maximum(abs(dx),abs(dz))<=half*span+3.125)&
            (np.maximum(abs(dx*c-dz*s),abs(dx*s+dz*c))<=half+3.125*span)]=0
(out/'Cover.bytes').write_bytes(density.tobytes())
print('Elevation',height.min()/100,height.max()/100,'land km2',np.sum(height>=-320)*6.25**2/1e6,'buildings',len(sites),'segments',streets,'aprons',len(roads)-streets)

# Far meshes retain all 320 boundary samples, shorelines, channel and graded centres.
# Refine until the difference at every original sample is <= 75 cm.
j,i=np.mgrid[0:81,0:81]
base=(i==0)|(j==0)|(i==80)|(j==80)|((i%4==0)&(j%4==0))
xy=np.c_[i.ravel(),j.ravel()]
total=0
with open(out/'Horizon.bytes','wb') as stream:
    for z in range(0,640,80):
        for x in range(0,640,80):
            sl=np.s_[z:z+81,x:x+81]
            y=height[sl].astype(float)
            keep=base|(rd[sl]<23)|(abs(y+320)<100)|((dist[sl]<7)&(i%2==0)&(j%2==0))
            for iteration in range(16):
                ids=np.flatnonzero(keep)
                triangles=Delaunay(xy[ids])
                k=triangles.find_simplex(xy)
                assert k.min()>=0
                t=triangles.transform[k]
                uv=np.einsum('ijk,ik->ij',t[:,:2],xy-t[:,2])
                approx=(np.c_[uv,1-uv.sum(axis=1)]*y.ravel()[ids][triangles.simplices[k]]).sum(axis=1)
                refine=np.abs(approx.reshape(y.shape)-y)>75.
                if not refine.any(): break
                keep |= refine
            assert not refine.any()
            indices=triangles.simplices[:,[0,2,1]].ravel()
            np.array([len(ids),len(indices)],'<i4').tofile(stream)
            ids.astype('<u2').tofile(stream)
            indices.astype('<u2').tofile(stream)
            total+=len(indices)//3
print('Distant triangles',total)
