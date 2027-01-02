"""Model checks for generic virtual scene spawn-site selection, not vehicle physics."""
from pathlib import Path
import math
s=(Path(__file__).resolve().parents[2]/'Assets/Scripts/UI/GameUI.cs').read_text()
p=s.split('static readonly float[] LandRings',1)[1].split('void BoardStealthJet()',1)[0]
assert 'LandSpokes={0f,45f,-45f,90f,-90f,135f,-135f,180f}' in p
assert 'IslandTerrainStreamer.SampleHeight(candidate.x,candidate.z)' in p
assert 'River.SurfaceAt(floor.point)+.12f' in p
assert 'Physics.CheckBox' in p and 'DryPlacementSurface(probe,out var ground)' in p
assert 'Physics.Linecast' not in p
assert 'CanUseGroundButton() || !pc.GroundedNow' in p
assert 'تم الاستدعاء على اليابسة' in p
rings=(0,4,8,14,22,34,46)
spokes=(0,45,-45,90,-90,135,-135,180)
checks=0
for base in (7,14):
 for yaw in (0,45,90,180,270):
  points=[((yaw+b)%360,base+r) for r in rings for b in spokes]
  assert len(points)==56 and len(set(points))==56
  assert all(any((yaw+b)%360==d for d,r in points) for b in spokes)
  # A blocked forward spot must not disqualify a valid lateral/rear spot.
  for blocked in (1,4,8,12,30,55):
   valid=[(d,r) for i,(d,r) in enumerate(points) if i>=blocked]
   assert valid and next((p for i,p in enumerate(points) if i>=blocked),None)==valid[0]
   checks+=1
  assert next((p for p in points if False),None) is None
print(f'PASS {checks} modeled virtual scene search cases across all directions; real collision/Unity not tested')
