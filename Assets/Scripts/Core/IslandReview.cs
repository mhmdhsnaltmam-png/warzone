#if UNITY_EDITOR || (DEVELOPMENT_BUILD && WZ_REVIEW)
using System;
using System.IO;
using UnityEngine;
using UnityEngine.Profiling;

namespace WarZone
{
    // Opt-in gameplay sampling. Keep screenshots, sorting and disk I/O outside measured frames.
    public sealed class IslandReview : MonoBehaviour
    {
        const int Capacity = 90000;
        readonly float[] ms = new float[Capacity];
        readonly int[] tiers = new int[4];
        int count, initialGC;
        double elapsed;
        long peak;
        bool running;
        string startPose;

#if UNITY_EDITOR
        [UnityEditor.MenuItem("War Zone/Review/Measure 60 seconds")]
        static void Measure()
        {
            if (!Application.isPlaying || !CameraRig.I) return;
            var rig = CameraRig.I;
            var probe = rig.GetComponent<IslandReview>();
            if (!probe) probe = rig.gameObject.AddComponent<IslandReview>();
            if (!probe.running) probe.Begin();
        }

        [UnityEditor.MenuItem("War Zone/Review/Capture gameplay")]
        static void Capture()
        {
            if (!Application.isPlaying || !CameraRig.I || !CameraRig.I.cam) return;
            var probe = CameraRig.I.GetComponent<IslandReview>();
            if (probe && probe.running) return;
            CameraRig.I.StartCoroutine(CaptureFrame());
        }

        static System.Collections.IEnumerator CaptureFrame()
        {
            yield return new WaitForEndOfFrame();
            if (!CameraRig.I || !CameraRig.I.cam || !CameraRig.I.player) yield break;
            string path = Output();
            var frame = ScreenCapture.CaptureScreenshotAsTexture();
            File.WriteAllBytes(path+".png",frame.EncodeToPNG());
            Destroy(frame);
            File.WriteAllText(path+".txt",Pose());
            Debug.Log(path);
        }
#else
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Install() => new GameObject("Island review").AddComponent<IslandReview>();

        System.Collections.IEnumerator Start()
        {
            while (!CameraRig.I || !CameraRig.I.player || !CameraRig.I.player.isActiveAndEnabled)
                yield return null;
            yield return new WaitForSeconds(15);
            Begin();
        }
#endif
        static string Output() => Path.Combine(Application.persistentDataPath,
            "island-"+DateTime.UtcNow.ToString("yyyyMMdd-HHmmss-fff"));

        static string Pose()
        {
            Camera c = CameraRig.I.cam;
            return $"camera={c.transform.position.ToString("F4")} rotation={c.transform.rotation.ToString("F5")} fov={c.fieldOfView} " +
                $"player={CameraRig.I.player.transform.position.ToString("F4")} pixels={c.pixelWidth}x{c.pixelHeight} " +
                $"dusk={Shader.GetGlobalFloat("_WZDusk")} tier={AdaptiveGraphics.ActiveQuality} target={AdaptiveGraphics.TargetFps}";
        }

        void Begin()
        {
            if (!CameraRig.I || !CameraRig.I.player || !CameraRig.I.cam) return;
            Array.Clear(tiers,0,tiers.Length);
            count = 0;
            peak = 0;
            elapsed = 0;
            startPose = Pose();
            initialGC = GC.CollectionCount(0);
            running = true;
        }

        void Update()
        {
            if (!running) return;
            if (!Application.isFocused || Time.timeScale <= 0 || !CameraRig.I || !CameraRig.I.cam || !CameraRig.I.player)
            {
                running = false;
                Debug.LogWarning("Island review interrupted. Discarding window.");
                return;
            }
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0) return;
            ms[count++] = 1000f*dt;
            elapsed += dt;
            tiers[AdaptiveGraphics.ActiveQuality]++;
            if (count % 60 == 1) peak = Math.Max(peak,Profiler.GetTotalAllocatedMemoryLong());
#if UNITY_EDITOR
            const int duration = 60;
#else
            const int duration = 600;
#endif
            if (elapsed < duration && count < Capacity) return;
            running = false;
            int collections = GC.CollectionCount(0)-initialGC;
            Array.Sort(ms,0,count);
            int tail = Mathf.CeilToInt(count*.01f);
            double worst = 0;
            for (int i=count-tail;i<count;i++) worst += ms[i];
            float Percentile(float p) => ms[Mathf.CeilToInt(count*p)-1];
            string report = $"{SystemInfo.deviceModel} {SystemInfo.graphicsDeviceName} {Application.unityVersion}\n" +
                startPose+"\n"+Pose()+"\n"+
                $"frames={count} seconds={elapsed:F3} fps={count/elapsed:F2} low1={1000*tail/worst:F2} " +
                $"p50ms={Percentile(.5f):F2} p95ms={Percentile(.95f):F2} p99ms={Percentile(.99f):F2} " +
                $"maxMs={ms[count-1]:F2} peakSampledUnityBytes={peak} gc0={collections} tierFrames={string.Join(",",tiers)}";
            string path = Output()+".txt";
            File.WriteAllText(path,report);
            Debug.Log(path+"\n"+report);
        }
    }
}
#endif
