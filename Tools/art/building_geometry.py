"""Decode the single-node building GLBs in the same coordinate system as GlbLoader.
Units are metres after the legacy width adjustment and foundation drop, before expansion.
Run the entry tools from the repository root. Requires NumPy.
"""
from pathlib import Path
import numpy as np,struct,json,re,math
base=Path('Assets')
C=base/'Scripts/Core'
sites=re.findall(r'\("((?:Bld|Nb)_\w+)", ([\d.]+)f, (-?[\d.]+)f, (-?[\d.]+)f, ([\d.]+)f\)',(C/'GameBootstrap.cs').read_text())
keys=sorted(set(s[0] for s in sites))
drops={name:float(f) for name,f in re.findall(r'\{ "([^"]+)", ([0-9.]+)f \}',(C/'ShowcaseProps.cs').read_text())}
spots={name:[tuple(float(q.strip().rstrip('f')) for q in tup.split(',')) for tup in re.findall(r'new Vector4\((.*?)\)',line)] for name,line in re.findall(r'\{ "(\w+)", (.*)',(base/'Scripts/Weapons/WeaponCrates.cs').read_text())}
def geom(name):
    raw=(base/'Resources/Real'/(name+'.bytes')).read_bytes()
    n=struct.unpack_from('<I',raw,12)[0]
    j=json.loads(raw[20:20+n]);buf=raw[28+n:]
    def accessor(k,width):
        a=j['accessors'][k];v=j['bufferViews'][a['bufferView']]
        assert not v.get('byteStride')
        return np.frombuffer(buf,{5126:'<f4',5123:'<u2',5125:'<u4'}[a['componentType']],a['count']*width,v.get('byteOffset',0)+a.get('byteOffset',0)).reshape(-1,width)
    parts=[];mats=[]
    for p in j['meshes'][j['nodes'][0]['mesh']]['primitives']:
        xyz=accessor(p['attributes']['POSITION'],3)*[-1.,1.,1.]
        ind=(accessor(p['indices'],1) if 'indices' in p else np.arange(len(xyz))).reshape(-1,3)
        parts.append((xyz,ind[:,[0,2,1]]))
        mats.append(j['materials'][p['material']].get('name','-'))
    vertices=np.vstack([p[0] for p in parts])
    origin=(vertices.min(axis=0)+vertices.max(axis=0))*.5
    origin[1]=vertices[:,1].min()
    extent=max(np.ptp(vertices,axis=0)[::2])
    sizes=set(float(s[1]) for s in sites if s[0]==name)
    assert len(sizes)==1
    size=sizes.pop();width=1 if name=='Bld_Tower' else 1.08
    scale=np.array([width,1,width])*size/extent
    return extent/size,[(v-origin)*scale-[0,drops.get(name,0),0] for v,i in parts],[i for v,i in parts],mats
def tris(name):
    _,v,ids,mats=geom(name)
    return np.vstack([x[i] for x,i in zip(v,ids)])
