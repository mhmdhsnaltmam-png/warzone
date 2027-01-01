"""Precut permanent entrances in the original building triangles, with no GLB replacement.

Run from project root. Binary WZD2 records only changed primitives. Unaltered vertices
are reused. New ones reference a source triangle plus two barycentric weights to keep
UVs, normals and the existing baked room occlusion. Approach and reveal meshes are
stored once per model in legacy placement metres.
"""
from pathlib import Path
import struct
import numpy as np
from building_geometry import base, geom, keys

# Outward direction, centre on the other axis, wall plane, floor, landing depth,
# ramp end, optional reveal depth interval. Distances in the old site coordinates.
# Open bays keep their existing full width. Jambs only where cutting a narrow wall.
doors = {
    'Bld_Brick': [('z',0,7.1,1.14,1.45,4.8),('-z',1.24,-7.1,1.14,1.45,4.8)],
    'Bld_House1': [('-z',-.1,-4.25,.45,.39,2.1,(-.32,.14)),('z',-2.14,3.1,.45,.87,2.6,(-.24,.2))],
    'Bld_House2': [('-z',0,-3.6,.45,.42,2.1,(-.2,.24)),('z',-1.895,3.61,.45,.42,2.1,(-.24,.24))],
    'Bld_House3': [('-z',-1.54,-4.1,.45,.46,2.2,(-.16,.29)),('z',2.1,3,.45,.86,2.6,(-.3,.18))],
    'Bld_House4': [('-z',0,-3.5,.45,.47,2.1,(-.12,.35)),('z',1.65,3.52,.45,.47,2.1,(-.24,.24))],
    'Bld_Office': [('z',0,5.53,.3,.9,2.2),('-z',-.98,-5.65,.3,.9,2.2,(-.12,.36))],
    'Bld_Tower': [('z',-.7,3.1,.34,1.05,2.55,(-.28,.18))],
    'Nb_Blue': [('z',.72,3.3,.45,1.48,4.1)],
    'Nb_Clinic': [('z',.55,5.98,.45,.72,2.45)],
    'Nb_Container': [('-z',-2.9,-6.98,.3,.34,1.75,(-.2,.32))],
    'Nb_Garage': [('z',0,5.8,.15,.26,1.15)],
    'Nb_Garden': [('z',.25,3.25,.45,.3,1.94)],
    'Nb_Gas': [('z',.29,-2.5,.21,.26,2.7)],
    'Nb_Green': [('z',-2,-.2,.45,1.54,3.15,(-.2,.15))],
    'Nb_HangarGray': [('z',0,7,.06,.28,1.1)],
    'Nb_HangarRed': [('z',2.4,6.5,.06,.28,1.1)],
    'Nb_HangarGreen': [('z',0,6.5,.06,.28,1.1)],
    'Nb_HangarRust': [('z',0,7,.06,.28,1.1)],
    'Nb_HangarTeal': [('z',-2.3,7,.06,.28,1.1)],
    'Nb_Navy': [('z',0,2,.6,1.15,4.2)],
    'Nb_Outpost': [('z',0,6.5,.25,1.4,2.6)],
    'Nb_Restaurant': [('-x',-.95,-5.5,.3,.55,2.8)],
    'Nb_Santorini': [('-z',1.72,-1,.08,.4,1.2,(-.18,.32))],
    'Nb_Station': [('z',1.3,6.4,.2,.5,1.43)],
    'Nb_Terracotta': [('z',0,3.25,.08,.34,3.6,(-.18,.18))],
    'Nb_TowerE': [('z',3.4,4.5,.45,1.32,3.2)],
    'Nb_TwoStory': [('z',-3.02,5.65,.15,.35,1.22)],
    'Nb_Villa': [('z',1.3,4.1,.45,2,3.8)],
    'Nb_VillaE': [('-z',-.5,-7,.45,.36,2.15,(-.41,.14))],
}

# Some approaches land on a raised court instead of the island terrain.
courts={'Nb_Navy':.03,'Nb_Terracotta':.02,'Nb_Gas':0.,'Nb_Garden':0.,'Nb_Santorini':0.}

