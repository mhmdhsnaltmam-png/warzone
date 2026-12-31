"""Check Blender FBX inventory, including source naming of little fingers."""
import json,sys
r=json.load(open(sys.argv[1]))
assert len(r)==10
for k,a in r.items():
    n,l,h,b,m=a['meshes']['model']
    assert l>.999 and h<1.001 and b==0 and m<=4
    assert all(side+finger+j in a['bones'] for side in ('Left','Right')
               for finger in ('Thumb','Index','Middle','Ring','Pinky')
               for j in ('Proximal','Intermediate','Distal'))
    print(k,n,l,h,m)
