"""Offline shader/source and ambience checks. Not a Unity shader compile."""
from pathlib import Path
import math,subprocess,struct,re
root=Path(__file__).resolve().parents[2]
shader=(root/'Assets/Resources/Shaders/IslandWater.shader').read_text()
water=(root/'Assets/Scripts/FX/WaterSurface.cs').read_text()
sound=(root/'Assets/Scripts/FX/OceanAmbience.cs').read_text()
terrain=(root/'Assets/Scripts/Core/IslandTerrainStreamer.cs').read_text()
# Check balanced preprocessor regions and delimiters (not HLSL compilation).
stack=[]
for line in shader.splitlines():
 text=line.strip()
 if re.match(r'#if(?:def|ndef)?\b',text):stack.append(text)
 elif text.startswith('#endif'):
  assert stack
  stack.pop()
assert not stack and shader.count('{')==shader.count('}')
assert 'WZ_WATER_LITE' in shader and 'WZ_WATER_LITE' in water
lite=shader.split('#if defined(WZ_WATER_LITE)',1)[1].split('#else',1)[0]
assert 'GetMainLight()' in lite and '_Time.y' in lite
assert 'SampleScene' not in lite
assert lite.count('SAMPLE_TEXTURE2D(_WZSurvey')==1 and 'd2<22500.0' in lite
assert 't*=1.22' in shader and 'OceanShoreFoam' in lite and 'OceanShoreFoam(shelf' in shader
assert 'bool desired=!isChannel || !low;' in water
assert 'bool scene=desired && !lite && ShoreView.Sampling;' in water
assert 'lerp(_WZDusk*.72h,lerp(.14h,.32h,_WZDusk),ocean)' in shader
assert 'OceanBands(i.world.xz,_Time.y,nearWaves)' in shader and 'half2 seaSlope=' in shader
assert 'OceanBands(i.world.xz,_Time.y,0)' in lite
assert '#if !defined(WZ_WATER_LITE)' in shader
assert 'Resources.Load<Texture2D>("Textures/OceanSlope")' in water
texture=root/'Assets/Resources/Textures/OceanSlope.png'
assert texture.read_bytes()[:8] == b'\x89PNG\r\n\x1a\n'
assert struct.unpack('>II', texture.read_bytes()[16:24])==(512,512)
assert 'sRGBTexture: 0' in texture.with_suffix('.png.meta').read_text()
assert 'enableMipMap: 1' in texture.with_suffix('.png.meta').read_text()
assert 'new Color(.035f,.32f,.40f)' in terrain
assert 'water.AddComponent<OceanAmbience>();' in terrain
assert 'source.loop=true;' in sound and 'source.spatialBlend=0f;' in sound
assert 'IslandTerrainStreamer.SampleHeight(x,z)<=River.Ocean+.18f' in sound
assert 'targetGain=lens ? ShoreGain' in sound and 'source.Stop();' in sound
print('PASS shader preprocessor and source guards: ocean motion, daylight sheen, cheap ocean-only path, coast sound')
# Model visual reflectance and gain bounds only, no shader runtime claim.
for dusk in (0,.25,.5,.75,1):
 for ocean in (0,1):
  for inc in range(101):
   f=inc/100
   ref=(.0204+.9796*f**5)*(1-ocean)+(.04+.83*f**3)*ocean
   path=dusk*.72*(1-ocean)+(.14+.18*dusk)*ocean
   assert 0<=ref<=1.0000001 and 0<=path<=.86
   if ocean and dusk==0: assert 0.13<path<.15
print('PASS 1010 modeled reflection coefficient/input cases, including daylight')
asset=root/'Assets/Resources/Audio/sea_ambience.ogg'
d=float(subprocess.check_output(['ffprobe','-v','error','-show_entries','format=duration','-of','csv=p=0',str(asset)],text=True))
assert abs(d-24)<.05
assert 'CC BY 3.0' in (root/'Assets/Resources/Audio/sea_ambience.LICENSE.txt').read_text()
raw=subprocess.check_output(['ffmpeg','-v','error','-i',str(asset),'-f','f32le','-ac','1','-ar','32000','-'])
pcm=struct.unpack('<'+'f'*(len(raw)//4),raw)
rms=math.sqrt(sum(v*v for v in pcm)/len(pcm))
assert .04<rms<.3 and max(map(abs,pcm))<.98
print(f'PASS decoded licensed natural ambience {d:.1f}s, RMS {20*math.log10(rms):.1f} dBFS; no device sound test')
