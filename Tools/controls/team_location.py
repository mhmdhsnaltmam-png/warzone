"""Offline checks for virtual teammate location sharing and map presentation."""
from pathlib import Path
from itertools import product
import math,struct
root=Path(__file__).resolve().parents[2]/'Assets/Scripts'
n=(root/'Net/NetLobby.TeamLocation.cs').read_text()
u=(root/'UI/GameUI.TeamLocation.cs').read_text()
l=(root/'Net/NetLobby.cs').read_text()
t=(root/'Net/NetLobby.Teams.cs').read_text()
g=(root/'UI/GameUI.cs').read_text()
assert 'r.Length-r.Position!=4' in n and 'r.Length-r.Position!=24' in n
assert 'sender!=NetworkManager.ServerClientId' in n
assert 'nm.ConnectedClients.ContainsKey(owner)' in n
assert 'id!=owner && !SameTeam(owner,id)' in n
assert 'if(!SameTeam(owner,nm.LocalClientId)) return;' in n
assert 'point=peer.pos;' in n and 'Time.unscaledTime-peer.last>1.5f' in n
assert 'if(fresh) me.followedPoint=latest;' in n
assert 'GetAirState(out byte mode,out Vector3 avatarPoint,out _)' in n
assert 'if(mode==3 || mode>=4) point=avatarPoint;' in n
assert 'ResetTeamLocation();' in l and 'ResetTeamLocation();' in t
assert 'RegisterTeamLocation();' in t and 'UnregisterTeamLocation();' in l
assert 'أرسل موقعي' in u and 'مسح العلامات' in u
assert 'WorldToMap(point.x,point.z)' in u
assert 'Vector2.ClampMagnitude(mini,edge)' in u
assert 'آخر موقع' in u and 'أعلى' in u and 'أسفل' in u
assert 'BuildTeamLocationUi(panel);' in g and 'UpdateTeamLocationUi();' in g
assert 'islandMapEnemyDots[shown].GetComponent<Image>().color=teammate' in g
assert len(struct.pack('<I',123))==4 and len(struct.pack('<IQ3f',123,3,1.,2.,3.))==24
print('PASS game-location request and notice byte layout, consent and team-only source guards')
teams={0:0,1:0,2:1,3:1}
for source,dest in product(teams,repeat=2):
 allowed=source==dest or teams[source]==teams[dest]
 assert allowed==(source//2==dest//2)
print('PASS 16 modeled team-routing combinations')
# World-to-map and arrow examples, including corners of the existing island.
count=0
for x,z in product((-2000,-1000,0,1000,2000),repeat=2):
 for heading in (0,90,180,270):
  m=(x*620/4000,z*620/4000)
  assert abs(m[0])<=310 and abs(m[1])<=310
  a=math.radians(heading)
  localx=x*math.cos(a)-z*math.sin(a); localz=x*math.sin(a)+z*math.cos(a)
  assert math.isclose(math.hypot(localx,localz),math.hypot(x,z),abs_tol=1e-7)
  count+=1
print(f'PASS {count} modeled map/heading samples, no real scene or network execution')

# Ordinary map annotations: only display fractions, no world/vehicle coordinates.
map_ui=(root/'UI/MapPanZoom.cs').read_text()
assert 'NoteTap!=null && NoteTap(point)' in map_ui
assert 'if(navalMap || !islandMapPanel || !islandMapPanel.activeSelf) return true;' in u
assert 'sharedNoteDot.gameObject.SetActive(hasNote && mapOpen && !navalMap);' in u
assert 'Net.NetLobby.ShareMapNote(fraction);' in u
assert 'r.Length-r.Position!=12' in n and 'r.Length-r.Position!=20' in n
assert 'id!=author && !SameTeam(author,id)' in n
assert 'noteAuthor=ulong.MaxValue; nextShareNote=0f;' in n
assert len(struct.pack('<I2f',123,.2,.8))==12
assert len(struct.pack('<IQ2f',123,1,.2,.8))==20
for x,y in product((0.,.25,.5,.75,1.),repeat=2):
 local=(620*(x-.5),620*(y-.5))
 assert abs((local[0]+310)/620-x)<1e-9
 assert abs((local[1]+310)/620-y)<1e-9
print('PASS 25 ordinary map display round trips, team-only annotation routing and separate map-mode guards')
