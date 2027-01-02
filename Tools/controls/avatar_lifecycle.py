"""Offline source-bound state traces, no Unity rendering or real network."""
from pathlib import Path
import subprocess,sys
root=Path(__file__).resolve().parents[2]
def read(name):
    path='Assets/Scripts/Net/'+name+'.cs'
    return (root/path).read_text() if len(sys.argv)==1 else subprocess.check_output(['git','show',sys.argv[1]+':'+path],cwd=root,text=True)
l,p,w,r=[read(n) for n in ('NetLobby','NetLobby.Passengers','NetWeaponSync','RemotePresentation')]
old='!pp.rp.Riding && RemotePresentation.Body' in l
print('SOURCE',sys.argv[1] if len(sys.argv)>1 else 'working tree','baseline' if old else 'patched')
if old:
    assert 'pp.rp.Riding = IsRidePassenger(id)' in l
    assert 'if(!model){Destroy(frame.gameObject);return;}' in p
    assert p.index('RenderSeat(l.driver,l.kind,true,l.passenger)') < p.index('p.vis.SetActive(false)')
    assert 'rp.Boarded || rp.Riding' in w and 'rp.CabinVisual.gameObject.SetActive(false)' in w
    assert 'roundId' not in l[l.index('void OnServerGotPos'):l.index('void Broadcast(')]
    assert 'pp.rp.Riding' not in p[p.index('void HostExitPassenger'):p.index('void StartLocalRide')]
    print('Source predicates confirmed: ApplyState + RenderPassengerSeats + NetWeaponSync.LateUpdate; position packet has no round stamp.')
    for vehicle in ['car','YF23']:
        for frame,model in [(False,True),(True,False),(True,True)]:
            riding=True
            visible=not riding
            seat=frame and model
            print(vehicle,'board frame/model',frame,model,'visible bodies',int(visible)+int(seat))
            # Roster removed without a new ApplyState. Cached Riding remains set.
            seat=False
            if riding: visible=False
            assert not visible and not seat
        print(vehicle,'exit + missing next movement: bodies=0 until fresh ApplyState')
    print('round N+1 alive then delayed round N dead: accepted by state handler -> hidden (hypothetical delivery order)')
    print('death before link removal + valid seat: dead passenger still rendered')
    sys.exit()

# Replay the actual boolean expressions from the C# policy. No network,
# MonoBehaviour, animator, or renderer runs in this offline harness.
import re,struct,ast
def newer(a,b):
    return 0 < ((a-b)&0xffffffff) < 0x80000000
assert 'unchecked((int)(incoming - previous)) > 0' in r
def predicate(name):
    match=re.search(r'static bool '+name+r'\((.*?)\)\s*=>\s*([^;]+);',r,re.S)
    args=[v.split()[-1] for v in match[1].split(',')]
    body=' '.join(match[2].replace('&&',' and ').replace('||',' or ').replace('!',' not ').replace(' not =','!=').split())
    node=ast.parse(body,mode='eval')
    for x in ast.walk(node):
        assert isinstance(x,(ast.Expression,ast.BoolOp,ast.UnaryOp,ast.And,ast.Or,ast.Not,ast.Name,
                             ast.Load,ast.Call,ast.Constant,ast.Compare,ast.Eq,ast.NotEq))
        if isinstance(x,ast.Name): assert x.id in args+['Newer']
        if isinstance(x,ast.Call): assert x.func.id=='Newer'
    code=compile(node,name,'eval')
    return lambda *values: eval(code,{'__builtins__':{},'Newer':newer},dict(zip(args,values)))
show,seat,accept=map(predicate,['ShowHuman','Passenger','AcceptState'])
assert 'rp.CabinVisual.gameObject.SetActive(false)' not in w
assert 'b.visual != rp.CabinVisual' in w and 'if(known) rp.SeatOutfit=outfit;' in w
assert 'if(!Renderable(meshes)) return;' in p
assert p.index('CabinPresentation.PoseSeated')<p.index('rideSeen.Add(occupant)')
assert 'CommitHuman(pair.Key,p,rideSeen.Contains(pair.Key))' in p
assert 'if(!DriverPresent(l.driver,l.kind) || !PassengerPresent(l.passenger)) continue;' in p
assert 'rideLinks.Remove(passenger)' in p and 'Broadcast(passenger,exit' in p
assert 'seat.frame.gameObject.SetActive(false)' in p
assert 'if(p.vis && p.vis.activeSelf!=show) p.vis.SetActive(show)' in l
assert 'Time.unscaledTime-p.last<=StaleStateSeconds' in l
assert 'renderer.isVisible' not in l and 'skin.updateWhenOffscreen=false' in l
assert 'if(pp.epoch!=roundId) continue;' in l
assert 'AcceptRoster(reader,ref cabinOrder)' in read('NetLobby.Cabin')
assert l.count('w.WriteValueSafe(order)')==2 and l.count('!ReadMotion(r,')==2
print('Source guards PASS: ownership, renderer checks, body cache, order, departure, stale colliders')
for relay in [False,True]:
    for mode in range(11):
        for shell in [False,True]:
            packet=bytearray(8*relay+18+2*(mode==3)+13*shell+16*(mode in [1,2]))
            packet.extend(struct.pack('<II?',42,255,True))
            assert len(packet)<=64 and struct.unpack('<II?',packet[-9:])==(42,255,True)
