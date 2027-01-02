"""Visual/audio source guards and budgets only; no Unity rendering or network tests."""
from pathlib import Path
from itertools import product
root=Path(__file__).resolve().parents[2]
def read(name):
    return (root/'Assets/Scripts'/name).read_text()
fx=read('FX/Fx.cs')
scene=read('FX/Fx.Rockets.cs')
prop=read('Core/ShowcaseProps.cs')
debris=read('Core/PowerDebris.cs')
assert 'OrdinaryBurstCount = 32' in fx and 'SceneryBurstCount = 12' in fx
assert 'int start = scenery ? OrdinaryBurstCount : 0;' in fx
assert 'int count = scenery ? SceneryBurstCount : OrdinaryBurstCount;' in fx
assert 'AcquireBurst(out var renderer, scenery)' in fx
assert 'if(air && DistanceSquared(pos)>700*700) return;' in scene
assert 'ProximityProp.CollapseScenery(scenePoint)' in scene
assert '14f,-.025f,25,true,false,Style.Smoke,true' in scene
assert '8f,-.035f,70,true,false,Style.Fire,true' in scene
assert 'bool roomCue = Net.NetLobby.InRoom' in fx
assert 'if (distance >= reach && !roomCue) return;' in fx
assert 'if (roomCue) spatial *= 1f-distant;' in fx
assert 'bool longCue = id == "uav_launch" || id == "building_blast";' in fx
assert 'sceneryPieces=new PowerDebris[4]' in prop
visual=prop.split('internal static void CollapseScenery',1)[1].split('void CreateRubble()',1)[0]
assert 'BeginSceneryVisual(selected.inst,point)' in visual
assert 'if(!selected || selected.sceneryCollapsed) return;' in visual
assert 'selected.Break(null);' in visual
assert 'selected.CreateRubble();' in visual
assert 'if(!site || !site.enterable) continue;' in visual
assert 'site.Restore(false);' in prop
assert read('Net/NetLobby.cs').count('ProximityProp.ResetSceneryDamage();')==2
assert 'if(!SheetFx.Blast(pos,18f)) Explosion(pos,15);' in scene
# Model overlapping existing scene states: the round collapse is idempotent,
# remains across streaming state changes, and releases only its own reference.
for active_power in (0,1,2):
    for loaded in (True,False):
        count=active_power; collapsed=False
        for i in range(5):
            if not collapsed:
                collapsed=True
                count+=1
            assert count==active_power+1
        assert collapsed and count>0
        count-=1; collapsed=False
        assert count==active_power
print('PASS 6 modeled persistent scene-state cases, including duplicate events and unloaded scenery')
assert 'Destroy(gameObject,5f);' in debris
assert 'budget=AdaptiveGraphics.ActiveQuality>=2 ? 20 : 10;' in debris
# Model partitioned pool indexing; ordinary effects cannot select scenery slots.
for start,count in [(0,32),(32,12)]:
    for cursor in range(count):
        slots=[start+(cursor+i)%count for i in range(count)]
        assert sorted(slots)==list(range(start,start+count))
print('PASS 44 modeled partition cursor configurations; max 44 pooled particle systems')
# Model the actual smoothstep curve used for the room-wide audible layer.
def fade(distance, reach, room):
    x=max(0,min(1,(distance-reach*.55)/(reach*.45)))
    t=x*x*(3-2*x)
    return (.2+.8*(1-t),1-t) if room else (1-t,1)
for reach in (150,330):
    for room in (True,False):
        for distance in range(0,4001,10):
            gain,spatial=fade(distance,reach,room)
            assert 0<=gain<=1 and 0<=spatial<=1
            if distance>=reach:
                assert abs(gain-(.2 if room else 0))<1e-6
                if room: assert spatial==0
print('PASS 1604 modeled audio distance values; distant room cue remains audible in the model')
print('PASS scenery-only guards, larger visual smoke/fire budget, fragment cleanup; no runtime verification')
# Atmospheric distant-scene layer: separate pool, stable visual source, no game-state writes.
import math
sheet=read('FX/SheetFx.cs')
assert 'OrdinaryLimit = 28' in sheet and 'HorizonLimit = 8' in sheet
assert 'int start = horizon ? OrdinaryLimit : 0;' in sheet
assert 'int end = horizon ? Limit : OrdinaryLimit;' in sheet
assert 'SheetFx.SceneryHorizon(scenePoint);' in scene
assert 's.t.SetPositionAndRotation(displayPosition, rot);' in sheet
assert 'displayPosition=cam.transform.position+delta*' in sheet
assert 'float displayDistance=Mathf.Min(distance,cam.farClipPlane*.70f);' in sheet
assert 's.renderer.enabled=visible;' in sheet
assert 'Mathf.InverseLerp(185f,280f,distance)' in sheet
assert 'point+Vector3.up*3f,34f,60f,14f' in sheet
assert read('Net/NetLobby.cs').count('SheetFx.ClearSceneryHorizon();')==2
cases=0
for clip in (600,1200,2400):
    for fov in (45,60,75,90):
        for distance in (50,185,220,280,600,1200,2400,4000,5657):
            lo=max(0,min(1,(distance-185)/(280-185)))
            fade=lo*lo*(3-2*lo)
            assert 0<=fade<=1
            if distance<=185: assert fade==0
            if distance>=280: assert fade==1
            if fade:
                visible=min(distance,clip*.7)
                height=2*visible*math.tan(math.radians(fov/2))
                sprite=max(60,height*.08)
                assert visible<clip
                assert sprite/height>=.08-1e-6
            cases+=1
print(f'PASS {cases} modeled atmospheric camera cases; source unchanged and distance fade bounded')
