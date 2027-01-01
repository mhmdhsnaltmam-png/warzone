"""Offline checks for the supplied rifle. Run from project root with Python and Pillow."""
from pathlib import Path
import io, json, struct, wave
from PIL import Image

root = Path("Assets/Resources")
data = (root/"Real/wz_green.bytes").read_bytes()
magic, version, length, n, kind = struct.unpack_from("<4sIII4s",data)
assert (magic,version,length,kind)==(b"glTF",2,len(data),b"JSON")
doc = json.loads(data[20:20+n])
raw = data[28+n:]
assert len(raw)==doc["buffers"][0]["byteLength"]
assert {"Sight","Rail"} <= {o["name"] for o in doc["nodes"]}
def view(i):
    v=doc["bufferViews"][i]
    start=v.get("byteOffset",0)
    end=start+v["byteLength"]
    assert start%4==0 and end<=len(raw)
    return raw[start:end]
assert len(doc["images"])==6
for image in doc["images"]:
    tex=Image.open(io.BytesIO(view(image["bufferView"])))
    assert max(tex.size)<=1024
    tex.load()
triangles=0
for mesh in doc["meshes"]:
    for part in mesh["primitives"]:
        vertices=doc["accessors"][part["attributes"]["POSITION"]]["count"]
        count=vertices
        if "indices" in part:
            a=doc["accessors"][part["indices"]]
            count=a["count"]
            fmt={5123:"H",5125:"I"}[a["componentType"]]
            assert max(struct.unpack_from(f"<{count}{fmt}",view(a["bufferView"]),a.get("byteOffset",0)))<vertices
        assert count%3==0 and vertices<65536
        triangles+=count//3
print("GLB triangles",triangles,"meshes",len(doc["meshes"]))
for name in ("green_out","green_in","green_rack","shot_green","shot_green_fast"):
    with wave.open(str(root/f"Audio/{name}.wav")) as f:
        n=f.getnframes()
        assert (f.getnchannels(),f.getsampwidth(),f.getframerate())==(1,2,24000)
        samples=struct.unpack(f"<{n}h",f.readframes(n))
        assert 5000<max(map(abs,samples))<32767
        print(name,n/24000,"seconds")
frame,grid=[Image.open(root/f"Reticles/green_{name}.png") for name in ("frame","grid")]
assert frame.size==(768,960) and grid.size==(1254,1254)
centre=(384,312)
assert frame.getpixel(centre)[3]<20 and grid.getpixel((626,551))[1]>240
assert grid.getpixel((626,551))[3]>230
for pos in [(0,0),(500,456),(760,650),(490,645),(771,458)]:
    assert grid.getpixel(pos)[3]<20, pos
code=Path("Assets/Scripts/UI/ScopeOverlay.cs").read_text()
assert "626.5f/1254f,1f-551.5f/1254f" in code
assert "customHousing.enabled = custom;" in code and "greenMarks.enabled = !custom;" in code
for height in (720,1080,1440,2160):
    assert abs((551.5-1254*(1-(1-551.5/1254)))*height/940)<.001
    assert abs((312-960*(1-.675))*height/940)<.001
print("Reticle axis and transparent window OK")
