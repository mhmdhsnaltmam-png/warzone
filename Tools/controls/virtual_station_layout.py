"""Static fictional scene layout inventory, not simulation of any equipment."""
from pathlib import Path
import re,math,subprocess
root=Path(__file__).resolve().parents[2]
def read(name):return (root/name).read_text()
def array(s,name):return re.search(r'\b'+name+r'\s*=\s*\{(.*?)\};',s,re.S).group(1)
def vecs(body,dim):
 return [[float(v.strip().rstrip('f')) for v in item.split(',')] for item in re.findall(r'new Vector'+str(dim)+r'\(([^)]*)\)',body)]
fleet='Assets/Scripts/Core/Fleet.cs'
s=read(fleet)
old=subprocess.check_output(['git','show','a45e697:'+fleet],cwd=root,text=True)
assert s.replace(array(s,'Points'),'<scene layout>')==old.replace(array(old,'Points'),'<scene layout>')
points=vecs(array(s,'Points'),3)[1:]
original=vecs(array(old,'Points'),3)[1:]
towns=vecs(array(read('Assets/Scripts/Core/HeadlandRoutes.cs'),'Towns'),2)+[[0,0]]
def region(x,z):
 return min(range(len(towns)),key=lambda j:math.hypot(x-towns[j][0],z-towns[j][1]))
counts=[sum(region(x,z)==j for x,y,z in points) for j in range(len(towns))]
assert counts==[1,1,1,1,1,1,1,2]
assert len(points)==9 and len(set(tuple(p) for p in points))==9
assert sum(p in original for p in points)==7
layout=read('Assets/Scripts/Core/GameBootstrap.cs').split('[] Layout =',1)[1].split('};',1)[0]
buildings=[[float(v.rstrip('f')) for v in g.groups()] for g in re.finditer(r'\("[^"]+"\s*,\s*([-+\d.f]+)\s*,\s*([-+\d.f]+)\s*,\s*([-+\d.f]+)\s*,\s*([-+\d.f]+)\s*\)',layout)]
for x,y,z in points:
 if [x,y,z] in original:continue
 assert abs(x)<1850 and abs(z)<1850
 assert all(math.hypot(x-bx,z-bz)>size*.8+12 for size,bx,bz,_ in buildings)
print('PASS static virtual scenery inventory: seven named areas x1, training x2; original scene objects preserved except one relocation')
print('PASS no changes outside scene location data; no runtime Unity or terrain rendering check')
