"""Offline checks only. Run from repository root alongside check_headlands.py."""
from pathlib import Path
import json, re, struct
import numpy as np

assets=Path('Assets/Resources')
src=Path('Assets/Scripts/Core')
code=(src/'Fleet.cs').read_text()
height=np.fromfile(assets/'Headlands/Relief.bytes','<i2').reshape(641,641)/100
sites=np.array([(float(x),float(z)) for x,z in re.findall(
    r'\("(?:Bld|Nb)_\w+", [\d.]+f, (-?[\d.]+)f, (-?[\d.]+)f,', (src/'GameBootstrap.cs').read_text())])
points=re.findall(r'new Vector3\(([-.\d]+)f?,0,([-.\d]+)f?\)',code.split('readonly string[]')[0])
assert len(points)==9 and len(sites)==108
for n,(x,z) in enumerate(points):
    p=np.array([float(x),float(z)])
    i,k=np.rint((p+2000)/6.25).astype(int)
    assert height[k,i]>0 and np.linalg.norm(sites-p,axis=1).min()>32
    if n: assert np.ptp(height[k-1:k+2,i-1:i+2])<.55
    else: assert height[k-14:k-3,i-16:i+17].max()<-.4
models=re.findall(r'"(aircraft_carrier|truck_\w+|ground_launcher)"',code)
assert len(models)==5
for name in models:
    data=(assets/'Real'/(name+'.bytes')).read_bytes()
    magic,version,size,n,typ=struct.unpack_from('<4s4I',data)
    assert magic==b'glTF' and version==2 and size==len(data)
    j=json.loads(data[20:20+n])
    assert not j.get('extensionsRequired')
    triangles=0
    for mesh in j['meshes']:
        for prim in mesh['primitives']:
            assert prim.get('mode',4)==4
            a=j['accessors'][prim.get('indices',prim['attributes']['POSITION'])]
            assert a['count']%3==0
            triangles+=a['count']//3
    print(name,triangles,'triangles')
    if name=='aircraft_carrier':
        assert triangles<25000
        bounds=[j['accessors'][p['attributes']['POSITION']] for m in j['meshes'] for p in m['primitives']]
        scale=160/(max(a['max'][0] for a in bounds)-min(a['min'][0] for a in bounds))
        assert 15<3.2*scale<15.6
print('8 sites, 1 shore and 5 models passed asset and relief checks')
