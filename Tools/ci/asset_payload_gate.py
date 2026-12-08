#!/usr/bin/env python3
"""Fail closed until WAR ZONE contains the required real asset payload.

Only unpacked, non-empty game asset files under Assets/ are counted.
Archives, Unity metadata/source files, documentation, and Git LFS pointer
stubs are excluded. This is a size gate, not a license audit; provenance
must still be recorded in Docs/ASSET_SOURCES.md.
"""
from pathlib import Path
import sys

ROOT = Path(__file__).resolve().parents[2]
ASSET_ROOT = ROOT / "Assets"
MIN_BYTES = 3 * 1024 ** 3
ASSET_EXTENSIONS = {
    ".fbx", ".obj", ".glb", ".gltf", ".bytes", ".dae", ".3ds", ".blend",
    ".png", ".jpg", ".jpeg", ".tga", ".bmp", ".tif", ".tiff", ".exr", ".hdr",
    ".psd", ".wav", ".mp3", ".ogg", ".aiff", ".flac", ".mp4", ".webm",
    ".mov", ".m4v"
}
LFS_HEADER = b"version https://git-lfs.github.com/spec/v1"

def main() -> int:
    if not ASSET_ROOT.is_dir():
        print("ASSET_GATE: FAIL — Assets/ directory is missing.")
        return 2

    entries = []
    lfs_stubs = []
    for path in ASSET_ROOT.rglob("*"):
        if not path.is_file() or path.suffix.lower() not in ASSET_EXTENSIONS:
            continue
        try:
            size = path.stat().st_size
            if size <= 0:
                continue
            with path.open("rb") as stream:
                head = stream.read(128)
            if head.startswith(LFS_HEADER):
                lfs_stubs.append(path.relative_to(ROOT).as_posix())
                continue
            entries.append((size, path.relative_to(ROOT).as_posix()))
        except OSError as exc:
            print(f"ASSET_GATE: cannot inspect {path}: {exc}")
            return 2

    total = sum(size for size, _ in entries)
    print(f"Asset files counted: {len(entries)}")
    print(f"Unpacked asset payload: {total:,} bytes ({total / 1024**3:.3f} GiB)")
    print(f"Required payload: {MIN_BYTES:,} bytes (3.000 GiB)")
    print(f"Git LFS pointer stubs excluded: {len(lfs_stubs)}")
    print("Largest assets:")
    for size, name in sorted(entries, reverse=True)[:15]:
        print(f"  {size:>14,}  {name}")

    if total < MIN_BYTES:
        missing = MIN_BYTES - total
        print(f"ASSET_GATE: FAIL — {missing:,} more bytes of real, unpacked assets are required.")
        print("Do not start Unity/Android build until the payload gate is met.")
        return 1

    print("ASSET_GATE: PASS — minimum real asset payload reached.")
    print("Reminder: verify license/provenance and mobile suitability before release.")
    return 0

if __name__ == "__main__":
    sys.exit(main())
