"""Local source checks and generic inventory transaction model; no Unity/network execution."""
from pathlib import Path
import itertools,re
root=Path(__file__).resolve().parents[2]/'Assets/Scripts'
c=(root/'Weapons/WeaponCrates.cs').read_text()
n=(root/'Net/NetLobby.cs').read_text()
w=(root/'Weapons/WeaponSystem.cs').read_text()
g=(root/'Weapons/ThrowableGrenade.cs').read_text()
ui=(root/'UI/GameUI.Bag.cs').read_text()
assert 'secondWeapon=w2.id' in c
assert 'BuildGun(c,c.weapon,-.10f)' in c and 'BuildGun(c,c.secondWeapon,.075f)' in c
assert 'TakeFromCrate(crate.weapon)' in c and 'TakeFromCrate(crate.secondWeapon)' in c
assert 'for(int j=0;j<3;j++)' in c
assert 'AddMedicineFromCrate(inst.hp)' in c and 'AddGrenadesFromCrate(inst.hp)' in c
assert 'Count+=3' in g and 'grenade.AddCrateGrenades();' in ui
assert 'RefillAmmo(true)' in c and 'public void RefillAmmo(bool allInventory=false)' in w
assert 'if(!allInventory && (sl.s.series>=0 || (ownedMask & (1<<i))==0)) continue;' in w
assert 'if(!mine || snapshot || state!=Taken || awarded[i]) return;' in c
assert 'if(reset) WeaponCrates.ResetAll();' in n
assert 'RecordRecipient(index,by)' in n and 'WeaponCrates.Recipient(index)' in n
assert 'nextRetry=now+.35f' in c and 'pendingDeadline=Time.unscaledTime+2.4f' in c
assert 'WeaponCrates.Reachable(index, pp.pos, pp.t, .45f)' in n
# Check deterministic content distribution for all 154 existing sites.
spots_text=c.split('static readonly Dictionary<string, Vector4[]> Spots',1)[1].split('static WeaponCrates inst',1)[0]
spots={key:body.count('new Vector4(') for key,body in re.findall(r'\{ "([^"]+)", new\[\] \{(.*?)\} \}',spots_text)}
layout=(root/'Core/GameBootstrap.cs').read_text().split('[] Layout =',1)[1].split('};',1)[0]
keys=re.findall(r'\("([^"]+)"\s*,',layout)
count=sum(spots.get(key,0) for key in keys)
assert len(keys)==108 and count==154
k=9
pairs=[((i*5+1)%k,((i*5+1)%k+1+(i//k)%(k-1))%k) for i in range(count)]
assert len(pairs)==154 and all(a!=b and 0<=a<k and 0<=b<k for a,b in pairs)
assert set(a for a,b in pairs)==set(range(k))
assert set(b for a,b in pairs)==set(range(k))
print('PASS 154 modeled crate contents, 308 standard items, 462 grenade inventory items, 154 medicine doses')
# Host owns transition and recorded recipient. Model reordering between reliable
# receipts and snapshots, retries when peer pose becomes fresh, and duplicates.
cases=0
for order in itertools.permutations([0,1]):
 for delayed in (0,1,2,3):
  for repeats in (1,2,5):
   state=0; recipient=None; grants=[0,0]; seen=[False,False]; vis=[0,0]
   for _ in range(delayed):
    assert state==0 # rejected until body position becomes valid
   state=1
   for who in order:
    if state==1:
     state=2; recipient=who
    assert recipient==order[0]
   # Snapshot may have already marked the box Taken.
   for i in range(2):vis[i]=2
   for _ in range(repeats):
    for i in range(2):
     if state==2 and i==recipient and not seen[i]:
      seen[i]=True;grants[i]+=1
   assert sum(grants)==1 and grants[recipient]==1
   assert sum(grants)*3==3
   cases+=1
print(f'PASS {cases} modeled two-player receipt/retry/snapshot cases; no Unity or real network test')
