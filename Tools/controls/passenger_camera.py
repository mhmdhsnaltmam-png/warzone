"""Straight-line numerical replay. No Unity, collision queries, or transport."""
from math import exp
from statistics import pstdev
from pathlib import Path
import re
net=Path(__file__).resolve().parents[2]/'Assets/Scripts/Net'
s=(net/'NetLobby.Passengers.cs').read_text()
smooth=float(re.search(r'RideSmoothTime=([.0-9]+)f',s)[1])
assert 'Vector3.ProjectOnPlane(heading*Vector3.forward,Vector3.up)' in s
assert 'LatePassengerCarCamera();' in (net/'NetLobby.Cabin.cs').read_text()
assert 'Vector3.SmoothDamp(before,target,ref chaseVelocity' in (net/'NetLobby.cs').read_text()
def replay(fps,jitter,new):
    dt=1/fps
    k=1-exp(-12*dt)
    w=2/smooth
    x=w*dt
    decay=1/(1+x+.48*x*x+.235*x*x*x)
    pos=target=v=0.
    cam=-5.
    gap=[]; speed=[]
    packets=[(i*.1+([0,.033,.015,.05][i%4] if jitter else 0),min(i*.1,10)*12)
             for i in range(121) if not jitter or i%19!=7]
    for frame in range(fps*12):
        t=frame*dt
        while packets and packets[0][0]<=t+1e-8: target=packets.pop(0)[1]
        prev=cam
        if new:
            delta=pos-target
            a=(v+w*delta)*dt
            v=(v-w*a)*decay
            pos=target+(delta+a)*decay
            if pos>target: pos=target; v=0
            cam=pos-5
        else:
            pos+=(target-pos)*k
            cam+=(pos-5-cam)*k
        if 2<t<10:
            gap.append(pos-cam); speed.append((cam-prev)*fps)
    assert abs(cam-115)<.001
    return max(gap)-min(gap),pstdev(speed)
for fps in (30,60):
    for jitter in (False,True):
        old=replay(fps,jitter,False); new=replay(fps,jitter,True)
        print(f'{fps} Hz jitter/drop={jitter}: gap range m {old[0]:.4f} -> {new[0]:.4f}, camera speed std m/s {old[1]:.4f} -> {new[1]:.4f}')
        assert new[0]<1e-6 and new[1]<old[1]
print('Numerical replay only; no device or Unity measurements.')
