"""Pack the island's seven static building exteriors. Requires Python 3, NumPy and Pillow."""
import io
import json
import struct
from pathlib import Path
import numpy as np
from PIL import Image, ImageStat

ROOT = Path(__file__).resolve().parents[2] / "Assets/Resources"
EXCLUDE = {"plaster", "floor_wood", "floor_tile", "furn_wood", "furn_fab", "screen",
           "desk", "rack", "lamp", "glass_clear", "grate"}


def exterior(path):
    data = path.read_bytes()
    size, = struct.unpack_from("<I", data, 12)
    doc = json.loads(data[20:20+size])
    assert len(doc["nodes"]) == 1 and set(doc["nodes"][0]) <= {"name", "mesh"}
    blob = memoryview(data)[28+size:]

    def view(index):
        item = doc["bufferViews"][index]
        start = item.get("byteOffset", 0)
        return blob[start:start+item["byteLength"]]

    def array(index, width):
        acc = doc["accessors"][index]
        vt = acc["bufferView"]
        assert "byteStride" not in doc["bufferViews"][vt]
        typ = {5123: "<u2", 5125: "<u4", 5126: "<f4"}[acc["componentType"]]
        return np.frombuffer(view(vt), typ, width*acc["count"], acc.get("byteOffset", 0)).reshape(-1,width)

    def tint(mat):
        pbr = mat["pbrMetallicRoughness"]
        rgb = np.array(pbr.get("baseColorFactor", [1]*4)[:3], float)
        if "baseColorTexture" in pbr:
            image = doc["textures"][pbr["baseColorTexture"]["index"]]["source"]
            with Image.open(io.BytesIO(view(doc["images"][image]["bufferView"]))) as source:
                rgb *= np.array(ImageStat.Stat(source).mean[:3])/255
        return bytes(np.clip(np.rint(rgb*255),0,255).astype("uint8"))

    primitives = doc["meshes"][0]["primitives"]
    geometry = [array(p["attributes"]["POSITION"], 3) * [-1,1,1] for p in primitives]
    verts = np.concatenate(geometry)
    lo, hi = verts.min(0), verts.max(0)
    origin = (lo+hi)/2
    origin[1] = lo[1]
    width = max((hi-lo)[[0,2]])
    blocks = []
    original = 0
    for prim, positions in zip(primitives, geometry):
        mat = doc["materials"][prim["material"]]
        ids = array(prim["indices"], 1).reshape(-1,3)[:,::-1]
        original += len(ids)
        if mat["name"] in EXCLUDE:
            continue
        # Ignore subpixel hardware. Keep the GLB loader's mirrored X, winding and pivot.
        triangles = ((positions-origin)/width)[ids]
        a,b,c = triangles.transpose(1,0,2)
        areas = np.linalg.norm(np.cross(b-a,c-a),axis=1)
        packed = np.rint(triangles[areas > .00095]*4096)
        assert np.abs(packed).max(initial=0) < 32767
        if len(packed):
            blocks.append((tint(mat),packed.astype("<i2")))
    count = sum(len(b) for _, b in blocks)
    assert 0 < count < 21845
    print(path.stem, original, "->", count)
    name = path.stem.encode("ascii")
    return bytes([len(name)]) + name + struct.pack("<H",count) + b"".join(
        color + triangle.tobytes() for color, group in blocks for triangle in group)


if __name__ == "__main__":
    shapes = [exterior(path) for path in sorted((ROOT/"Real").glob("Bld_*.bytes"))]
    assert len(shapes) == 7
    (ROOT/"Real/IslandSkyline.bytes").write_bytes(b"WZL1"+bytes([len(shapes)])+b"".join(shapes))
