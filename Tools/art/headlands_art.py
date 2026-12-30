"""Original Headlands assets. Deterministic procedural art, no downloads.
Requires numpy, scipy and Pillow. Run from anywhere with Python 3.
"""
from pathlib import Path
import math, random, struct
import numpy as np
from scipy.ndimage import gaussian_filter as blur
from scipy.spatial import ConvexHull
from PIL import Image,ImageDraw
root=Path(__file__).resolve().parents[2]/'Assets'
dst=root/'Resources/Forest'
rng=np.random.default_rng(1549)
r=random.Random(667)
N=1024
def noise(scale,shape=(N,N)):
    a=blur(rng.normal(size=shape),scale,mode='wrap')
    return a/a.std()
def bitmap(a):
    return Image.fromarray(np.clip(a,0,255).astype('uint8'))
def pbr(name,height,color,rough):
    folder=root/'WarZoneWorld/Materials'/name
    folder.mkdir(exist_ok=True)
    def write(key,img):
        bitmap(img).save(folder/(name.lower()+'_'+key+'_1k.jpg'),quality=94,subsampling=0)
    d=blur(height,.65,mode='wrap')
    x=np.roll(d,1,1)-np.roll(d,-1,1)
    y=np.roll(d,-1,0)-np.roll(d,1,0)
    normal=np.stack([x,y,np.ones_like(x)*2],axis=-1)
    normal/=np.linalg.norm(normal,axis=-1,keepdims=True)
    occ=1-np.clip((blur(d,5,mode='wrap')-d)*.16,0,.57)
    write('diff',color)
    write('nor_gl',(normal+1)*127.5)
    write('arm',255*np.stack([occ,np.clip(rough,.45,.99),np.zeros_like(x)],axis=2))
def chips(count,size):
    # Tile both debris and the gradients across wrap edges.
    im=Image.new('L',(N,N));d=ImageDraw.Draw(im)
    for _ in range(count):
        x,y=r.randrange(N),r.randrange(N)
        a=r.random()*math.tau
        s=size*r.uniform(.16,1)**1.7
        ratio=r.uniform(.17,.84)
        poly=[]
        for i in range(7):
            b=i*math.tau/7
            u=math.cos(b)*s*r.uniform(.67,1)
            v=math.sin(b)*s*ratio
            poly.append((x+u*math.cos(a)-v*math.sin(a),y+v*math.cos(a)+u*math.sin(a)))
        k=r.randrange(80,256)
        for dx in (0,N if x<size else -N) if min(x,N-x)<size else (0,):
            for dy in (0,N if y<size else -N) if min(y,N-y)<size else (0,):
                d.polygon([(u+dx,v+dy) for u,v in poly],fill=k)
    return np.asarray(im)/255
for key,sand in [('HeadlandDuff',False),('HeadlandShingle',True)]:
    grit=noise(.45); drift=noise(14); patches=noise(37); grains=noise(1.5)
    peb=chips(6400 if sand else 3100,9 if sand else 14)
    litter=chips(4500,8)
    relief=grit*.36+grains*.52+drift*.88+peb*2.7+litter*.7
    tint=np.array([172,151,117] if sand else [101,84,58])
    c=tint+(grit*12+drift*8+grains*12+patches*7)[...,None]
    if not sand:
        c+=np.clip((patches+.6*drift),0,1)[...,None]*[-29,3,-15]
        c+=litter[...,None]*[51,34,13]
    c=c*(1-peb[...,None])+peb[...,None]*(np.array([129,120,103])+grit[...,None]*17)
    pbr(key,relief,c,.88+grit*.04-peb*.2)
