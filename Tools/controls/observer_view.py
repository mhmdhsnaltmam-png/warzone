"""Read-only game view source checks and generic network presentation model."""
from pathlib import Path
import itertools,math,struct
root=Path(__file__).resolve().parents[2]
net=root/'Assets/Scripts/Net'
s=(net/'NetLobby.ObserverView.cs').read_text()
p=(net/'NetLobby.Passengers.cs').read_text()
c=(net/'NetLobby.Cabin.cs').read_text()
n=(net/'NetLobby.cs').read_text()
assert 'ViewBytes=41' in s
assert 'r.Length-r.Position!=ViewBytes' in s
assert 'NetworkDelivery.UnreliableSequenced' in s
assert 'id==owner || !SameTeam(owner,id)' in s
assert 'sender!=NetworkManager.ServerClientId' in s
assert 'PeerViewEligible(sender,frame.mode)' in s
assert 'Time.unscaledTime-frame.received>.85f' in s
assert 'rideRig.cam.transform.SetPositionAndRotation(anchor.position+displayedOffset,displayedRotation)' in s
assert 'rideRig.cam.fieldOfView=displayedFov;' in s
assert 'GetAirState(out byte mode,out Vector3 anchor,out _)' in s
assert 'RegisterObserverViews();' in p and 'UnregisterObserverViews();' in n
assert 'ResetObserverViews();' in p
assert 'PresentObserverView(localRide.driver,vehicle,3)' in p
assert 'PresentObserverView(watching,peer.air.transform,2)' in p
assert 'PresentObserverView(localRide.driver,vehicle,(byte)(4+localRide.kind))' in p
assert 'mode>=4 && mode<4+TrainingCar.VehicleCount && !TrainingCar.IsBoatSlot(mode-4)' in s
assert 'drivers[mode-4]==owner' in s
allowed=[m for m in range(256) if m in (2,3) or (4<=m<11 and m-4 not in (2,3))]
assert allowed==[2,3,4,5,8,9,10]
print('PASS modeled supported game-view modes include all five cars, exclude both boats')
assert c.index('LatePassengerFlightView();')<c.index('SampleObserverView();')
assert 'ObserverViewFallback();' in p
assert 'pc.transform.SetPositionAndRotation' not in s
assert 'roomWeapons.' not in s and 'SendMyState(' not in s
# The view sample contains only epoch, order, scene mode, camera offset, rotation, fov.
data=struct.pack('<IIB3f4ff',2,51,3,1,2,3,0,0,0,1,65)
assert len(data)==41 and len(struct.pack('<Q',7)+data)==49
print('PASS camera-only message layout (41/49 modeled bytes), registration and read-only rendering guards')

def newer(new,old):
 return 0<((new-old)&0xffffffff)<0x80000000
def relay(owner,recipient,team,connected):
 return owner!=recipient and recipient in connected and team.get(owner)==team.get(recipient)
teams={0:0,1:0,2:1,3:1}
count=0
for owner,recipient in itertools.product(teams,repeat=2):
 for connected in ({0,1,2,3},{0,2},{1,3}):
  expected=owner!=recipient and recipient in connected and (owner//2)==(recipient//2)
  assert relay(owner,recipient,teams,connected)==expected
  count+=1
for new,old,expected in [(11,10,True),(10,10,False),(9,10,False),(1,0xffffffff,True)]:
 assert newer(new,old)==expected
print(f'PASS {count} modeled relay permission cases and 4 ordering cases')
# View interpolation convergence after a presentation-only camera change.
for fps in (30,60,90,120):
 x=0.; fov=70.
 for _ in range(int(fps*.4)):
  a=1-math.exp(-20./fps)
  x+=(10-x)*a; fov+=(45-fov)*a
 assert abs(x-10)<.01 and abs(fov-45)<.01
print('PASS 4 modeled frame-rate interpolation cases; Unity and real transport not tested.')
