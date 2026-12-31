#if UNITY_EDITOR || WZ_REVIEW
using System;
using System.IO;
using UnityEngine;
using UnityEngine.Profiling;

namespace WarZone
{
    // Opt-in gameplay sampling. Keep screenshots, sorting and disk I/O outside measured frames.
    [DefaultExecutionOrder(200)]
    public sealed class IslandReview : MonoBehaviour
    {
        const int Capacity = 90000;
        readonly float[] ms = new float[Capacity];
        readonly int[] tiers = new int[4];
        int count, initialGC, overBudget, overTwoFrames;
        double longestOverrun, currentOverrun;
        double elapsed;
        long peak;
        bool running;
        string startPose;
        bool restart;
        System.Threading.Tasks.Task export;
        struct Trace
        {
            internal int frame, cap, effective, requested, collections, respawns;
            internal float cpu, gpu, distance, respawnMs, speed, fov, ads;
            internal int thermal;
            internal long unityBytes;
            internal bool waiting, visible, pressure;
        }
        readonly Trace[] trace = new Trace[Capacity];
        readonly FrameTiming[] timings = new FrameTiming[1];
        static int respawns;
        static double spawnStart;
        static float spawnMs;
        internal static void BeginRespawn()
        {
            respawns++;
            spawnStart = Time.realtimeSinceStartupAsDouble;
            spawnMs = -1;
        }
        internal static void EndRespawn()
        {
            spawnMs = (float)((Time.realtimeSinceStartupAsDouble-spawnStart)*1000);
        }

#if UNITY_EDITOR
        // Move the real controller in solo play. All captures still go through the gameplay camera.
        [UnityEditor.MenuItem("War Zone/Review/Visit/Forest road")]
        static void ForestRoad() => Visit(-688,-160,0);
        [UnityEditor.MenuItem("War Zone/Review/Visit/City")]
        static void City() => Visit(-345,30,100);
        [UnityEditor.MenuItem("War Zone/Review/Visit/Bridge west approach")]
        static void Crossing() => Visit(38,30,90);
        [UnityEditor.MenuItem("War Zone/Review/Visit/Pier")]
        static void Port() => Visit(1598,-880,85);
        [UnityEditor.MenuItem("War Zone/Review/Visit/Airfield")]
        static void Airfield() => Visit(-1140,1025,270);
        [UnityEditor.MenuItem("War Zone/Review/Visit/Yellow house approach")]
        static void House() => Visit(-52,-116,270);
        [UnityEditor.MenuItem("War Zone/Review/Visit/Parked jet approach")]
        static void Jet() => Visit(6,-48,270);
        [UnityEditor.MenuItem("War Zone/Review/Visit/Training vehicles")]
        static void Vehicles() => Visit(-30,-70,180);
        [UnityEditor.MenuItem("War Zone/Review/Visit/East village")]
        static void East() => Visit(1030,950,0);
        [UnityEditor.MenuItem("War Zone/Review/Visit/West village")]
        static void West() => Visit(-940,-230,180);
        [UnityEditor.MenuItem("War Zone/Review/Visit/Industry")]
        static void Industry() => Visit(620,-820,275);
        [UnityEditor.MenuItem("War Zone/Review/Visit/Military")]
        static void Base() => Visit(-1150,-1100,0);
        [UnityEditor.MenuItem("War Zone/Review/Visit/Board transport")]
        static void Flight() => Visit(0,0,0,true);

        static void Visit(float x,float z,float yaw,bool fly=false)
        {
            var rig=CameraRig.I;
            if (!Application.isPlaying || !rig || !rig.isActiveAndEnabled || !rig.player ||
                !rig.player.isActiveAndEnabled || !rig.player.GroundedNow || rig.player.Dropping ||
                rig.aiming || Net.NetLobby.InRoom || Time.timeScale<=0f)
            {
                Debug.LogWarning("Visit requires solo play on foot, grounded and out of ADS.");
                return;
            }
            var probe=rig.GetComponent<IslandReview>();
            if (probe && probe.running) return;
            rig.ResetFraming();
            rig.yaw=yaw;
            rig.pitch=fly ? 15f : 7f;
            if (fly) rig.player.BoardTransport();
            else rig.player.Teleport(new Vector3(x,IslandTerrainStreamer.MeshHeight(x,z)+.25f,z));
        }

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
            yield return null; // Include early respawns in the review build.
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
            if (export != null) { restart = true; return; }
            Array.Clear(tiers,0,tiers.Length);
            count = overBudget = overTwoFrames = 0;
            longestOverrun = currentOverrun = 0;
            peak = 0;
            elapsed = 0;
            startPose = Pose();
            initialGC = GC.CollectionCount(0);
            running = true;
        }

