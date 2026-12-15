#if UNITY_EDITOR && WZ_VISUAL_CHECK
using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace WarZone.EditorTools
{
    /// Visual check: runs the game in play mode (software rendering), poses the player
    /// and saves screenshots to visual-check/. Compiled ONLY when WZ_VISUAL_CHECK is defined
    /// (the workflow adds Assets/csc.rsp); the normal game build never sees this code.
    [InitializeOnLoad]
    public static class VisualCheck
    {
        const string RunKey = "wz_vc_run";
        const string OutDir = "visual-check";
        const int Width = 1280, Height = 720;

        struct Shot
        {
            public string name;
            public Action<CameraRig, WeaponSystem> setup;
        }

        static Shot[] shots;
        static int step, phase, nextFrame, errorLines;
        static bool inited;
        static double playBegan = -1;

        static VisualCheck()
        {
            if (!SessionState.GetBool(RunKey, false)) return;
            Application.logMessageReceived += OnLog;
            EditorApplication.update += Tick;
        }

        // Entry point: -executeMethod WarZone.EditorTools.VisualCheck.Run
        public static void Run()
        {
            Directory.CreateDirectory(Dir());
            File.WriteAllText(Path.Combine(Dir(), "report.txt"), "VISUAL CHECK started " + DateTime.UtcNow.ToString("u") + "\n");
            try { Phase1AssetImporter.Prepare(); Log("Phase1 prepare done"); }
            catch (Exception e) { Log("Phase1 prepare FAILED: " + e.Message); }
            try { WarZoneUrpSetup.ConfigureForBuild(); Log("URP configure done"); }
            catch (Exception e) { Log("URP configure FAILED: " + e.Message); }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            EditorSceneManager.OpenScene("Assets/Scenes/Main.unity");
            SessionState.SetBool(RunKey, true);
            Log("entering play mode");
            EditorApplication.isPlaying = true;
        }

        static string Dir()
        {
            return Path.Combine(Directory.GetParent(Application.dataPath).FullName, OutDir);
        }

        static void Log(string line)
        {
            try
            {
                Directory.CreateDirectory(Dir());
                File.AppendAllText(Path.Combine(Dir(), "report.txt"), line + "\n");
            }
            catch (Exception) { }
            Debug.Log("[VisualCheck] " + line);
        }

        static void OnLog(string condition, string stack, LogType type)
        {
            bool bad = type == LogType.Error || type == LogType.Exception || type == LogType.Assert;
            bool weapon = condition != null && condition.StartsWith("[WEAPON-ANCHOR]");
            if (!bad && !weapon) return;
            if (++errorLines > 120) return;
            string c = condition ?? "";
            if (c.Length > 300) c = c.Substring(0, 300);
            try { File.AppendAllText(Path.Combine(Dir(), "report.txt"), "LOG[" + type + "] " + c + "\n"); }
            catch (Exception) { }
        }

        static Shot S(string n, Action<CameraRig, WeaponSystem> a)
        {
            return new Shot { name = n, setup = a };
        }

        static void View(CameraRig r, bool firstPerson)
        {
            if (r.firstPerson != firstPerson) r.ToggleView();
        }

        static void BuildShots()
        {
            shots = new[]
            {
                S("01_tpp_stand_m4ice", (r, w) => { View(r, false); r.player.stance = Stance.Stand; w.Select(0); w.SetAim(false); }),
                S("02_tpp_aim_m4ice", (r, w) => { w.SetAim(true); }),
                S("03_fp_hip_m4ice", (r, w) => { w.SetAim(false); View(r, true); }),
                S("04_fp_ads_m4ice", (r, w) => { w.SetAim(true); }),
                S("05_fp_hip_pistol", (r, w) => { w.SetAim(false); w.Select(6); }),
                S("06_tpp_pistol", (r, w) => { View(r, false); }),
                S("07_tpp_m4fire", (r, w) => { w.Select(2); }),
                S("08_tpp_crouch_m4fire", (r, w) => { r.player.stance = Stance.Crouch; }),
                S("09_tpp_prone_m4fire", (r, w) => { r.player.stance = Stance.Prone; }),
                S("10_fp_prone_m4fire", (r, w) => { View(r, true); }),
            };
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) return;
            double now = EditorApplication.timeSinceStartup;
            if (playBegan < 0) playBegan = now;
            if (now - playBegan > 900) { Finish(2, "timeout waiting for the game to start"); return; }
            if (Time.frameCount < nextFrame) return;

            var rig = CameraRig.I;
            if (rig == null || rig.cam == null || rig.player == null || rig.body == null) return;
            var ws = Object.FindFirstObjectByType<WeaponSystem>();
            if (ws == null || ws.slots == null || ws.Current == null) return;
            if (shots == null) BuildShots();

            if (!inited)
            {
                inited = true;
                nextFrame = Time.frameCount + 150;
                Log("game ready after " + (now - playBegan).ToString("F0") + "s, frame " + Time.frameCount);
                return;
            }
            if (step >= shots.Length) { Finish(0, "all shots done"); return; }

            var shot = shots[step];
            if (phase == 0)
            {
                try { shot.setup(rig, ws); }
                catch (Exception e) { Log("setup failed " + shot.name + ": " + e.Message); }
                phase = 1;
                nextFrame = Time.frameCount + 60;
                return;
            }

            bool ok = Capture(rig.cam, shot.name);
            Log((ok ? "SHOT " : "SHOT_FAILED ") + shot.name + " " + State(rig, ws));
            step++;
            phase = 0;
            nextFrame = Time.frameCount + 5;
        }

        static string State(CameraRig r, WeaponSystem w)
        {
            var holder = GameObject.Find("WeaponHolder");
            string hp = holder != null ? holder.transform.position.ToString("F2") : "none";
            return "fp=" + r.firstPerson + " aim=" + w.Aiming + " weapon=" + w.index +
                   " stance=" + r.player.stance + " cam=" + r.cam.transform.position.ToString("F2") +
                   " holder=" + hp + " armRig=" + (r.body != null && r.body.HasArmRig);
        }

        static bool Capture(Camera cam, string name)
        {
            RenderTexture rt = null;
            Texture2D tex = null;
            var prevTarget = cam.targetTexture;
            var prevActive = RenderTexture.active;
            try
            {
                rt = new RenderTexture(Width, Height, 24, RenderTextureFormat.ARGB32);
                cam.targetTexture = rt;
                cam.Render();
                RenderTexture.active = rt;
                tex = new Texture2D(Width, Height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, Width, Height), 0, 0);
                tex.Apply();
                File.WriteAllBytes(Path.Combine(Dir(), name + ".png"), tex.EncodeToPNG());
                return true;
            }
            catch (Exception e)
            {
                Log("capture exception " + name + ": " + e.Message);
                return false;
            }
            finally
            {
                cam.targetTexture = prevTarget;
                RenderTexture.active = prevActive;
                if (tex != null) Object.DestroyImmediate(tex);
                if (rt != null) { rt.Release(); Object.DestroyImmediate(rt); }
            }
        }

        static void Finish(int code, string msg)
        {
            Log("FINISH code=" + code + " " + msg);
            EditorApplication.Exit(code);
        }
    }
}
#endif
