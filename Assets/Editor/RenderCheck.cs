using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace WarZone.EditorTools
{
    /// فحص بصري على خادم البناء: يشغّل اللعبة في المحرر ويصوّر السلاح في يد الجندي.
    public static class RenderCheck
    {
        static readonly string[] Weapons = { "m4_ice", "m4_fire" };
        static readonly StringBuilder report = new StringBuilder();
        static string outDir;
        static int step, waitFrame;
        static double deadline;

        public static void Run()
        {
            outDir = Path.GetFullPath("render-out");
            Directory.CreateDirectory(outDir);
            Phase1AssetImporter.Prepare();
            WarZoneUrpSetup.ConfigureForBuild();
            EditorSceneManager.OpenScene("Assets/Scenes/Main.unity");
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            Application.logMessageReceived += OnLog;
            deadline = EditorApplication.timeSinceStartup + 600;
            EditorApplication.update += Tick;
            EditorApplication.EnterPlaymode();
        }

        static void OnLog(string msg, string stack, LogType type)
        {
            if (type != LogType.Log && report.Length < 40000) report.AppendLine(type + ": " + msg);
        }

        static string[] FpShots = { "hip", "aim" };
        static int fpIndex = -1, fpWait;
        static CameraRig fpRig;

        static void Tick()
        {
            try
            {
                if (EditorApplication.timeSinceStartup > deadline) { report.AppendLine("TIMEOUT at step " + step); Finish(1); return; }
                if (!EditorApplication.isPlaying) return;
                EditorApplication.QueuePlayerLoopUpdate();
                var ws = UnityEngine.Object.FindFirstObjectByType<WeaponSystem>();
                if (ws == null || ws.slots == null || Camera.main == null) return;
                if (fpIndex >= 0)
                {
                    if (Time.frameCount < fpWait) return;
                    Shot(Camera.main, Weapons[step] + "_fps_" + FpShots[fpIndex] + ".png");
                    fpIndex++;
                    if (fpIndex < FpShots.Length) { ws.SetAim(true); fpWait = Time.frameCount + 60; return; }
                    ws.SetAim(false); fpRig.ToggleView(); fpIndex = -1;
                    step++; waitFrame = 0;
                    if (step >= Weapons.Length) Finish(0);
                    return;
                }
                if (waitFrame == 0) { Choose(ws); waitFrame = Time.frameCount + 90; return; }
                if (Time.frameCount < waitFrame) return;
                Capture(ws, Weapons[step]);
                fpRig = Camera.main.GetComponent<CameraRig>();
                if (fpRig == null) { report.AppendLine("no CameraRig"); Finish(1); return; }
                fpRig.ToggleView(); ws.SetAim(false);
                fpIndex = 0; fpWait = Time.frameCount + 60;
            }
            catch (Exception e) { report.AppendLine(e.ToString()); Finish(1); }
        }

        static void Choose(WeaponSystem ws)
        {
            for (int i = 0; i < ws.slots.Length; i++)
                if (ws.slots[i].s.id == Weapons[step]) { ws.Select(i); return; }
            report.AppendLine("no slot " + Weapons[step]);
        }

        static void Capture(WeaponSystem ws, string id)
        {
            var model = ws.Current.model;
            var rs = model.GetComponentsInChildren<Renderer>(true);
            report.AppendLine("== " + id + " active=" + model.activeInHierarchy + " renderers=" + rs.Length);
            foreach (var r in rs)
            {
                var m = r.sharedMaterial;
                report.AppendLine("  " + r.name + " enabled=" + r.enabled + " size=" + r.bounds.size.ToString("F3") + " center=" + r.bounds.center.ToString("F2")
                    + " shader=" + (m == null ? "none" : m.shader.name + " supported=" + m.shader.isSupported + " mat=" + m.name));
            }
            var cam = Camera.main;
            Shot(cam, id + "_game.png");
            if (rs.Length == 0) return;
            var b = rs[0].bounds;
            foreach (var r in rs) b.Encapsulate(r.bounds);
            var go = new GameObject("CloseCam");
            var close = go.AddComponent<Camera>();
            close.CopyFrom(cam);
            close.fieldOfView = 35f;
            var right = model.transform.right;
            foreach (var side in new[] { 1f, -1f })
            {
                close.transform.position = b.center + right * side * 1.7f + Vector3.up * .25f;
                close.transform.LookAt(b.center);
                Shot(close, id + (side > 0 ? "_right.png" : "_left.png"));
            }
            UnityEngine.Object.DestroyImmediate(go);
        }

        static void Shot(Camera cam, string name)
        {
            var rt = new RenderTexture(1280, 720, 24);
            var old = cam.targetTexture;
            cam.targetTexture = rt;
            cam.Render();
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(outDir, name), tex.EncodeToPNG());
            RenderTexture.active = null;
            cam.targetTexture = old;
            rt.Release();
        }

        static void Finish(int code)
        {
            EditorApplication.update -= Tick;
            File.WriteAllText(Path.Combine(outDir, "report.txt"), report.ToString());
            EditorApplication.Exit(code);
        }
    }
}
