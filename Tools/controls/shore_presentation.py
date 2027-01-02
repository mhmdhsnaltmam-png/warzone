"""Offline source/model tests for beach presentation and static scene footprint."""
from pathlib import Path
import hashlib,math,re,struct,sys
root=Path(__file__).resolve().parents[2]
shader=(root/'Assets/Resources/Shaders/IslandWater.shader').read_text()
scene=(root/'Assets/Scripts/Core/Fleet.cs').read_text()
assert 't*=1.22' in shader
assert 'OceanShoreFoam(coastShelf' in shader and 'OceanShoreFoam(shelf' in shader
assert 'smoothstep(0.,11.,shelf)' in shader
def sat(x): return min(1,max(0,x))
def sm(a,b,x):
    q=sat((x-a)/(b-a))
    return q*q*(3-2*q)
def foam(shelf,x,z,clock):
    t=clock*1.22
    broken=.5+.5*math.sin(x*.42-z*.27+t*.31)
    ripple=.24*math.sin(x*.61+z*.39-t*.62)
    phase=shelf*1.65+t*1.54+ripple
    crest=sat(.5+.5*math.cos(phase))**12
    edge=1-sm(.22,.83,abs(shelf-(.55+.38*math.sin(t*1.54)+ripple)))
    taper=(1-sm(2.2,7,shelf))*sm(-.6,.15,shelf)
    return sat((crest*.54+edge*.48)*taper*(.32+.68*broken))
n=0
for j in range(30):
    for k in range(30):
        for i in range(-5,101):
            y=foam(i*.1,j*.75,k*.8,j*.13)
            assert 0<=y<=1
            if i>=70: assert y==0
            n+=1
assert max(foam(1,0,0,t*.1) for t in range(50))-min(foam(1,0,0,t*.1) for t in range(50))>.1
print(f'PASS {n} modeled shoreline opacity/time checks; foam vanishes offshore')
asset=Path(sys.argv[1]) if len(sys.argv)>1 else root/'Assets/Resources/Headlands/Relief.bytes'
raw=asset.read_bytes()
assert len(raw)==641*641*2
assert hashlib.sha1(b'blob '+str(len(raw)).encode()+b'\0'+raw).hexdigest()=='cf818f8dcdc18cd5c06f497e8a0293aa9f241a77'
values=struct.unpack('<'+'h'*(641*641),raw)
def height(x,z):
    u=max(0,min(640,(x+2000)/6.25)); v=max(0,min(640,(z+2000)/6.25))
    i=min(639,int(u)); j=min(639,int(v));u-=i;v-=j
    q=j*641+i;a,b,c,d=[values[q+h] for h in [0,1,641,642]]
    return .01*(a+(b-a)*u+(c-a)*v if u+v<=1 else d+(c-d)*(1-u)+(b-d)*(1-v))
m=re.search(r'Ship = new Vector3\((-?[\d.]+)f,River.Ocean-.8f,(-?[\d.]+)f\)',scene)
assert m
x,z=map(float,m.groups())
# Conservative art bounding rectangle, beyond the existing deck dimensions.
samples=[height(x+a,z+b) for a in range(-90,91,2) for b in range(-25,26,2)]
assert all(h < -3.2-1.0 for h in samples)
print(f'PASS {len(samples)} conservative footprint samples: entirely above water, no terrain overlap')
print('Not a Unity compile or runtime render.')
