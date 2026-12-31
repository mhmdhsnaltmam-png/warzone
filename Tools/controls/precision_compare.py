"""Run the same synthetic touch/camera route on both revisions without changing the checkout."""
from pathlib import Path
import subprocess
import tempfile
from compare import HERE, ROOT, PROJECT, UNITS

base = '8e41c344a4a50f7c9b19b2e42470a9a890c3c7eb'
for version in (base, 'candidate'):
    print(version, flush=True)
    with tempfile.TemporaryDirectory() as directory:
        tmp = Path(directory)
        (tmp/'Replay.csproj').write_text(PROJECT.replace('../../Assets/Scripts/', ''))
        for unit in UNITS:
            name = 'Assets/Scripts/' + unit
            target = tmp/unit
            target.parent.mkdir(exist_ok=True)
            target.write_bytes(subprocess.check_output(['git','show',base+':'+name],cwd=ROOT)
                               if version == base else (ROOT/name).read_bytes())
        for name in ('Precision.cs','TestWorld.cs','Replay.cs'):
            code = (HERE/name).read_text()
            if version == base:
                # Old traversal API required the sprint speed as its fourth argument.
                code = '#define BASELINE\n' + code.replace('frame.Tick(1f/hz,false,true,22-', 'frame.Tick(1f/hz,false,true,8,22-')
            (tmp/name).write_text(code)
        subprocess.run(['dotnet','run','--project','Replay.csproj','--','--measure'], cwd=tmp,check=True)