def local(p, door):
    axis,u,z=door[:3]
    q=np.array(p,dtype=float).copy()
    q[...,0]+=u
    q[...,2]=z+(-1 if axis.startswith('-') else 1)*q[...,2]
    return q if axis[-1]=='z' else q[...,[2,1,0]]

def halfwidth(key):
    return 1.22 if 'Hangar' in key else .86

def walls(key):
    # Cut matching render/physics voids. Preserve the indoor slab up to the ramp.
    w=halfwidth(key)
    for d in doors[key]:
        floor,sill,end=d[3:6]
        for a,b,h in [(-.38 if key.startswith("Bld_House") or key=="Bld_Tower" else -1.12,sill,floor+.004),(sill,end,-.12)]:
            box=local([[-w,h,a],[w,floor+2.36,b]],d)
            yield box.min(0),box.max(0)

def subtract(poly,lo,hi):
    # Sutherland-Hodgman. Emit each outside piece once and discard the inside.
    if any(max(p[i] for p in poly)<=lo[i]+1e-7 or min(p[i] for p in poly)>=hi[i]-1e-7 for i in range(3)):
        return [poly]
    result=[]
    for i in (0,2,1):
        for edge,side in ((lo[i],1),(hi[i],-1)):
            outside=[];inside=[]
            for a,b in zip(poly[-1:]+poly[:-1],poly):
                sa=(a[i]-edge)*side; sb=(b[i]-edge)*side
                if (sa<0)!=(sb<0):
                    cross=a+(b-a)*(sa/(sa-sb))
                    outside.append(cross);inside.append(cross)
                (inside if sb>=0 else outside).append(b)
            if len(outside)>=3: result.append(outside)
            if len(inside)<3:return result
            poly=inside
    return result

def clip(v,ids,boxes):
    tris=v[ids]
    lo,hi=tris.min(1),tris.max(1)
    edit=np.zeros(len(tris),bool)
    for a,b in boxes:
        edit |= ((lo<b-1e-7)&(hi>a+1e-7)).all(1)
    if not edit.any():return None
    weights=[]; result=ids[~edit].tolist()
    for i in np.flatnonzero(edit):
        tri=tris[i]
        poly=list(np.column_stack([tri,np.eye(3)]))
        pieces=[poly]
        for a,b in boxes:
            pieces=[p for piece in pieces for p in subtract(piece,a,b)]
        for piece in pieces:
            new=[]
            for p in piece:
                w=p[3:]
                if w.max()>1-1e-9:new.append(int(ids[i,w.argmax()]))
                else:
                    new.append(len(v)+len(weights))
                    weights.append((*ids[i],w[1],w[2]))
            for k in range(2,len(new)):
                a,b,c=(piece[j][:3] for j in (0,k-1,k))
                if np.linalg.norm(np.cross(b-a,c-a))>1e-7:
                    result.append([new[0],new[k-1],new[k]])
    assert len(v)+len(weights)<65535
    return weights,np.asarray(result,dtype='<u2').reshape(-1,3)

def approach(name):
    verts=[];faces=[]
    # Quads wound for the Unity local frame. UV units are metres.
    def quad(points,normal):
        p=local(points,d)
        n=local(normal,d)-local([0,0,0],d)
        count=len(verts)
        s=np.linalg.norm(p[1]-p[0]);t=np.linalg.norm(p[3]-p[0])
        for q,uv in zip(p,[(0,0),(s,0),(s,t),(0,t)]):
            verts.append((*q,*uv))
        forward=np.dot(np.cross(p[1]-p[0],p[2]-p[0]),n)>0
        for tri in ((0,1,2),(0,2,3)):
            faces.append([count+i for i in (tri if forward else tri[::-1])])
    def block(a,b,bottom,top,start,end):
        for x,n in ((a,-1),(b,1)):
            quad([(x,bottom,start),(x,top,start),(x,top,end),(x,bottom,end)],(n,0,0))
        for z,n in ((start,-1),(end,1)):
            quad([(a,bottom,z),(b,bottom,z),(b,top,z),(a,top,z)],(0,0,n))
        for y,n in ((bottom,-1),(top,1)):
            quad([(a,y,start),(b,y,start),(b,y,end),(a,y,end)],(0,n,0))
    w=halfwidth(name)
    for d in doors[name]:
        y,s,e=d[3:6];top=y+.018
        # Keep a single continuous walk surface. Skirts close the exposed slab.
        bottom=courts.get(name,0. if 'Hangar' in name else -.075)
        for a,b,ya,yb in ((-.66,s,top,top),(s,e,top,bottom)):
            quad([(-w,ya,a),(w,ya,a),(w,yb,b),(-w,yb,b)],(0,1,0))
            for x,n in ((-w,-1),(w,1)):
                quad([(x,ya,a),(x,yb,b),(x,-.13,b),(x,-.13,a)],(n,0,0))
        if len(d)>6:
            u,v=d[6]
            for x in (-w,w):
                block(x-.052,x+.052,top-.03,y+2.36,u,v)
            block(-w-.052,w+.052,y+2.28,y+2.405,u,v)
    return np.asarray(verts,dtype='<f4'),np.asarray(faces,dtype='<u2')