        void LateUpdate()
        {
            if (export != null)
            {
                if (!export.IsCompleted) return;
                if (export.IsFaulted) Debug.LogException(export.Exception);
                export=null;
            }
            bool ready = Application.isFocused && !GameUI.SettingsOpen && Time.timeScale > 0 &&
                CameraRig.I && CameraRig.I.cam && CameraRig.I.player;
            if (restart && ready) { restart=false; Begin(); return; }
            if (!running) return;
            if (!ready)
            {
                running = false;
                restart = true;
                if (count>0) Finish(true);
                return;
            }
            float dt = Time.unscaledDeltaTime;
            if (dt <= 0) return;
            var rig=CameraRig.I;
            var sample=new Trace
            {
                frame=Time.frameCount, cap=AdaptiveGraphics.TargetFps,
                requested=AdaptiveGraphics.RequestedQuality, effective=AdaptiveGraphics.ActiveQuality,
                collections=GC.CollectionCount(0)-initialGC, respawns=respawns, respawnMs=spawnMs,
                waiting=rig.player.RespawnReady!=null, visible=rig.body && rig.body.BodyVisible,
                speed=rig.player.HorizontalSpeed, fov=rig.cam.fieldOfView, ads=rig.AdsProgress,
                distance=Vector3.Distance(rig.cam.transform.position,rig.player.transform.position+Vector3.up*rig.player.EyeHeight),
                thermal=AdaptiveGraphics.Thermal, pressure=AdaptiveGraphics.MemoryPressure,
                unityBytes=count%60==0 ? Profiler.GetTotalAllocatedMemoryLong() : -1,
                cpu=-1, gpu=-1
            };
            // FrameTimingManager returns delayed samples. Missing timings are not zero-ms frames.
            if (FrameTimingManager.IsFeatureEnabled())
            {
                FrameTimingManager.CaptureFrameTimings();
                if (FrameTimingManager.GetLatestTimings(1,timings)>0)
                {
                    if (timings[0].cpuFrameTime>0) sample.cpu=(float)timings[0].cpuFrameTime;
                    if (timings[0].gpuFrameTime>0) sample.gpu=(float)timings[0].gpuFrameTime;
                }
            }
            trace[count]=sample;
            ms[count++] = 1000f*dt;
            elapsed += dt;
            if (dt * Math.Max(1,sample.cap) > 1f)
            {
                overBudget++;
                if (dt * Math.Max(1,sample.cap) > 2f) overTwoFrames++;
                currentOverrun += dt;
                longestOverrun = Math.Max(longestOverrun,currentOverrun);
            }
            else currentOverrun = 0;
            tiers[AdaptiveGraphics.ActiveQuality]++;
            peak = Math.Max(peak,sample.unityBytes);
#if UNITY_EDITOR
            const int duration = 60;
#else
            const int duration = 600;
#endif
            if (elapsed < duration && count < Capacity) return;
            running = false;
            Finish(false);
        }

        void Finish(bool interrupted)
        {
            int collections = GC.CollectionCount(0)-initialGC;
            string stem = Output() + (interrupted ? "-partial" : "");
            string header = $"{SystemInfo.deviceModel} {SystemInfo.graphicsDeviceName} {Application.unityVersion}\n" +
                $"partial={interrupted} ceiling={AdaptiveGraphics.HardwareCeiling} hz={AdaptiveGraphics.RefreshHz}\n"+
                startPose+"\n"+Pose()+"\n";
            export = System.Threading.Tasks.Task.Run(()=>WriteSamples(stem,header,collections));
        }

        // Begin waits for completion, so the worker owns both arrays until it returns.
        void WriteSamples(string stem,string header,int collections)
        {
            using (var writer = new StreamWriter(stem+"-trace.csv"))
            {
                writer.WriteLine("sample,unity_frame,latest_cpu_ms,latest_gpu_ms,gc0,cap,requested,effective,respawns,waiting,spawn_ready_ms,body_visible,eye_distance_m,thermal_status,memory_warning,unity_bytes,speed_m_s,fov_deg,ads_progress");
                for (int i=0; i<count; i++)
                {
                    var t=trace[i];
                    writer.WriteLine(FormattableString.Invariant($"{i},{t.frame},{t.cpu:F3},{t.gpu:F3},{t.collections},{t.cap},{t.requested},{t.effective},{t.respawns},{t.waiting},{t.respawnMs:F3},{t.visible},{t.distance:F3},{t.thermal},{t.pressure},{t.unityBytes},{t.speed:F3},{t.fov:F4},{t.ads:F4}"));
                }
            }
            // Preserve the unsorted sequence for hitch correlation. No file I/O during measurement.
            using (var writer = new StreamWriter(stem+".csv"))
            {
                writer.WriteLine("sample,frame_ms");
                for (int i=0; i<count; i++)
                    writer.WriteLine(i+","+ms[i].ToString("F4",System.Globalization.CultureInfo.InvariantCulture));
            }
            Array.Sort(ms,0,count);
            int tail = (int)Math.Ceiling(count*.01);
            double worst = 0;
            for (int i=count-tail;i<count;i++) worst += ms[i];
            float Percentile(float p) => ms[(int)Math.Ceiling(count*p)-1];
            string report = header +
                $"frames={count} seconds={elapsed:F3} fps={count/elapsed:F2} low1={1000*tail/worst:F2} " +
                $"p50ms={Percentile(.5f):F2} p95ms={Percentile(.95f):F2} p99ms={Percentile(.99f):F2} " +
                $"overCapBudget={overBudget} overTwoBudgets={overTwoFrames} longestOverBudgetSeconds={longestOverrun:F3} " +
                $"maxMs={ms[count-1]:F2} peakSampledUnityBytes={peak} gc0={collections} tierFrames={string.Join(",",tiers)}";
            string path = stem+".txt";
            File.WriteAllText(path,report);

        }
    }
}
#endif
