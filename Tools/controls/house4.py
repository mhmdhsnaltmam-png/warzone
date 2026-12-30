"""Static GLB cross-sections, not a Unity or PhysX walk test. Run at repository root."""
from pathlib import Path
import numpy as np,struct,json,re
base=Path('Assets')
C=base/'Scripts/Core'
sites=re.findall(r'\("((?:Bld|Nb)_\w+)", ([\d.]+)f, (-?[\d.]+)f, (-?[\d.]+)f, ([\d.]+)f\)',(C/'GameBootstrap.cs').read_text())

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
    return [(v-origin)*scale for v,i in parts],[i for v,i in parts],mats
def tris(name):
    v,ids,mats=geom(name)
    return np.vstack([x[i] for x,i in zip(v,ids)])

name='Bld_House4'
assert (name,'9','-59','-116','270') in sites
v,ids,materials=geom(name)
T=tris(name)
assert len(T)<=25000
pane=v[materials.index('glass')][ids[materials.index('glass')]]
pane=pane[(pane[:,:,2].mean(1)<-3.5)&(pane[:,:,1].mean(1)<3)]
assert len(pane)==4
assert np.all(np.cross(pane[:,1]-pane[:,0],pane[:,2]-pane[:,0])[:,2]<0)
print('Bld_House4 at (-59,-116) yaw 270. Front lower glass faces -Z, reverse approach from inside.',len(T),'triangles')

# Intersect the original triangles with each probe line in local metres.
def section(axis,u,w):
    dims=[d for d in range(3) if d!=axis]
    a,b,c=T.transpose(1,0,2)
    e=b-a
    f=c-a
    i,j=dims
    det=e[:,i]*f[:,j]-f[:,i]*e[:,j]
    ok=abs(det)>1e-8
    a,e,f,det=a[ok],e[ok],f[ok],det[ok]
    s=((u-a[:,i])*f[:,j]-(w-a[:,j])*f[:,i])/det
    t=(e[:,i]*(w-a[:,j])-e[:,j]*(u-a[:,i]))/det
    return np.unique(np.round((a[:,axis]+e[:,axis]*s+f[:,axis]*t)[(s>=-1e-6)&(t>=-1e-6)&(s+t<=1.000001)],4))

radius,height,step=.3,1.8,.35
rise=[]
head=[]
margins=[]
for z in np.linspace(-5,-2,151):
    ys=section(1,0,z)
    below=ys[ys<.55]
    floor=max(below,default=0.)
    rise.append(floor)
    if len(ys[ys>.55]): head.append(min(ys[ys>.55])-floor)
    for y in np.linspace(floor+.3,floor+height-.3,7):
        xs=section(0,y,z)
        if len(xs): margins.append(min(abs(xs))-radius)
print('Centre route z=-5..-2 sampled at 2cm. Step heights', np.unique(np.diff(rise)),
      'min overhead',min(head),'min lateral margin per side',min(margins))
assert min(margins)>0 and min(head)>height and max(abs(np.diff(rise)))<=step
print('Table height intersection (y=1.335)',section(2,0,1.335).tolist())
stairs=[]
for z in np.arange(-3.0,1.75,.02):
    ys=section(1,-3.2,z)
    stairs.append(max(ys[ys<3.565],default=0))
print('Stair centre strip x=-3.2, highest horizontal hits',np.unique(stairs))
