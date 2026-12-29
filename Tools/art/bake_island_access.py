"""Bake a compact visibility field on existing single-node island GLBs. NumPy and embreex 4.4."""
import json
import struct
from pathlib import Path
import numpy as np
from embreex.mesh_construction import TriangleMesh
from embreex.rtcore_scene import EmbreeScene

ROOT = Path(__file__).resolve().parents[2]/"Assets/Resources/Real"
RAYS = 32

def bake(path):
    raw = path.read_bytes()
    n, = struct.unpack_from("<I",raw,12)
    doc = json.loads(raw[20:20+n])
    assert len(doc["nodes"]) == 1 and set(doc["nodes"][0]) <= {"mesh","name"}
    buf = memoryview(raw)[28+n:]

    def fetch(k,width):
        a = doc["accessors"][k]
        v = doc["bufferViews"][a["bufferView"]]
        assert "byteStride" not in v
        offset = v.get("byteOffset",0) + a.get("byteOffset",0)
        dtype = {5123:"<u2",5125:"<u4",5126:"<f4"}[a["componentType"]]
        return np.frombuffer(buf,dtype,width*a["count"],offset).reshape(-1,width)

    primitives = doc["meshes"][0]["primitives"]
    vertices, normals, surfaces = [], [], []
    for p in primitives:
        points = fetch(p["attributes"]["POSITION"],3)
        vertices.append(points)
        normals.append(fetch(p["attributes"]["NORMAL"],3))
        if doc["materials"][p["material"]]["name"] not in ("glass","glass_clear","grate"):
            surfaces.append(points[fetch(p["indices"],1).reshape(-1,3)])
    pos = np.concatenate(vertices)
    normal = np.concatenate(normals)
    lengths = np.linalg.norm(normal,axis=1)
    assert (lengths > .9).all() and (lengths < 1.1).all()
    normal /= lengths[:,None]
    scene = EmbreeScene()
    geometry = TriangleMesh(scene,np.concatenate(surfaces))
    # Bias along the authored normal to avoid self-intersections. Use model-relative lengths.
    width = np.ptp(pos,axis=0)[[0,2]].max()
    origin = np.ascontiguousarray(pos+normal*(width*.00038),dtype=np.float32)
    t = np.cross(normal,np.where((abs(normal[:,1])>.92)[:,None],[1,0,0],[0,1,0]))
    t /= np.linalg.norm(t,axis=1)[:,None]
    b = np.cross(normal,t)
    occlusion, blocked = np.zeros((2,len(pos)))
    for i in range(RAYS):
        u = (i+.5)/RAYS
        theta = i*2.399963229728653
        ray = normal*np.sqrt(1-u)+(t*np.cos(theta)+b*np.sin(theta))*np.sqrt(u)
        distance = scene.run(origin,np.ascontiguousarray(ray,np.float32),query="DISTANCE")
        occlusion += np.maximum(0,1-distance/(width*.145))
        blocked += distance < width*1.4
    assert geometry is not None
    field = np.rint(np.stack([occlusion,blocked],axis=1)*(255/RAYS)).astype("uint8")
    assert field.max()>0 and (field[:,1]>=field[:,0]).all()
    print(path.stem,len(pos),"vertices, mean near and room occlusion",np.round(field.mean(0)/255,3))
    name = path.stem.encode("ascii")
    return (struct.pack("<B",len(name))+name+struct.pack("<iH",len(raw),len(vertices))
            +b"".join(struct.pack("<H",len(v)) for v in vertices)+field.tobytes())

if __name__ == "__main__":
    blocks = [bake(p) for p in sorted(ROOT.glob("Bld_*.bytes"))]
    assert len(blocks)==7
    (ROOT/"IslandAccess.bytes").write_bytes(b"WZA1"+bytes([len(blocks)])+b"".join(blocks))
