"""Replay both Git baseline and working sources outside Assets. Requires git + .NET 8."""
import os, sys
from pathlib import Path
import shutil
import subprocess
import tempfile

BASE = '817c97b3005cc326f5e04b496e6d6948d4c4fc8c'
ROADMAP = '--roadmap' in sys.argv
if ROADMAP:
    BASE = 'a64471fcb428b97d3506725f66de11089798c5c0'
HERE = Path(__file__).resolve().parent
ROOT = HERE.parents[1]
PROJECT = (HERE / 'Replay.csproj').read_text()
UNITS = [p.split('Assets/Scripts/')[1] for p in PROJECT.replace(';', '"').split('"') if 'Assets/Scripts/' in p]


def source(path, before):
    filename = 'Assets/Scripts/' + path
    if before:
        return subprocess.check_output(['git', 'show', BASE + ':' + filename], cwd=ROOT, text=True)
    return (ROOT / filename).read_text()


def replay(before):
    with tempfile.TemporaryDirectory() as d:
        path = Path(d)
        cs = PROJECT.replace('Precision.cs;', '').replace('../../Assets/Scripts/', '').replace('Replay.cs;', 'Comparison.cs;')
        for key in UNITS:
            if before and not (ROADMAP and key=="Core/FrameBudget.cs") and key in ("Core/FrameBudget.cs","Player/TrainSpring.cs","Net/RemotePresentation.cs"):
                cs = cs.replace(";" + key, "")
                continue
            if before and not ROADMAP and key == 'Player/ControlMotion.cs':
                cs = cs.replace(key + ';', '')
                continue
            (path / key).parent.mkdir(exist_ok=True)
            (path / key).write_text(source(key, before))
        (path / 'Comparison.csproj').write_text(cs)
        shutil.copy(HERE / 'TestWorld.cs', path)
        code = (HERE / 'Comparison.cs').read_text()
        if ROADMAP:
            code = '#define ROADMAP\n' + code.replace('string label="after"', 'string label="'+('a64471f' if before else 'candidate')+'"')
        elif before:
            ui = source('UI/GameUI.cs', True)
            start = ui.index('static Vector2 SoftDead(')
            end = ui.index('void UpdateAimGyro', start)
            code = '#define BEFORE\n' + code.replace('// BASELINE_FILTER', ui[start:end])
        (path / 'Comparison.cs').write_text(code)
        env = dict(os.environ, DOTNET_NOLOGO='1', DOTNET_CLI_TELEMETRY_OPTOUT='1')
        subprocess.run(['dotnet', 'run', '--project', 'Comparison.csproj'], cwd=d, env=env, check=True)


if __name__ == '__main__':
    replay(True)
    replay(False)
