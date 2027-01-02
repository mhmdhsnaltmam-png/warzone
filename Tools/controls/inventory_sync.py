"""Offline protocol and lifecycle models. No NGO runtime, device, or Unity simulation."""
from pathlib import Path
import itertools,struct
root=Path(__file__).resolve().parents[2]/'Assets/Scripts'
def read(path): return (root/path).read_text()
src=read('Net/NetLobby.Inventory.cs')
net=read('Net/NetLobby.cs')
crates=read('Weapons/WeaponCrates.cs')
for guard in ['epoch!=roundId','peer.Connection!=connection','revision>peer.Revision',
              'bagCacheRevision>revision','bagCacheRound==epoch','bagCacheSession==bagScope',
              'if((received & ~peer.Issued[i])!=0) return;',
              'if((peer.Values[ReceiptStart+i] & ~received)!=0) return;',
              'sender!=NetworkManager.ServerClientId','nm.ConnectedClients.ContainsKey(account.Owner)',
              'WeaponCrates.RestoreReceipt(index)','WeaponCrates.Apply(index,WeaponCrates.Taken,true,false,true)',
              'if(kind!=BagResume || bagReady','r.Length-r.Position!=4*BagWords',
              'BagSlots=Arsenal.GreenIndex+1','ReceiptStart=7+2*BagSlots, BagWords=ReceiptStart+5']:
    assert guard in src,guard
assert net.index('if(!WeaponCrates.CanAdvance(index,to))')<net.index('account.Grant(index)')<net.index('WeaponCrates.RecordRecipient(index,by)')
assert 'if(!mine || snapshot || state!=Taken || awarded[i]) return;' in crates
assert 'bool heal=!recovering' in crates and 'TickBag();' in read('Net/NetLobby.Cabin.cs')
assert net.count('ResetBagSession();')==2
assert 'ProtocolVersion = 408' in net
assert 'RegisterNamedMessageHandler(BagMessage, ReceiveBag)' in net
assert 'UnregisterNamedMessageHandler(BagMessage)' in net
assert 'First = 11, Count = 20' in read('Weapons/Arsenal.cs')
assert 'GreenIndex = First + Count' in read('Weapons/Arsenal.cs')
for i,field in enumerate(['GameUI.Instance.InventoryDoses','grenadeSource.Count','roomWeapons.InventoryMask',
                          'roomWeapons.index','roomWeapons.CarriedIndex','roomWeapons.InventorySeries','roomWeapons.RiflesUnlocked']):
    assert f'dst[{i}]={field}' in src
ws=read('Weapons/WeaponSystem.cs')
for expr in ['ownedMask=data[2]','Select(data[3])','Select(data[4])','EquipSeries(data[5]-Arsenal.First,-1)',
             'if(data[6]!=0) UnlockRifles()','slots[i].mag=data[7+i*2]','slots[i].reserve=data[8+i*2]']:
    assert expr in ws
print('PASS source guards for capture/restore, account binding, receipt gating, round resets')
header=struct.Struct('<BIQQ')
payload=struct.Struct('<71i5I')
assert header.size==21 and payload.size==304 and header.size+payload.size+1+160<=512
def fresh():return [1,2,-1,0,-1,-1,0]+[30,100]*32+[0]*5
def mark(a,i):a[71+i//32]|=1<<(i%32)
def deliver(a,i):
    if a[71+i//32] & (1<<(i%32)):return
    mark(a,i)
    a[0]+=1;a[1]+=3
    a[2]|=3;a[3:5]=[1,0]
    a[7:11]=[30,160,30,160]
class Host:
    def __init__(self):
        self.epoch=42;self.conn=12;self.rev=1;self.saved=fresh();self.issued=fresh()
    def accept(self,rev,values,conn=12,epoch=42):
        if epoch!=self.epoch or conn!=self.conn or rev<=self.rev:return False
        for i in range(71,76):
            if values[i]&~self.issued[i] or self.saved[i]&~values[i]:return False
        self.rev=rev;self.saved=list(payload.unpack(payload.pack(*values)))
        return True
cases=0
for i in range(154):
    a=fresh();deliver(a,i);collect=a.copy()
    a[0]-=1;a[1]-=2;a[9]-=5
    spent=a.copy()
    a[3:5]=[0,1];a[9]+=5;a[10]-=5
    for order in itertools.permutations([(2,collect),(3,spent),(4,a)]):
        h=Host();mark(h.issued,i)
        for rev,values in order:
            h.accept(rev,values)
            assert not h.accept(rev,values)
        assert h.saved==a
        assert not h.accept(5,fresh())
        assert not h.accept(6,a,epoch=41)
        assert not h.accept(7,a,conn=11)
        cases+=1
    # Disconnect before delivery, before acknowledgement, after spending or after switching.
    for saved,local in [(1,1),(1,2),(2,3),(2,4),(3,3),(4,4)]:
        states={1:fresh(),2:collect,3:spent,4:a}
        resume=states[max(saved,local)].copy()
        deliver(resume,i);deliver(resume,i)
        assert resume==states[max(2,local)]
        cases+=1
    other=Host()
    assert not other.accept(2,collect)
print('PASS',cases,'modeled receipt, ordering and reconnect cases across 154 boxes')
for n in [2,4]:
    peers=[Host() for _ in range(n)]
    for i in range(154):
        winner=i%n
        mark(peers[winner].issued,i)
        for j,h in enumerate(peers):
            copy=h.saved.copy();deliver(copy,i)
            assert h.accept(h.rev+1,copy)==(winner==j)
    assert sum(h.saved[0]-1 for h in peers)==154
    assert sum(h.saved[1]-2 for h in peers)==462
    print('PASS',n,'modeled owner ledgers, 154 unique grants, 462 total grenades')
print('PASS modeled update 325 bytes, maximum 154-claim resume 480 bytes; no transport overhead included')
assert 'CompatibleCheckpoint(pending)' in src and 'BitConverter.ToUInt32(bytes,0)!=roundId' in src
assert 'CheckpointBag();' in net and 'if(paused) CheckpointBag();' in src
for scope,epoch,revision,receipt in itertools.product(('roomA','roomB'),(41,42),(2,3,4),(0,1,2)):
    a=fresh()
    if receipt: mark(a,receipt)
    disk=struct.pack('<IQ',epoch,revision)+payload.pack(*a)
    e,v=struct.unpack_from('<IQ',disk)
    valid=scope=='roomA' and e==42 and v>3 and payload.unpack(disk[12:])[71]==2
    assert valid == ((scope,epoch,revision,receipt)==('roomA',42,4,1))
print('PASS 36 modeled checkpoint scope, round, revision and grant checks')
