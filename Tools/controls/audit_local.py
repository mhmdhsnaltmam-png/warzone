"""Read-only inventory of managed writers, source references and protected content."""
import hashlib, re, subprocess
from pathlib import Path
base = 'a64471fcb428b97d3506725f66de11089798c5c0'
def git(*args):
    return subprocess.check_output(['git',*args],text=True)
assert git('rev-parse',base).strip()==base
protected = ['Assets/Resources','Assets/WarZoneOutfits','Assets/WarZoneWorld',
             'Assets/Scripts/Core/GameBootstrap.cs','Assets/Scripts/Weapons/WeaponCrates.cs',
             'Assets/Scripts/Weapons/Arsenal.cs','.github','Packages','ProjectSettings']
# Validation workflows changed before the controls branch. Retain the older
# asset/configuration fence and also compare every protected path to its tip.
assert not git('diff','--name-only',base,'--',*[p for p in protected if p!='.github'])
base = '8e41c344a4a50f7c9b19b2e42470a9a890c3c7eb'
assert not git('diff','--name-only',base,'--',*protected)
files = {p:p.read_text(encoding='utf-8-sig') for p in sorted(Path('Assets/Scripts').rglob('*.cs'))}
names = ('CameraRig CameraClearance TraversalFrame PlayerController GameUI TouchButton TouchJoystick '
         'WeaponSystem SoldierModel GaitResponse ForestField IslandTerrainStreamer AdaptiveGraphics '
         'IslandReview NetLobby NetWeaponSync Phase1CharacterFactory').split()
print('Source references, including declarations. Text scan, not a Unity call graph.')
for name in names:
    paths = [str(p) for p,s in files.items() if re.search(r'\b'+name+r'\b',s)]
    assert paths,name
    print(name, *paths,sep='\t')
print('Possible writers, overrides and presentation gates')
patterns=r'\b(?:cam|cameraRig|view|rig|ct|pp\.vis|pp\.t)(?:\.cam)?(?:\.transform)?\.(?:position\s*=|rotation\s*=|SetPositionAndRotation\(|enabled\s*=|fieldOfView\s*=|SetActive\()|\.SetVisible\(|targetFrameRate\s*=|DefaultExecutionOrder\('
for p,s in files.items():
    for i,line in enumerate(s.splitlines(),1):
        if re.search(patterns,line): print(p,i,line.strip(),sep='\t')
for path in sorted(Path('Assets').rglob('*')):
    if path.suffix.lower() in {'.controller','.overridecontroller','.anim','.fbx','.avatar'}:
        print('asset',path,hashlib.sha256(path.read_bytes()).hexdigest(),sep='\t')
print('Protected paths unchanged relative to',base)
