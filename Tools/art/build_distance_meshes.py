"""Generate index-only scenery LODs from the project's own GLBs.

Run from repository root with Python, numpy and a path to a meshoptimizer
v0.25 shared library built from https://github.com/zeux/meshoptimizer (MIT).
The library is an offline tool only. No binary plugin ships in the game.
"""
import ctypes as ct
import json
from pathlib import Path
import struct
import sys

import numpy as np

ROOT = Path("Assets/Resources")
NAMES = ("Car_Bugatti", "Prop_BR", "Prop_Caligrath", "Prop_Chicken")
P, S, F, U = ct.c_void_p, ct.c_size_t, ct.c_float, ct.c_uint


def primitives(doc):
    def walk(node_id):
        node = doc["nodes"][node_id]
        if "mesh" in node:
            yield from doc["meshes"][node["mesh"]]["primitives"]
        for i in node.get("children", []):
            yield from walk(i)
    for root in doc["scenes"][doc.get("scene", 0)]["nodes"]:
        yield from walk(root)


def array(doc, data, index):
    spec = doc["accessors"][index]
    view = doc["bufferViews"][spec["bufferView"]]
    dtype = np.dtype({5123: "<u2", 5125: "<u4", 5126: "<f4"}[spec["componentType"]])
    n = {"SCALAR": 1, "VEC2": 2, "VEC3": 3}[spec["type"]]
    offset = view.get("byteOffset", 0) + spec.get("byteOffset", 0)
    stride = view.get("byteStride", n * dtype.itemsize)
    return np.ndarray((spec["count"], n), dtype, data, offset, (stride, dtype.itemsize)).copy()


def generate(name, simplify):
    buf = (ROOT / "Real" / (name + ".bytes")).read_bytes()
    length, = struct.unpack_from("<I", buf, 12)
    doc = json.loads(buf[20:20+length])
    data = memoryview(buf)[28+length:]
    parts = list(primitives(doc))
    out = bytearray(struct.pack("<4sII", b"WZL1", len(buf), len(parts)))
    full = far = changed = 0
    worst = 0.
    for part in parts:
        assert part.get("mode", 4) == 4
        pos, normal, uv = (array(doc, data, part["attributes"][x])
                           for x in ("POSITION", "NORMAL", "TEXCOORD_0"))
        idx = array(doc, data, part["indices"]).reshape(-1).astype(np.uint32)
        assert len(pos) <= 65535 and idx.max() < len(pos) and len(idx) % 3 == 0
        full += len(idx) // 3
        reduced = idx
        if len(idx) >= 3000:
            attr = np.ascontiguousarray(np.hstack([normal, uv]), dtype=np.float32)
            weights = np.array([.12, .12, .12, .25, .25], dtype=np.float32)
            result = np.empty_like(idx)
            err = F()
            # Preserve material boundaries, UV seams, borders and existing vertex attributes.
            size = simplify(result.ctypes.data, idx.ctypes.data, len(idx), pos.ctypes.data,
                            len(pos), 12, attr.ctypes.data, 20, weights.ctypes.data, 5,
                            None, len(idx)//5, .015, 1, ct.byref(err))
            if 3 <= size < .9*len(idx):
                reduced = result[:size]
                worst = max(worst, err.value)
        far += len(reduced) // 3
        if len(reduced) == len(idx):
            out += struct.pack("<III", len(pos), len(idx), 0)
            continue
        assert reduced.max() < len(pos) and len(reduced) % 3 == 0
        # Match GlbLoader's X reflection and reversed winding.
        triangles = reduced.reshape(-1, 3)[:, [0, 2, 1]].astype("<u2")
        out += struct.pack("<III", len(pos), len(idx), len(reduced))
        out += triangles.tobytes()
        changed += 1
    assert changed and far < full
    target = ROOT / "DistanceMeshes" / (name + ".bytes")
    target.parent.mkdir(exist_ok=True)
    target.write_bytes(out)
    print(name, full, far, changed, len(parts), len(out), round(worst, 6))


if __name__ == "__main__":
    fun = ct.CDLL(sys.argv[1]).meshopt_simplifyWithAttributes
    fun.argtypes = [P, P, S, P, S, S, P, S, P, S, P, S, F, U, P]
    fun.restype = S
    for model in NAMES:
        generate(model, fun)
