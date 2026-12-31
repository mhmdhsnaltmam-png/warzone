"""Local-space GLB probes. Candidate coordinates are estimates, not verified doors."""
from pathlib import Path
import numpy as np,struct,json,re,math
base=Path('Assets')
C=base/'Scripts/Core'
sites=re.findall(r'\("((?:Bld|Nb)_\w+)", ([\d.]+)f, (-?[\d.]+)f, (-?[\d.]+)f, ([\d.]+)f\)',(C/'GameBootstrap.cs').read_text())
keys=sorted(set(s[0] for s in sites))
drops={name:float(f) for name,f in re.findall(r'\{ "([^"]+)", ([0-9.]+)f \}',(C/'ShowcaseProps.cs').read_text())}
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
    return [(v-origin)*scale-[0,drops.get(name,0),0] for v,i in parts],[i for v,i in parts],mats
def tris(name):
    v,ids,mats=geom(name)
    return np.vstack([x[i] for x,i in zip(v,ids)])
# axis to exterior, transverse center, wall coordinate (signed), finish floor
spec={
'Bld_Brick':[('z',0,7.1,1.14),('-z',1.24,-7.1,1.14)],
'Bld_House1':[('-z',-.1,-4.25,.45)],
'Bld_House2':[('-z',0,-3.6,.45)],
'Bld_House3':[('-z',-.82,-4.1,.45)],
'Bld_House4':[('-z',0,-3.5,.45)],
'Bld_Office':[('z',0,5.53,.30),('-z',-.98,-5.65,.30)],
'Bld_Tower':[('z',-.7,3.1,.14)],
'Nb_Blue':[('z',.72,3.3,0)],
'Nb_Clinic':[('z',.55,5.98,.45)],
'Nb_Container':[('-z',-2.9,-5.95,.3)],
'Nb_Garage':[('z',0,5.8,.15)],
'Nb_Garden':[('z',.25,3.25,.45)],
'Nb_Gas':[('z',.45,-2.5,.20)],
'Nb_Green':[('z',-2,-.2,.3)],
'Nb_HangarGray':[('z',0,7,.06)],
'Nb_HangarRed':[('z',2.4,6.5,.06)],
'Nb_HangarGreen':[('z',0,6.5,.06)],
'Nb_HangarRust':[('z',0,7,.06)],
'Nb_HangarTeal':[('z',-2.3,7,.06)],
'Nb_Navy':[('z',0,2,.35)],
'Nb_Outpost':[('z',0,6.5,.23)],
'Nb_Restaurant':[('-x',-.95,-5.5,.3)],
'Nb_Santorini':[('-z',2,-1,.25)],
'Nb_Station':[('z',1.3,6.4,.1)],
'Nb_Terracotta':[('z',0,3.25,.25)],
'Nb_TowerE':[('z',3.4,4.5,.3)],
'Nb_TwoStory':[('z',-3.1,5.65,.15)],
'Nb_Villa':[('z',1.3,4.1,.4)],
'Nb_VillaE':[('-z',-.5,-7,.45)]}
def hits(T,x,z):
    a=T[:,0];e=T[:,1]-a;f=T[:,2]-a;det=e[:,0]*f[:,2]-f[:,0]*e[:,2]
    ok=abs(det)>1e-8
    a,e,f,det=a[ok],e[ok],f[ok],det[ok]
    u=((x-a[:,0])*f[:,2]-(z-a[:,2])*f[:,0])/det
    v=(e[:,0]*(z-a[:,2])-e[:,2]*(x-a[:,0]))/det
    ok=(u>=-1e-5)&(v>=-1e-5)&(u+v<=1.00001)
    return (a[:,1]+e[:,1]*u+f[:,1]*v)[ok]
def relative(T,door):
    axis,x,z,y=door
    c=T.copy() if axis[-1]=='z' else T[:,:,[2,1,0]].copy()
    c[:,:,[0,2]]-=[x,z]
    if axis.startswith('-'):c[:,:,2]*=-1
    return c
assert len(sites)==108 and len(keys)==len(spec)==29
assert sum('Tower' in s[0] for s in sites)==22
for name in keys:
    vertices,parts,mats=geom(name)
    assert max(map(len,parts)) <= (40000 if name.startswith("Nb_Hangar") else 25000)
    for door in spec[name]:
        c=relative(tris(name),door)
        def floor_at(d):
            y=hits(c,0,d)
            return max([0]+list(y[y<1.5]))
        print(name,door[0],sum(s[0]==name for s in sites),'centre Y at -1,0,1,2,3m',
              np.round([floor_at(i) for i in range(-1,4)],3))
        if name!='Bld_Brick': continue
        matched=[]
        for k,v in zip(mats,vertices):
            x,y,z=np.ptp(v,axis=0)/[1.08,1,1.08]
            if z>0 and .05<y/z<.07 and 1<x/z<1.05: matched.append(k)
        assert matched==['concrete']
        for offset in [-.75,0,.75]:
            before=[];after=[]
            for d in np.arange(3.25,1.22,-.01):
                h=hits(c,offset,d)
                y=max([0]+list(h[h<1.5]))
                before.append(y)
                after.append(max([y]+[.286*(i+1) for i in range(3)
                    if abs(7.1+d-(9.84-.425*i))<=.213]))
            old=max(np.diff(before));new=max(np.diff(after))
            print('Brick rise',offset,old,new)
            assert old>.35 and new<.35
