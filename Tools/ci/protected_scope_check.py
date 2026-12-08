#!/usr/bin/env python3
"""Fail CI if a development branch changes protected UAV/drone source or assets."""
from pathlib import Path
import subprocess
import sys

EXPECTED_BLOBS = {
    "Assets/Resources/Real/Prop_UAV.bytes": "7872b88fb6fce0c34921e1858f3f4150c06ea2a0",
    "Assets/Scripts/Core/MiniDroneProjectile.cs": "a947f508e6c260af1af840194d1c3176aade20a2",
    "Assets/Scripts/Core/MiniDroneProjectile.cs.meta": "3014a6577196d12a1c5c68a727fb9f940f53e3c3",
    "Assets/Scripts/Core/MiniDroneSystem.cs": "12b5f483c895f3e759624351aa108db6334fcc1d",
    "Assets/Scripts/Core/MiniDroneSystem.cs.meta": "4522e10c8e799000001d15974ae5856ce1485b3f",
    "Assets/Scripts/Core/UavFlight.cs": "b3a576b5ae396e9a9dd1dad9b75db17c6243853f",
}
PROTECTED_TOKENS = ("uav", "drone")


def git(*args):
    return subprocess.check_output(["git", *args], text=True).strip()


def main():
    if len(sys.argv) != 2:
        print("Usage: protected_scope_check.py <base-ref>", file=sys.stderr)
        return 2

    base = sys.argv[1]
    changed = git("diff", "--name-only", f"{base}...HEAD").splitlines()
    blocked = []
    for path in changed:
        lower = path.lower()
        if any(token in lower for token in PROTECTED_TOKENS):
            blocked.append(path)

    if blocked:
        print("FAIL: protected UAV/drone paths changed:")
        for path in blocked:
            print(f"  {path}")
        return 1

    errors = []
    for path, expected in EXPECTED_BLOBS.items():
        try:
            actual = git("rev-parse", f"HEAD:{path}")
        except subprocess.CalledProcessError:
            errors.append(f"missing protected file: {path}")
            continue
        if actual != expected:
            errors.append(f"protected blob changed: {path} expected={expected} actual={actual}")

    if errors:
        print("FAIL: protected-file integrity check:")
        for error in errors:
            print(f"  {error}")
        return 1

    print(f"PASS: {len(EXPECTED_BLOBS)} protected file blobs unchanged; no UAV/drone paths changed relative to {base}")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
