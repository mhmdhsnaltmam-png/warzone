using UnityEngine;

namespace WarZone
{
    // Short world-space history: the arc follows bends without borrowing gameplay RNG.
    internal sealed class SprintArc : MonoBehaviour
    {
        const int N = 13;
        readonly Vector3[] path = new Vector3[N];
        LineRenderer core, glow;
        Material lightMat;
        int count;
        float last, sample;

        internal void Prepare()
        {
            var shader = Resources.Load<Shader>("Shaders/SheetLight");
            if (!shader || !shader.isSupported) return;
            lightMat = new Material(shader) { mainTexture = Texture2D.whiteTexture };
            core = Make(.023f);
            glow = Make(.095f);
        }

        LineRenderer Make(float width)
        {
            var obj = new GameObject("Sprint arc");
            obj.transform.SetParent(transform, false);
            var line = obj.AddComponent<LineRenderer>();
            line.enabled = false;
            line.useWorldSpace = true;
            line.positionCount = 0;
            line.startWidth = width;
            line.endWidth = .001f;
            line.sharedMaterial = lightMat;
            line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            line.receiveShadows = false;
            return line;
        }

        internal void Track(Vector3 p)
        {
            if (!core) return;
            float now = Time.time;
            if (now-last > .12f || (path[0]-p).sqrMagnitude > 2.25f) count = 0;
            last = now;
            if (count == 0 || now >= sample)
            {
                count = Mathf.Min(count+1,N);
                for (int i=count-1; i>0; i--) path[i] = path[i-1];
                sample = now+.029f;
            }
            path[0] = p;
        }

        void LateUpdate()
        {
            if (!core || count == 0) return;
            float fade = Mathf.Clamp01(1f-(Time.time-last)*8f);
            if (fade <= 0f) { count=0; core.enabled=glow.enabled=false; return; }
            bool high = AdaptiveGraphics.ActiveQuality >= 2;
            core.enabled = count > 1;
            glow.enabled = high && core.enabled;
            core.positionCount = glow.positionCount = count;
            core.startColor = new Color(1,.37f,.34f,fade);
            glow.startColor = new Color(1,.015f,.01f,.4f*fade);
            core.endColor = glow.endColor = new Color(1,0,0,0);
            int tick = Mathf.FloorToInt(Time.time*23f);
            for (int i=0; i<count; i++)
            {
                int h = unchecked((tick*16777619 ^ i*73856093)*19349663);
                float jitter = i == 0 ? 0f : .00072f;
                Vector3 point = path[i] + new Vector3((h&255)-128,((h>>8)&255)-128,((h>>16)&255)-128)*jitter;
                core.SetPosition(i,point);
                if (high) glow.SetPosition(i,point);
            }
        }

        void OnDestroy() { if (lightMat) Destroy(lightMat); }
    }
}
