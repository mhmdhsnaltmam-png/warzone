using UnityEngine;
using UnityEngine.Rendering;

namespace WarZone
{
    // A visual curtain follows the same radius as the map. No colliders or local zone timer.
    internal sealed class StormFront
    {
        const int Sections = 256;
        readonly Transform ring;
        readonly Mesh mesh;
        readonly Material film;
        readonly Texture2D vapour;
        readonly MeshRenderer surface;

        internal StormFront(Transform owner)
        {
            var shader = Resources.Load<Shader>("Shaders/StormFront");
            if (!shader || !shader.isSupported) return;
            ring = new GameObject("Storm front").transform;
            ring.SetParent(owner, false);
            ring.position = Net.NetLobby.ZoneCenter;
            mesh = BuildRing();
            ring.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            vapour = MakeCloud();
            film = new Material(shader) { mainTexture = vapour };
            surface = ring.gameObject.AddComponent<MeshRenderer>();
            surface.sharedMaterial = film;
            surface.receiveShadows = false;
            surface.shadowCastingMode = ShadowCastingMode.Off;
            surface.enabled = false;
        }

        internal void Sample(Vector3 eye)
        {
            if (!surface) return;
            float radius = Net.NetLobby.ZoneRadius;
            var toCenter = eye - Net.NetLobby.ZoneCenter;
            toCenter.y = 0;
            bool visible = radius > 0 && Mathf.Abs(toCenter.magnitude - radius) < 420;
            if (surface.enabled != visible) surface.enabled = visible;
            if (visible && ring.localScale.x != radius) ring.localScale = new Vector3(radius, 1, radius);
        }

        internal void Hide() { if (surface) surface.enabled = false; }
        internal void Release()
        {
            if (film) Object.Destroy(film);
            if (vapour) Object.Destroy(vapour);
            if (mesh) Object.Destroy(mesh);
            if (ring) Object.Destroy(ring.gameObject);
        }

        static Mesh BuildRing()
        {
            var vertices = new Vector3[Sections * 2];
            var triangles = new int[Sections * 6];
            for (int i = 0; i < Sections; i++)
            {
                float a = i * (2 * Mathf.PI / Sections);
                int v = 2*i, w = (v+2) % vertices.Length, t = i*6;
                vertices[v] = new Vector3(Mathf.Cos(a), -32, Mathf.Sin(a));
                vertices[v+1] = vertices[v] + Vector3.up * 382;
                triangles[t] = v; triangles[t+1] = v+1; triangles[t+2] = w;
                triangles[t+3] = w; triangles[t+4] = v+1; triangles[t+5] = w+1;
            }
            var strip = new Mesh { name="Squall", vertices=vertices, triangles=triangles };
            strip.UploadMeshData(true);
            return strip;
        }

        // Periodic noise, generated once. Shared between both drifting scales.
        static Texture2D MakeCloud()
        {
            const int size=96;
            var tex = new Texture2D(size,size,TextureFormat.RGBA32,true,true);
            var pixels = new Color32[size*size];
            for (int i=0; i<pixels.Length; i++)
            {
                float u=(i%size)/(float)size, v=(i/size)/(float)size;
                float x=5*u+13, y=5*v+29;
                float first=Mathf.Lerp(Mathf.PerlinNoise(x,y),Mathf.PerlinNoise(x-5,y),u);
                float second=Mathf.Lerp(Mathf.PerlinNoise(x,y-5),Mathf.PerlinNoise(x-5,y-5),u);
                byte grey=(byte)(Mathf.Clamp01(Mathf.Lerp(first,second,v))*255);
                pixels[i]=new Color32(grey,grey,grey,255);
            }
            tex.SetPixels32(pixels);
            tex.Apply(true,true);
            return tex;
        }
    }
}