# Bedding planes interrupted by weathering cracks.
y,x=np.mgrid[:N,:N]
# Broken sheet faces, locally differing sediment thickness. All terms tile on both axes.
warped=x*3+y*8+noise(27)*98+noise(4)*11
seam=noise((7,41))
bands=.26*np.sin(warped*math.tau/N)+np.tanh(.6*seam+.25*noise((19,69)))*.74
cracks=np.exp(-np.abs(noise(41)+noise(10)*.12+noise(2)*.03)*31)
plate=noise(9);grain=noise(.75)
h=plate*2+bands*2.7+noise(2)*.84+grain*.44-cracks*4
stone=np.array([105,100,91])+(plate*11+grain*13+bands*11-cracks*43)[...,None]
stone+=np.clip(noise(33)+bands,0,1)[...,None]*[14,4,-3]
pbr('HeadlandSlate',h,stone,.78+grain*.06)
bitmap(stone).save(dst/'slate.png')
# UV compatible botanical sheet. Open crowns, offset sprays and backlit leaf tips.
atlas=Image.new('RGBA',(2048,2048))
def tone(rgb,k):return tuple(max(0,min(255,int(i*k))) for i in rgb)+(255,)
def twig(d,x,y,ang,length,w,c):
    vx=math.cos(ang)*length;vy=math.sin(ang)*length
    end=(x+vx,y+vy)
    d.polygon([(x,y),(x+vx*.42-vy*w,y+vy*.42+vx*w),end,(x+vx*.6+vy*w,y+vy*.6-vx*w)],c)
    return end
timber=(95,72,47)
def spray(d,x,y,a,sz,pine,k):
    col=(60,88,55) if pine else (92,114,53)
    end=twig(d,x,y,a,sz,.021,tone(timber,k))
    count=26 if pine else 11
    for i in range(count):
        t=(i+.5)/count
        for sign in (-1,1):
            ang=a+sign*r.uniform(.48,1.37)
            twig(d,x+(end[0]-x)*t,y+(end[1]-y)*t,ang,
                sz*(.27 if pine else .39)*r.uniform(.45,1.2)*(1-.47*t),.075 if pine else .27,
                tone(col,k*r.uniform(.66,1.21)*(.88+t*.38)))
for pine in [False,True]:
    im=Image.new('RGBA',(1024,1024));d=ImageDraw.Draw(im)
    if pine:
        d.line((16,511,964,508),tone(timber,1),16)
        for i in range(31):
            for sign in (-1,1):
                x=33+i*28
                end=twig(d,x,511,sign*r.uniform(.76,1.45),r.uniform(265,391)*(1-.00074*x),.018,tone(timber,.84))
                for j in range(12):
                    t=j/12
                    spray(d,x+(end[0]-x)*t,511+(end[1]-511)*t,sign*r.uniform(.02,1.94),r.uniform(56,115),True,.77+i*.012)
    else:
        for j in range(17):
            a=math.tau*j/17
            length=r.uniform(225,358)
            twig(d,512,512,a,length,.021,tone(timber,.9))
            for i in range(17):
                l=length*(i+2)/19
                spray(d,512+l*math.cos(a),512+l*math.sin(a),a+r.uniform(-1.55,1.55),r.uniform(66,120),False,.73+i*.022)
    atlas.paste(im.resize((1000,1000),Image.Resampling.LANCZOS),(1036 if pine else 12,12))
