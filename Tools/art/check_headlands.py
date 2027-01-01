"""Run offline from the repository root. Checks the files read by the game, without launching Unity."""
import math
import re
import struct
import subprocess
from pathlib import Path
import numpy as np
from PIL import Image
from scipy.ndimage import label
from scipy.spatial.distance import cdist

root=Path('Assets/Resources')
r=root/'Headlands'
c=Path('Assets/Scripts/Core')
h=np.fromfile(r/'Relief.bytes','<i2').reshape(641,641)/100
cover=np.fromfile(r/'Cover.bytes','u1').reshape(h.shape)
assert (r/'Paving.bytes').stat().st_size==(h.size+7)//8
assert -20<h.min()<-4 and 240<h.max()<310
code=(c/'HeadlandRoutes.cs').read_text()
links=np.array([list(map(float,s.split(','))) for s in re.findall(r'new Vector4\((.*?)\)',code)]).reshape(-1,2,2)
chan=np.array([float(s[:-1]) for s in re.findall(r'-?[\d.]+f',code.split('Channel =')[1])])
assert len(chan)==161
def height(x,z):
    u,v=(x+2000)/6.25,(z+2000)/6.25
    i,j=u.astype(int),v.astype(int)
    a,b,c,d=h[j,i],h[j,i+1],h[j+1,i],h[j+1,i+1]
    u-=i;v-=j
    return np.where(u+v<=1,a+(b-a)*u+(c-a)*v,d+(c-d)*(1-u)+(b-d)*(1-v))
def entries(source):
    return re.findall(r'\("((?:Bld|Nb)_\w+)", ([\d.]+)f, (-?[\d.]+)f, (-?[\d.]+)f, ([\d.]+)f\)',source)
def original(path):
    return subprocess.check_output(['git','show','2a07515:'+str(path)])
sites=entries((c/'GameBootstrap.cs').read_text())
old=entries(original(c/'GameBootstrap.cs').decode())
assert [(s[0],s[1],s[4]) for s in sites]==[(s[0],s[1],s[4]) for s in old] and len(sites)==108
crates=Path('Assets/Scripts/Weapons/WeaponCrates.cs')
# Only the position transform changes. Require every original item, slot, and interaction.
before=original(crates).decode()
expected=before.replace('var turn = Quaternion.Euler(0f, b.yaw, 0f);',
                        'var turn = Quaternion.Euler(0f, b.yaw, 0f);\n                var stretch = BuildingEntrances.LayoutScale(b.res);')
expected=expected.replace('turn * new Vector3(s.x, s.y, s.z)', 'turn * Vector3.Scale(new Vector3(s.x, s.y, s.z), stretch)')
expected=expected.replace('var mesh = GlbLoader.Clone("Crate_" + c.model, c.root.transform);', 'var mesh = c.model == 5 && i % 3 == 0\n                ? GlbLoader.Clone("airdrop_crate", c.root.transform) : null;\n            // Equal Y/Z scales keep the lid rigid as it rotates about X.\n            if (mesh)\n            {\n                mesh.name = "SupplyMesh";\n                mesh.transform.localScale = new Vector3(1.38f, .45f, .45f);\n            }\n            else mesh = GlbLoader.Clone("Crate_" + c.model, c.root.transform);').replace('holder.localPosition = new Vector3(0f, .24f, 0f);', 'holder.localPosition = new Vector3(0f, c.lid && c.lid.parent.name == "SupplyMesh" ? .31f : .24f, 0f);')
assert crates.read_text()==expected
spots={key:line.count('new Vector4(') for key,line in re.findall(r'\{ "(\w+)", (.*)',crates.read_text())}
for key in set(s[0] for s in sites):
    path=root/'Real'/(key+'.bytes')
    assert path.read_bytes()==original(path) and path.stat().st_size>1024,key
print('Preserved ordered sites:',len(sites),'including towers:',sum('Tower' in s[0] for s in sites),
      'crate slots:',sum(spots.get(s[0],0) for s in sites),
      'inside 150m:',sum(spots.get(s[0],0) for s in sites if math.hypot(float(s[2]),float(s[3])+10)<150))
print('Domain 4000 x 4000 m. Sample area above sea %.3f km2. Elevation %.2f to %.2f m.'%
      (np.sum(h>=-3.2)*6.25**2/1e6,h.min(),h.max()))
survey=np.asarray(Image.open(r/'Survey.png'))[::-1]
assert survey.shape==(2048,2048,3)
_,components=label(survey[:,:,0]>=128,structure=np.ones((3,3)))
assert components==1,components
roads=[]
crossings=[]
maxgrade=0
for a,b in links:
    length=np.linalg.norm(a-b)
    p=np.linspace(a,b,math.ceil(length)+1)
    roads.append(p)
    x,z=p.T
    y=height(x,z)
    u,v=np.rint((p+2000)*2047/4000).astype(int).T
    assert survey[v,u,0].min()>128,(a,b)
    # All five crossings are east-west. Intersect with the same linear centre and slope as River.cs.
    centre=np.interp(z,np.arange(-2000,2001,25),chan)
    if np.any((x-centre)[1:]*(x-centre)[:-1]<=0):
        assert a[1]==b[1],(a,b)
        k=math.floor((z[0]+2000)/25)
        half=24*math.hypot(1,(chan[k+1]-chan[k])/25)
        crossings.append(z[0])
        for sign in (-1,1):
            d=(x-centre)*sign
            end=centre+sign*(half+17)
            landing=height(end,z)+.018
            assert np.max(np.abs(landing-1.65)/17)<.1
            deck=1.65+(landing-1.65)*np.clip((d-half)/17,0,1)
            mask=(d>=0)&(d<half+17)
            assert (y[mask]<=deck[mask]+.01).all()
            y[mask]=deck[mask]
    grade=np.max(np.abs(np.diff(y)))*(len(p)-1)/length
    assert grade<.14,(a,b,grade)
    maxgrade=max(grade,maxgrade)