print('44 synthetic packet layouts <= 64 bytes; uint wrap and older epochs checked')
assert accept(11,11,1,0xffffffff) and not accept(11,11,0xffffffff,1)
assert not accept(11,10,99,0) and not accept(11,11,0,0)
checks=0
def expect(body,valid,visible):
    global checks
    assert int(body)+int(valid)==int(visible)
    checks+=1
def scenario(observer,driver,rider,epoch,kind):
    # Authority, riding guest and spectator have distinct responsibilities.
    assert driver!=rider and kind in ['car','YF23']
    for peer in [driver,rider]:
        if peer==observer: continue
        passenger=peer==rider
        host=observer==0
        expect(show(True,True,False,True,False,False),False,True) # join / walk
        # Driver frame missing; invalid model; valid; outfit change fails; recovered.
        for frame,model,in_view in [(0,1,1),(1,0,1),(1,1,1),(1,1,0),(1,1,1),(1,0,1),(1,1,1)]:
            link=seat(True,True,True,8,7) if passenger else True
            valid=bool(frame and model and link)
            expect(show(True,True,False,passenger,not passenger,valid),valid,True)
        # Reliable exit with no movement. Also test stale roster after fresh foot state.
        assert not seat(False,True,True,8,9)
        assert not seat(True,True,False,10,7)
        assert seat(True,True,False,6,7)
        assert not seat(True,False,True,8,7)
        assert not seat(True,True,False,9,9)
        for missing in range(5):
            expect(show(True,True,False,True,False,False),False,True)
        # Knocked is alive, then revived. Confirmed death hides both. Fresh respawn.
        for alive in [True,True,False,True]:
            expect(show(True,alive,False,True,False,False),False,alive)
        assert not accept(epoch,epoch,10,11) and not accept(epoch,epoch,11,11)
        assert accept(epoch,epoch,12,11)
        assert not accept(epoch+1,epoch,13,0)
        assert accept(epoch+1,epoch+1,14,0)
        expect(show(False,True,False,True,False,False),False,False)
        expect(show(True,True,True,True,False,False),False,False)
        expect(show(True,True,False,True,False,False),False,True)
for players in (2,4):
    before=checks
    for epoch in range(1,51):
        for observer in range(players):
            for driver in range(players):
                for passenger in range(players):
                    if driver==passenger: continue
                    for kind in ('car','YF23'):scenario(observer,driver,passenger,epoch,kind)
    print(players,'simulated peers; all observer/driver/passenger permutations, 50 cycles,',checks-before,'visibility assertions')
print('PASS',checks,'synthetic visibility assertions. No Unity, NGO transport, or real clients.')

# Guest receives roster and movement on separate delivery channels.
from itertools import permutations
for events in permutations(('old_link','old_motion','exit','foot')):
    roster,motion,linked,bit=5,6,True,True
    for event in events:
        if event in ('old_link','exit'):
            seq=7 if event=='old_link' else 10
            if newer(seq,roster): roster,linked=seq,event=='old_link'
        else:
            seq=8 if event=='old_motion' else 11
            if accept(1,1,seq,motion) and not (event=='old_motion' and not linked and newer(roster,seq)):
                motion,bit=seq,event=='old_motion'
        seated=seat(linked,True,bit,motion,roster)
        if roster==10 or motion==11: assert not seated
        assert show(True,True,False,True,False,seated) != seated
    assert (roster,motion,linked,bit)==(10,11,False,False)
assert 'if(alive && passenger && !rideLinks.ContainsKey(id)' in l
assert 'alive && rideLinks.ContainsKey(id)' in l
print('PASS 24 guest delivery permutations including stale roster and motion across exit')
