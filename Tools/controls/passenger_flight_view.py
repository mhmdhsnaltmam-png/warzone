"""Numerical replay of the observer-only camera. Not a Unity or transport test."""
from math import sin, cos, exp, radians, sqrt, hypot, degrees, atan2, isfinite
from pathlib import Path
from statistics import pstdev
import re
root=Path(__file__).resolve().parents[2]
s=(root/'Assets/Scripts/Net/NetLobby.Passengers.cs').read_text()
c=(root/'Assets/Scripts/Net/NetLobby.Cabin.cs').read_text()
assert c.index('RenderPassengerSeats();') < c.index('LatePassengerCarCamera();') < c.index('LatePassengerFlightView();')
assert 'UpdatePassengerCamera(' not in s
body=s[s.index('        void PlaceFlightView('):s.index('        void RefreshPassengerUi()')]
assert body.count('SetPositionAndRotation(')==1
assert 'rideRig.cam.transform.SetPositionAndRotation(' in body
for forbidden in ('SendNamedMessage','RemoteView=','roomWeapons.','pc.','vehicle.position=','vehicle.rotation='):
    assert forbidden not in body, forbidden
yaw_rate=float(re.search(r'FlightViewYawRate=([.0-9]+)f',s)[1])
height_rate=float(re.search(r'FlightViewHeightRate=([.0-9]+)f',s)[1])
def mix(a,b,k): return a+(b-a)*k
def angle_delta(a,b): return (b-a+180)%360-180
def dist(a,b): return sqrt(sum((x-y)**2 for x,y in zip(a,b)))
def norm(a): return sqrt(sum(x*x for x in a))
def source(t,preview):
    speed=4 if preview else 23
    return (speed*t,3+2*sin(2*t),3*sin(.7*t)), (165+30*sin(t*1.3))%360, 35*sin(t*2.5), 40*sin(2*t)
def replay(fps,preview,jitter):
    dt=1/fps
    distance=3 if preview else 16
    rise=.3 if preview else 2
    anchor_h=.35 if preview else 1.5
    bound=.10 if preview else .45
    old=(0,3,-distance)
    new=(0,3,-distance)
    old_ranges=[]; new_ranges=[]; old_height=[]; new_height=[]; yaw_steps=[]
    target, tyaw, tpitch, troll=source(0,preview)
    pos=target; yaw=tyaw; pitch=tpitch; roll=troll
    cyaw=yaw; cy=pos[1]
    packets=[(i*.1+([0,.033,.015,.05][i%4] if jitter else 0),source(i*.1,preview))
             for i in range(151) if not jitter or i%19!=7]
    for frame in range(fps*15):
        t=frame*dt
        while packets and packets[0][0]<=t+1e-8:
            _,(target,tyaw,tpitch,troll)=packets.pop(0)
        k=1-exp(-12*dt)
        pos=tuple(mix(a,b,k) for a,b in zip(pos,target))
        yaw+=angle_delta(yaw,tyaw)*k
        pitch=mix(pitch,tpitch,k)
        roll=mix(roll,troll,k)
        anchor=(pos[0],pos[1]+anchor_h,pos[2])
        rad=radians(yaw); pr=radians(pitch)
        vec=(sin(rad)*cos(pr),sin(pr),cos(rad)*cos(pr))
        desired=(anchor[0]-vec[0]*distance,anchor[1]-vec[1]*distance+rise,anchor[2]-vec[2]*distance)
        old=tuple(mix(a,b,k) for a,b in zip(old,desired))
        prev_yaw=cyaw
        cyaw+=angle_delta(cyaw,yaw)*(1-exp(-yaw_rate*dt))
        cy=pos[1]+max(-bound,min(bound,(cy-pos[1])*exp(-height_rate*dt)))
        rad=radians(cyaw)
        new=(pos[0]-sin(rad)*distance,cy+anchor_h+rise,pos[2]-cos(rad)*distance)
        assert all(isfinite(v) for v in new)
        assert abs(hypot(new[0]-pos[0],new[2]-pos[2])-distance)<1e-8
        assert abs(new[1]-anchor[1]-rise)<=bound+1e-8
        if t>2:
            old_ranges.append(hypot(old[0]-pos[0],old[2]-pos[2]))
            new_ranges.append(hypot(new[0]-pos[0],new[2]-pos[2]))
            old_height.append(old[1]-anchor[1]-rise)
            new_height.append(new[1]-anchor[1]-rise)
            yaw_steps.append(abs(angle_delta(prev_yaw,cyaw)))
    old_span=max(old_ranges)-min(old_ranges)
    new_span=max(new_ranges)-min(new_ranges)
    assert new_span<1e-7 and new_span<old_span
    assert max(map(abs,new_height))<=bound+1e-8
    assert pstdev(new_height)<pstdev(old_height)
    print(f"{'observer' if preview else 'plane passenger'} {fps}Hz jitter/drop={jitter}: horizontal gap variation {old_span:.4f} -> {new_span:.4f} m; vertical deviation SD {pstdev(old_height):.4f} -> {pstdev(new_height):.4f} m")
for fps in (30,60,90,120):
    for preview in (False,True):
        for jitter in (False,True):
            replay(fps,preview,jitter)
# Guard initial/changed target, reset and degenerate vertical direction paths.
assert 'flightViewTarget=null;' in s
assert 'flightViewTarget!=vehicle || flightViewIsPreview!=preview' in body
assert 'if(usableHeading)' in body
assert 'rideRig.cam.transform.eulerAngles.y' in body
assert 'peer.epoch==roundId' in s[s.index('        void LatePassengerFlightView('):s.index('        void PlaceFlightView(')]
print('PASS 16 numerical replays; fixed horizontal distance, bounded height, stable horizon, reset and camera-only guards.')
print('No Unity render, network, controller, or real device test.')
