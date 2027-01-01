"""Verify the shipped WZD2 triangle data and walk corridors. Offline geometry, not PhysX."""
import io,struct,math,sys,csv
from pathlib import Path
import numpy as np
from building_geometry import geom,base,keys,spots,sites
from bake_entrances import doors,bake,local,courts

def read():
    data=(base/'Resources/Headlands/Entrances.bytes').read_bytes()
    assert data==bake(),'stale geometry'
    f=io.BytesIO(data)
    def unpack(fmt):return struct.unpack('<'+fmt,f.read(struct.calcsize('<'+fmt)))
    assert unpack('4sB')==(b'WZD2',len(keys))
    for k in keys:
        key=f.read(unpack('B')[0]).decode()
        size,num,changed,length=unpack('iBBi')
        end=f.tell()+length
        assert key==k and (base/'Resources/Real'/(k+'.bytes')).stat().st_size==size
        factor,v,idx,mats=geom(key)
        assert len(v)==num
        before=np.vstack([p[t] for p,t in zip(v,idx)])
        painted=set()
        for _ in range(unpack('B')[0]):
            part,n=unpack('BH')
            assert n==len(v[part]) and part not in painted
            mask=np.frombuffer(f.read(n),np.uint8)
            assert set(mask)<={0,255} and (mask[idx[part]]==255).all(axis=1).any(),(key,mats[part])
            painted.add(part)
        assert painted,key
        for i in range(changed):
            part,old,n,nt,added=unpack('BHiiH')
            assert old==len(v[part]) and n==idx[part].size and nt%3==0
            new=[]
            for j in range(added):
                a,b,c,y,z=unpack('HHHff')
                assert max(a,b,c)<old and min(y,z,1-y-z)>=-.0001
                new.append(v[part][a]*(1-y-z)+v[part][b]*y+v[part][c]*z)
            if new:v[part]=np.vstack([v[part],new])
            idx[part]=np.frombuffer(f.read(nt*2),'<u2').reshape(-1,3)
            assert not nt or idx[part].max()<len(v[part])
            assert nt//3<=(40000 if key.startswith('Nb_Hangar') else 25000)
        units,n,nt=unpack('fHH')
        assert abs(units/factor-1)<1e-5
        p=np.frombuffer(f.read(n*20),'<f4').reshape(n,5)
        t=np.frombuffer(f.read(nt*2),'<u2').reshape(-1,3)
        assert f.tell()==end and t.max()<n
        ramp=p[t,:3]
        deck=ramp[np.ptp(ramp[:,:,1],axis=1)<.0001]
        assert len(deck)>=2
        after=np.vstack([q[u] for q,u in zip(v,idx)]+[ramp])
        assert np.isfinite(after).all()
        yield key,before,after
    assert not f.read()

def relative(T,door):
    axis,x,z=door[:3]
    c=T.copy() if axis[-1]=='z' else T[:,:,[2,1,0]].copy()
    c[:,:,[0,2]]-=[x,z]
    if axis.startswith('-'):c[:,:,2]*=-1
    return c

def intersects(poly,limits):
    # Clip every triangle against all six planes, including triangles spanning the
    # entire passage without a vertex inside it. A contact at the boundary is allowed.
    for i,(lo,hi) in enumerate(limits):
        for edge,sign in ((lo,1),(hi,-1)):
            clipped=[]
            for a,b in zip(poly[-1:]+poly[:-1],poly):
                sa=(a[i]-edge)*sign;sb=(b[i]-edge)*sign
                if (sa<0)!=(sb<0):clipped.append(a+(b-a)*(sa/(sa-sb)))
                if sb>=0:clipped.append(b)
            if not clipped:return False
            poly=clipped
    return True

