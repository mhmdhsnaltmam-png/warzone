using System;
using System.Threading.Tasks;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using Unity.Services.Vivox;
using UnityEngine;
using UnityEngine.UI;
#if UNITY_ANDROID && !UNITY_EDITOR
using UnityEngine.Android;
#endif

namespace WarZone.Net
{
    /// صوت الغرفة عبر Unity Vivox: قناة جماعية باسم رمز الغرفة.
    /// يبدأ تلقائياً عند الدخول لغرفة ويخرج عند مغادرتها، مع زر لفتح/كتم المايك.
    /// لا يعدّل NetLobby: يقرأ NetLobby.InRoom ورمز الجلسة من MultiplayerService.
    public class NetVoice : MonoBehaviour
    {
        static NetVoice inst;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (inst != null) return;
            var go = new GameObject("NetVoice");
            DontDestroyOnLoad(go);
            inst = go.AddComponent<NetVoice>();
        }

        string room = "";          // رمز الغرفة المتصل بصوتها حالياً
        bool busy, vivoxReady, micMuted, failed;
        float nextPoll, retryAt;
        string stateText = "";

        Font font;
        GameObject btnGo;
        Image btnImg;
        Text btnText;

        void Start() { BuildUi(); }

        static string CurrentRoomCode()
        {
            try
            {
                if (UnityServices.State != ServicesInitializationState.Initialized) return "";
                foreach (var kv in MultiplayerService.Instance.Sessions)
                    if (kv.Value != null && !string.IsNullOrEmpty(kv.Value.Code)) return kv.Value.Code;
            }
            catch (Exception) { }
            return "";
        }

        void Update()
        {
            if (Time.unscaledTime < nextPoll) return;
            nextPoll = Time.unscaledTime + 1f;
            if (btnGo != null && btnGo.activeSelf != NetLobby.InRoom) btnGo.SetActive(NetLobby.InRoom);
            if (busy) return;
            string want = NetLobby.InRoom ? CurrentRoomCode() : "";
            if (want == room) return;
            if (!string.IsNullOrEmpty(room)) { LeaveVoice(); return; }
            if (!string.IsNullOrEmpty(want) && Time.unscaledTime >= retryAt) JoinVoice(want);
        }

        async Task RequestMic()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (!Permission.HasUserAuthorizedPermission(Permission.Microphone))
            {
                Permission.RequestUserPermission(Permission.Microphone);
                float until = Time.unscaledTime + 20f;
                while (!Permission.HasUserAuthorizedPermission(Permission.Microphone) && Time.unscaledTime < until)
                    await Task.Delay(300);
            }
#else
            await Task.CompletedTask;
#endif
        }

        async void JoinVoice(string code)
        {
            busy = true; failed = false;
            SetState("صوت: جاري الاتصال...");
            try
            {
                await RequestMic();
                if (!vivoxReady)
                {
                    await VivoxService.Instance.InitializeAsync();
                    vivoxReady = true;
                }
                if (!VivoxService.Instance.IsLoggedIn)
                    await VivoxService.Instance.LoginAsync(new LoginOptions());
                await VivoxService.Instance.JoinGroupChannelAsync("wz" + code, ChatCapability.AudioOnly);
                room = code;
                micMuted = false;
                VivoxService.Instance.UnmuteInputDevice();
                RefreshLabel();
            }
            catch (Exception e)
            {
                Debug.LogError("[Voice] " + e);
                failed = true;
                retryAt = Time.unscaledTime + 10f;
                string m = e.Message ?? "";
                if (m.Length > 60) m = m.Substring(0, 60);
                SetState("صوت: فشل - " + m);
            }
            busy = false;
        }

        async void LeaveVoice()
        {
            busy = true;
            string old = room; room = "";
            try { await VivoxService.Instance.LeaveChannelAsync("wz" + old); }
            catch (Exception e) { Debug.LogWarning("[Voice] leave: " + e.Message); }
            SetState("");
            busy = false;
        }

        void ToggleMic()
        {
            if (failed) { retryAt = 0f; return; }
            if (string.IsNullOrEmpty(room)) return;
            try
            {
                micMuted = !micMuted;
                if (micMuted) VivoxService.Instance.MuteInputDevice();
                else VivoxService.Instance.UnmuteInputDevice();
            }
            catch (Exception e) { Debug.LogError("[Voice] " + e); }
            RefreshLabel();
        }

        // ---------------- الواجهة ----------------
        void SetState(string s)
        {
            stateText = s;
            if (btnText != null) btnText.text = ArabicText.Fix(s);
            if (btnImg != null) btnImg.color = failed ? new Color(.6f, .2f, .2f, .95f) : new Color(.3f, .3f, .35f, .95f);
        }

        void RefreshLabel()
        {
            SetState(micMuted ? "المايك: مغلق" : "المايك: مفتوح");
            if (btnImg != null) btnImg.color = micMuted ? new Color(.55f, .15f, .15f, .95f) : new Color(.12f, .5f, .2f, .95f);
        }

        void BuildUi()
        {
            font = Resources.Load<Font>("Fonts/ArabicFont");
            if (font == null) font = Font.CreateDynamicFontFromOSFont(new[] { "Noto Sans Arabic", "Noto Naskh Arabic", "Droid Arabic Naskh", "Arial", "Roboto" }, 40);
            var cgo = new GameObject("VoiceCanvas"); cgo.transform.SetParent(transform);
            var cv = cgo.AddComponent<Canvas>(); cv.renderMode = RenderMode.ScreenSpaceOverlay; cv.sortingOrder = 401;
            var sc = cgo.AddComponent<CanvasScaler>();
            sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080); sc.matchWidthOrHeight = .5f;
            cgo.AddComponent<GraphicRaycaster>();

            btnGo = new GameObject("MicBtn"); btnGo.transform.SetParent(cgo.transform, false);
            var rt = btnGo.AddComponent<RectTransform>();
            rt.anchorMin = rt.anchorMax = new Vector2(0, 1); rt.pivot = new Vector2(0, 1);
            rt.anchoredPosition = new Vector2(540, -40); rt.sizeDelta = new Vector2(300, 70);
            btnImg = btnGo.AddComponent<Image>(); btnImg.color = new Color(.3f, .3f, .35f, .95f);
            var b = btnGo.AddComponent<Button>(); b.targetGraphic = btnImg;
            b.onClick.AddListener(ToggleMic);
            var t = new GameObject("L"); t.transform.SetParent(btnGo.transform, false);
            var trt = t.AddComponent<RectTransform>(); trt.anchorMin = Vector2.zero; trt.anchorMax = Vector2.one; trt.offsetMin = trt.offsetMax = Vector2.zero;
            btnText = t.AddComponent<Text>();
            btnText.font = font; btnText.fontSize = 28; btnText.color = Color.white; btnText.alignment = TextAnchor.MiddleCenter; btnText.raycastTarget = false;
            btnText.text = ArabicText.Fix(stateText);
            btnGo.SetActive(false);
        }
    }
}
