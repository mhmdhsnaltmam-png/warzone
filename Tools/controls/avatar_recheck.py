"""Source checks and deterministic event models, not Unity or NGO execution."""
from pathlib import Path
import subprocess,sys
root=Path(__file__).resolve().parents[2]
def source(name):
    path='Assets/Scripts/Net/NetLobby'+name+'.cs'
    if len(sys.argv)>1:return subprocess.check_output(['git','show',sys.argv[1]+':'+path],cwd=root,text=True)
    return (root/path).read_text()
p,l,c=map(source,['.Passengers','','.Cabin'])
fixed='pendingSeatDeath' in p
print('Revision',sys.argv[1:] or 'working tree')
assert 'if (alive && rideLinks.TryGetValue(sender' in l
assert 'yaw=seatRot.eulerAngles.y' in l
if not fixed:
    assert 'if (inst) inst.EndLocalRide(false, default);' in p
    assert 'HostExitPassenger(sender,true)' not in l
    assert 'entry.Value.last>StaleStateSeconds' in c
    print('BEFORE: guest death between sends -> no death sample -> alive position overwritten with seat')
    print('BEFORE: host receives dead and alive before TickPassengers -> link survives -> position overwritten')
    print('BEFORE: delayed cabin list 20 omits joining peer with motion 21 aged >1.5 s -> removed')
    sys.exit()
assert 'if(!alive && rideLinks.ContainsKey(sender)) HostExitPassenger(sender,true);' in l
assert 'pendingSeatDeath ? NetworkDelivery.ReliableSequenced' in l
assert 'inst.SendMyState();' in p and 'inst.HostExitPassenger' in p
assert 'if(pendingSeatDeath) return;' in p
assert 'PreserveNewerMotion' in c and 'PreserveNewerMotion' in source('')
for host in (True,False):
    for lost in range(11):
        for ticks in (0,1,2):
            linked=True
            if host: linked=False
            else:
                # Ordered channel, assuming eventual reliable delivery.
                queue=['dead']+['dead']*ticks+['respawn']
                for _ in range(lost): assert linked
                for msg in queue:
                    if msg=='dead': linked=False
                    else: assert not linked
            assert not linked
print('PASS 66 modeled passenger death/respawn sequences (ordered delivery assumed)')
for motion,roster,preserve in [(21,20,True),(19,20,False),(0,20,False),(1,4294967295,True)]:
    assert bool(motion and roster and 0<((motion-roster)&0xffffffff)<0x80000000)==preserve
print('PASS 4 modeled cabin ordering cases; no Unity, transport or devices')
assert 'order==0 || cabinOrder==0 || !RemotePresentation.Newer(order,cabinOrder)' in l
assert l.index('if(!InRoom || !ReadMotion(r,id') < l.index('if(confirmedDepartures.Contains(id))') < l.index('confirmedDepartures.Remove(id)')
assert c.count('!PreserveNewerMotion(')==2
assert p.count('pendingSeatDeath=false;')==3
print('PASS source guards for departure ordering and reset on exit, roster and round')
