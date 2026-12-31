"""Run from the repository root with Python 3, NumPy, git and the .NET 8 SDK."""
import subprocess,sys,tempfile
from pathlib import Path

def run(*args):
    subprocess.run(args,check=True)
tools=Path('Tools/controls')
with tempfile.TemporaryDirectory() as out:
    run('dotnet','build',tools/'Replay.csproj',f'-p:BaseIntermediateOutputPath={out}/obj/','-o',out,'--nologo')
    run('dotnet',Path(out)/'Replay.dll')
for test in ['audit_local.py','house4.py','entrances.py','grid_replay.py','../art/check_headlands.py']:
    run(sys.executable,'-B',tools/test)
run(sys.executable,'-B',tools/'review_trace.py','--self-test')
log=subprocess.check_output([sys.executable,'-B',tools/'compare.py','--roadmap'],text=True)
print(log)
rows=[s.split(',') for s in log.splitlines()]
for hz in ['30','60','90','120']:
    def row(label):
        return next(r[2:] for r in rows if r[:2]==[label,hz])
    def peak(label):
        return float(next(r[-1] for r in rows if r[:3]==['jamb_peak_x_m',label,hz]))
    assert row('a64471f')==row('candidate'),hz
    assert peak('candidate')<=.001 and peak('a64471f')>.01,hz
print('PASS offline only. Unity, GLES3, phones and multiplayer not exercised.')