for pine in [True,False]:
    im=Image.new('RGBA',(768,1024));d=ImageDraw.Draw(im)
    # Distant LOD uses asymmetric, branching crowns, with gaps between boughs.
    def stem(points,thick):
        for j,(a,b) in enumerate(zip(points,points[1:])):
            w=int(thick*(1-.8*j/(len(points)-1)))
            d.line((a,b),tone(timber,.66+j*.03),w)
            d.line((a,b),tone(timber,1.02),max(1,w//3))
    def tuft(x,y,angle,width,height,tint,n):
        for j in range(n):
            a=r.uniform(0,math.tau)
            dist=math.sqrt(r.random())
            u=math.cos(a)*dist
            v=math.sin(a)*dist
            px=x+width*u
            py=y+height*v
            spray(d,px,py,angle+r.uniform(-1.9,1.9),r.uniform(18,43) if pine else r.uniform(24,56),
                  pine,tint*(1-.19*v+.09*u)*r.uniform(.78,1.23))
    if pine:
        stem([(382,1012),(381,773),(401,566),(417,220),(418,57)],32)
        for i in range(31):
            t=i/31
            side=1 if i%2 else -1
            x=381+37*t
            y=790-713*t
            w=side*(243*(1-t)+17)*r.uniform(.67,1.12)
            path=[(x,y),(x+w*.43,y+26),(x+w,y+21-33*t)]
            stem(path,8)
            for j in range(7):
                k=(j+1)/7
                tuft(x+w*k,y+math.sin(k*2.4)*34-29*k*t,-1.55+side*.82,abs(w)*.18+7,22,.54+.38*k+.22*t,25)
        for j in range(16):
            tuft(391+24*j/16,690-621*j/16,-1.23,83-4.7*j,35,.72+.023*j,54)
    else:
        stem([(371,1016),(365,887),(393,725),(399,538),(360,296),(350,112)],45)
        for i,(cx,cy,w,h) in enumerate([(208,562,114,92),(540,510,126,90),(384,438,174,110),
                    (167,315,96,112),(553,292,99,83),(333,223,122,84),(396,118,99,61),
                    (260,398,84,78),(597,425,70,42),(450,289,88,94),(370,567,73,73)]):
            dx=cx-390
            joint=390+dx*.44,cy+111
            stem([(389,min(733,cy+274)),joint,(cx,cy)],16)
            for j in range(9):
                a=math.tau*j/9+r.random()*.5
                u=cx+math.cos(a)*w*r.uniform(.3,.92)
                v=cy+math.sin(a)*h*r.uniform(.27,.9)
                stem([(cx,cy),(u,v)],4)
                tuft(u,v,a,w*.5,h*.58,.92-.00037*cy-.11*math.sin(a)+r.uniform(-.08,.22),48)
            tuft(cx,cy,-1.57,w*.52,h*.59,.79+.012*i,70)
    atlas.paste(im.resize((744,1000),Image.Resampling.LANCZOS),(12 if pine else 780,1036))
bark=noise((46,4),(1024,512))
grain=noise((5,1),(1024,512))
atlas.paste(bitmap(np.array([99,78,58])+(bark*16+grain*13+noise(.6,(1024,512))*7-34*np.exp(-abs(bark)*7))[...,None]),(1536,1024))
atlas.save(dst/'headland_atlas.png')
blades=Image.new('RGBA',(512,512));d=ImageDraw.Draw(blades)
for i in range(140):
    x=r.uniform(70,442);bend=(x-256)*.23+r.uniform(-31,31)
    length=r.uniform(157,428)
    color=r.choice([(101,121,59),(143,136,70),(75,107,54),(125,128,55)])
    last=(x,510)
    for j in range(1,11):
        t=j/10
        p=x+bend*t*t,510-t*length
        d.line([last,p],tone(color,.54+.78*t),max(1,int((1-t)*7)))
        last=p
blades.save(dst/'sedges.png')
def pack(name,v,uv,tri):
    with (dst/(name+'.bytes')).open('wb') as f:
        f.write(struct.pack('<ii',len(v),len(tri)*3))
        for a in (v,uv):f.write(np.asarray(a,dtype='<f4').tobytes())
        f.write(np.asarray(tri,dtype='<u2').tobytes())
v=[];uv=[];tri=[]
for j in range(7):
    a=j*2.4
    x,z=math.cos(a),math.sin(a)
    rad=r.uniform(.024,.245);height=r.uniform(.17,.38);width=r.uniform(.16,.31)
    for k in range(3):
        t=k*.5
        for s in [-1,1]:
            v.append((x*(rad+.09*t*t)+z*width*s,t*height,z*(rad+.09*t*t)-x*width*s))
            uv.append(((s+1)/2,t))
        if k:
            i=len(v)-4;tri.extend([(i,i+2,i+1),(i+1,i+2,i+3)])
pack('sedgeFan',v,uv,tri)
for i in range(4):
    p=rng.normal(size=(85,3))
    p/=np.linalg.norm(p,axis=1)[:,None]
    p*=rng.uniform(.75,1,(len(p),1))
    p[:,1]=np.minimum(p[:,1],.57+.19*p[:,0])*(1-.13*i)
    p*=np.array([(.64,.6,.53),(.78,.49,.41),(.51,.82,.52),(.89,.41,.53)][i])
    if i%2:
        p[:,0]=np.clip(p[:,0]+p[:,1]*.4,-.59,.67)
        p[:,2]=np.clip(p[:,2],-.38,.36)
    hull=ConvexHull(p);v=[];uv=[];tri=[]
    for face,eq in zip(hull.simplices,hull.equations):
        q=p[face]
        if np.cross(q[1]-q[0],q[2]-q[0])@eq[:3]<0:q=q[::-1]
        tri.append((len(v),len(v)+1,len(v)+2));v.extend(q)
        uv.extend(np.delete(q,np.abs(eq[:3]).argmax(),axis=1)*.73+.5)
    pack('slate'+str(i),v,uv,tri)