assert sorted(crossings)==[-1190,-150,30,150,875]
assert np.allclose(height(np.linspace(-1484,-796,341),np.full(341,1025.)),20)
dist=[]
roads=np.vstack(roads)
for key,size,x,z,yaw in sites:
    x,z=float(x),float(z)
    dist.append(cdist([[x,z]],roads).min())
    half=(.5 if key=="Bld_Tower" else .54)*1.25
    grid=np.linspace(-half,half,21)*float(size)
    u,v=np.meshgrid(grid,grid)
    k=math.radians(float(yaw))
    px=x+u*math.cos(k)+v*math.sin(k)
    pz=z-u*math.sin(k)+v*math.cos(k)
    q=height(px,pz)
    assert np.ptp(q)<.01 and q.min()>=0,(key,x,z,np.ptp(q))
    assert not cover[np.rint((pz+2000)/6.25).astype(int),np.rint((px+2000)/6.25).astype(int)].any(),key
assert max(dist)<47
print('Connected road mask. %d segments. %d bridge profiles. Maximum sampled grade %.2f%%.'%(len(links),len(crossings),100*maxgrade))
print('108 flat pads x 441 samples. Road centre distances %.1f to %.1f m.'%(min(dist),max(dist)))
zs=np.arange(-1660.,1660.,1.)
xs=np.interp(zs,np.arange(-2000,2001,25),chan)
assert height(xs,zs).max()<-2
# Evaluate the boat centres and bow/stern probes used by TrainingCar. Check plausible
# bank exit heights within both the boarding reach and the driver's search radius.
spawns=re.findall(r'RiverLaunch.Spawn\(root, [23], River.Centre\(.*?\)([-+][\d.]+)f, (-?[\d.]+)f, (-?[\d.]+)f\)', (c/'GameBootstrap.cs').read_text())
assert len(spawns)==2
for offset,z,yaw in spawns:
    z=float(z)
    x=np.interp(z,np.arange(-2000,2001,25),chan)+float(offset)
    a=math.radians(float(yaw))
    probe=np.array([-1.85,0,1.85])
    px,pz=x+probe*math.sin(a),z+probe*math.cos(a)
    assert np.abs(px-np.interp(pz,np.arange(-2000,2001,25),chan)).max()<7.8
    assert height(px,pz).max()<-.77
    gap=2.2+np.arange(8)*.85
    exits=height(x+math.cos(a)*gap,z-math.sin(a)*gap)
    assert ((exits>=-.49)&(exits<.6)).any()
print('Two boat spawns pass centre, bow, stern and bank height checks.')
print('Minimum modelled centre channel depth %.2f m.'%(-.55-height(xs,zs).max()))
rocks=np.fromfile(r/'Talus.bytes','<f4').reshape(-1,5)
assert np.isfinite(rocks).all() and (rocks[:,2]>0).all() and np.isin(rocks[:,4],range(4)).all()
for name in ['slate'+str(i) for i in range(4)]+['sedgeFan']:
    data=(root/'Forest'/(name+'.bytes')).read_bytes()
    n,m=struct.unpack_from('<ii',data)
    assert len(data)==8+20*n+2*m and m%3==0
    assert np.isfinite(np.frombuffer(data,'<f4',count=n*5,offset=8)).all()
    assert np.frombuffer(data,'<u2',offset=8+20*n).max()<n
for stem in ('HeadlandShingle','HeadlandSlate','HeadlandDuff'):
    for layer in ('diff','nor_gl','arm'):
        with Image.open(Path('Assets/WarZoneWorld/Materials')/stem/(stem.lower()+'_'+layer+'_1k.jpg')) as im:
            assert im.size==(1024,1024)
            im.verify()
for tex in ('headland_atlas','sedges'):
    with Image.open(root/'Forest'/(tex+'.png')) as im:
        assert im.getextrema()[3]==(0,255)
        assert im.width==im.height==(2048 if tex=='headland_atlas' else 512)
print(len(rocks),'rock placements. 5 indexed models and 9 PBR maps checked.')
total=0
with open(r/'Horizon.bytes','rb') as stream:
    for tile in range(64):
        n,m=struct.unpack('<ii',stream.read(8))
        ids=np.fromfile(stream,'<u2',n).astype(int)
        faces=np.fromfile(stream,'<u2',m).reshape(-1,3)
        assert m==3*(2*n-322) and faces.max()<n
        assert len(set(ids))==n and ids.max()<6561
        x,z=ids%81,ids//81
        assert ((x==0)|(x==80)|(z==0)|(z==80)).sum()==320
        p=np.c_[x,z][faces]
        u,v=p[:,1]-p[:,0],p[:,2]-p[:,0]
        area=u[:,1]*v[:,0]-u[:,0]*v[:,1]
        assert area.min()>0 and area.sum()==80*80*2
        sides=np.sort(np.vstack([faces[:,[0,1]],faces[:,[1,2]],faces[:,[2,0]]]),axis=1)
        _,freq=np.unique(sides[:,0].astype(int)*6561+sides[:,1],return_counts=True)
        assert freq.max()==2 and (freq==1).sum()==320
        total+=len(faces)
    assert stream.read()==b''
print('64 complete horizon tiles, 320 edge vertices each. Far triangles:',total,'vs full:',64*80*80*2)
print('PASS: offline data only. Unity play mode, real collision and device timing remain unverified.')
