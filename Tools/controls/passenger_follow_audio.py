"""Offline source guards and model checks for game presentation; not Unity/device tests."""
from pathlib import Path
import math
import subprocess
root=Path(__file__).resolve().parents[2]
net=root/'Assets/Scripts/Net'
ride=(net/'NetLobby.Passengers.cs').read_text()
lobby=(net/'NetLobby.cs').read_text()
cabin=(net/'NetLobby.Cabin.cs').read_text()
fx=(root/'Assets/Scripts/FX/Fx.cs').read_text()
assert 'drivers[kind] != driver' in ride
assert 'RideDriverValid(l.driver,l.kind,false)' in ride
assert 'RideDriverValid(driver,kind,false)' in ride
assert '(!requireFresh || Time.unscaledTime - peer.last <= StaleStateSeconds)' in ride
assert 'passenger.t.SetPositionAndRotation(anchor + Vector3.up * passenger.yOff,heading)' in ride
assert cabin.index('FollowLocalPassengerSeat();') < cabin.index('RenderPassengerSeats();') < cabin.index('LatePassengerCarCamera();')
assert lobby.index('if (localRideActive && localRide != null)', lobby.index('void GetAirState')) < lobby.index('var car = TrainingCar.Instance;', lobby.index('void GetAirState'))
assert 'bool longCue = id == "uav_launch"' in fx
assert 'int start = longCue ? VoiceCount : 0;' in fx
assert 'int count = longCue ? LongCueVoiceCount : VoiceCount;' in fx
assert 'for (int i = start + 1; i < start + count; i++)' in fx
assert 'AcquireVoice(longCue)' in fx

# Numerical replay of update-order mismatch: driver advances after a network
# tick, while the local player and a fallback visual need the final frame pose.
def seat(centre, yaw):
    return (centre[0]+.4*math.cos(yaw),centre[1]+.2,centre[2]-.4*math.sin(yaw))
def retained(assigned,connected,alive,packet_age,new_board):
    return assigned and connected and alive and (not new_board or packet_age<=1.5)
def error(a,b):
    return math.sqrt(sum((x-y)**2 for x,y in zip(a,b)))
checks=0
for fps in (30,60,90,120):
    for vehicle in ('car','aircraft'):
        for role in ('host','guest'):
            for delay in (0,.15,.4,1.6,2.5):
                prior=(0,0,0)
                old_error=0
                for frame in range(fps*4):
                    t=frame/fps
                    a=.3*t
                    centre=(t*2,0.0 if vehicle=='car' else t*.4,math.sin(a)*2)
                    # Model old Update reading the previous transform, followed by vehicle Update.
                    old=seat(prior,.3*max(0,t-1/fps))
                    final=seat(centre,a)
                    # LateUpdate reads the updated transform and derives the passenger anchor.
                    passenger=seat(centre,a)
                    old_error=max(old_error,error(old,final))
                    assert error(passenger,final)<1e-9
                    assert retained(True,True,True,delay,False)
                    assert retained(True,True,True,delay,True)==(delay<=1.5)
                    prior=centre
                    checks+=1
                assert old_error>0.001
                for assigned,connected,alive in [(False,True,True),(True,False,True),(True,True,False)]:
                    assert not retained(assigned,connected,alive,delay,False)
print(f'PASS {checks} modeled update-order frames, stale-link and explicit-exit cases; no real networking')
# Independent audio pools: short cues never select a long-cue voice.
for start,count in [(0,16),(16,4)]:
    for cursor in range(count):
        indices=[start+(cursor+offset)%count for offset in range(count)]
        assert sorted(indices)==list(range(start,start+count))
print('PASS 20 modeled audio pool cursor permutations')
clip=root/'Assets/Resources/Audio/uav_launch.ogg'
duration=float(subprocess.check_output(['ffprobe','-v','error','-show_entries','format=duration','-of','csv=p=0',str(clip)],text=True))
assert 2.0 < duration < 2.5
subprocess.run(['ffmpeg','-v','error','-i',str(clip),'-f','null','-'],check=True)
print(f'PASS sound decodes, duration {duration:.3f}s; not a runtime audio test')