# Only paint vertical masonry/panels looking into covered space. Keep the
# original exterior, glass, furnishings, roof, floors and trim materials.
surfaces=set('plaster cabin blue cwhite cgreen panel sage wall skin navy armor cream terra pink'.split())
def paint(vertices,indices,mats):
    triangles=np.vstack([v[t] for v,t in zip(vertices,indices)])
    a,b,c=triangles.transpose(1,0,2)
    normals=np.cross(b-a,c-a)
    roof=triangles[(abs(normals[:,1])>.02)&(np.ptp(triangles[:,:,1],axis=1)<.15)]
    a,b,c=roof.transpose(1,0,2)
    u,v=b-a,c-a
    det=u[:,0]*v[:,2]-v[:,0]*u[:,2]
    def covered(p):
        dx,dz=p[0]-a[:,0],p[2]-a[:,2]
        x=(dx*v[:,2]-dz*v[:,0])/det
        y=(dz*u[:,0]-dx*u[:,2])/det
        return np.any((x>=0)&(y>=0)&(x+y<=1)&(a[:,1]>p[1]+.1))
    masks=[]
    for part,(points,ids,mat) in enumerate(zip(vertices,indices,mats)):
        if mat not in surfaces:continue
        t=points[ids]
        n=np.cross(t[:,1]-t[:,0],t[:,2]-t[:,0])
        area=np.linalg.norm(n,axis=1)
        selected=np.zeros(len(ids),bool)
        for j in np.flatnonzero((abs(n[:,1])<.05*area)&(area>.008)&(np.ptp(t[:,:,1],axis=1)>.23)):
            p=t[j].mean(axis=0)
            normal=n[j]/area[j]
            selected[j]=covered(p+.16*normal) and covered(p+1.05*normal)
        mask=np.zeros(len(points),np.uint8)
        mask[ids[selected]]=255
        mask[ids[~selected]]=0
        if mask.any():masks.append(struct.pack('<BH',part,len(points))+mask.tobytes())
    assert masks, mats
    return bytes([len(masks)])+b''.join(masks)

def bake():
    assert set(keys)==set(doors)
    data=bytearray(b'WZD2'+bytes([len(keys)]))
    for key in keys:
        factor,vertices,indices,mats=geom(key)
        changes=[]
        for part,(v,ids) in enumerate(zip(vertices,indices)):
            cut=clip(v,ids,list(walls(key)))
            if cut is None:continue
            weights,new=cut
            changes.append(struct.pack('<BHiiH',part,len(v),ids.size,new.size,len(weights))+
                           b''.join(struct.pack('<HHHff',*w) for w in weights)+new.tobytes())
        v,t=approach(key)
        payload=paint(vertices,indices,mats)+b''.join(changes)+struct.pack('<fHH',factor,len(v),t.size)+v.tobytes()+t.tobytes()
        size=(base/'Resources/Real'/(key+'.bytes')).stat().st_size
        data.extend(bytes([len(key)])+key.encode()+struct.pack('<iBBi',size,len(vertices),len(changes),len(payload))+payload)
    print(len(keys),'buildings,',sum(map(len,doors.values())),'entrances,',len(data),'bytes')
    return data
if __name__=='__main__':
    (base/'Resources/Headlands/Entrances.bytes').write_bytes(bake())