def blockers(T,d,scale,ground,tip,half=.68,head=2.05):
    f,s,e=d[3:6];top=f+.018
    result=[]
    q=relative(T,d)
    # Vertical prisms on a piecewise-linear support surface.
    cross=s+(e-s)*(top-ground)/(top-tip)
    for start,end,base_y,finish in [(-1.28,s,top,top),(s,cross,top,ground),(cross,e+.8,ground,ground)]:
        a=q[((q[:,:,0].min(1)<half/scale)&(q[:,:,0].max(1)>-half/scale)&
             (q[:,:,2].min(1)<end)&(q[:,:,2].max(1)>start))]
        if not len(a):continue
        check=a.copy()
        check[:,:,1]-=base_y+(a[:,:,2]-start)*(finish-base_y)/(end-start)
        volume=((-half/scale,half/scale),(.06/1.12,head/1.12),(start,end))
        for i in np.flatnonzero((check[:,:,1].max(1)>volume[1][0])&(check[:,:,1].min(1)<volume[1][1])):
            if intersects(list(check[i]),volume):
                result.append(a[i])
    return result

def support(T,x,z):
    a=T[:,0];e=T[:,1]-a;f=T[:,2]-a;det=e[:,0]*f[:,2]-f[:,0]*e[:,2]
    valid=np.abs(det)>1e-8
    a,e,f,det=a[valid],e[valid],f[valid],det[valid]
    u=((x-a[:,0])*f[:,2]-(z-a[:,2])*f[:,0])/det
    v=(e[:,0]*(z-a[:,2])-e[:,2]*(x-a[:,0]))/det
    return (a[:,1]+e[:,1]*u+f[:,1]*v)[(u>=-1e-6)&(v>=-1e-6)&(u+v<=1.000001)]

def main():
    rows=[];issues=0
    for key,before,after in read():
        scale=1.10 if key.startswith('Nb_Hangar') else 1.16
        ground=(.1 if key=='Bld_Tower' else -.05)/1.12
        tip=courts.get(key,0. if "Hangar" in key else -.075)
        ground=max(ground,tip)
        n=sum(x[0]==key for x in sites)
        for d in doors[key]:
            q=relative(after,d)
            q=q[(q[:,:,0].min(1)<.24)&(q[:,:,0].max(1)>-.24)&(q[:,:,2].min(1)<d[5]+1)&(q[:,:,2].max(1)>-1.6)]
            bad=blockers(after,d,scale,ground,tip)
            f,s,e=d[3:6]
            thick=[]
            for i in np.linspace(-1.42,e+.6,102):
                y=max(ground,f+.018-(f+.018-tip)*max(0,i-s)/(e-s))
                for x in (-.23,0,.23):
                    h=support(q,x,i)
                    thick.append(min([abs(ground-y)]+list(abs(h-y))))
            clearance=max(thick)*1.12
            if bad or clearance>.16:
                issues+=1
                print(key,d[0],len(bad),'mismatch',round(clearance,3),
                      [(np.min(t,axis=0).round(2).tolist(),np.max(t,axis=0).round(2).tolist()) for t in bad[:2]])
            for x,y,z,a in spots.get(key,[]):
                # The nearest supporting surface (mesh or ground) must still be present.
                levels=support(after,x,z)
                assert min([abs(y+.05/1.12)]+list(abs(levels-y)))*1.12 < .075,(key,x,y,z)
                p=relative(np.array([[[x,y,z]]]),d)[0,0]
                a=math.radians(a)
                wide=.75 if key.startswith('Nb_') else .65
                deep=.35 if key.startswith('Nb_') else .25
                w=abs(math.cos(a))*wide+abs(math.sin(a))*deep
                depth=abs(math.cos(a))*deep+abs(math.sin(a))*wide
                if d[0][-1]=='x':w,depth=depth,w
                if abs(p[0])*scale<w+.68 and -1.28-depth/scale<p[2]<e+.8+depth/scale:
                    print(key,'crate on approach',p);issues+=1
            rows.append([key,n,*d[:3],scale,1.12,round(math.degrees(math.atan((f+.018-tip)*1.12/((e-s)*scale))),1),round(clearance,4),len(bad)])
    if len(sys.argv)>1:
        with open(sys.argv[1],'w',newline='') as file:
            writer=csv.writer(file)
            writer.writerow('model sites facing centre wall widthScale heightScale slopeDeg supportDeviationM obstructions'.split())
            writer.writerows(rows)
    print(len(rows),'corridors,',sum(r[1] for r in rows),'placement routes,',issues,'issues')
    assert not issues
if __name__=='__main__':main()
