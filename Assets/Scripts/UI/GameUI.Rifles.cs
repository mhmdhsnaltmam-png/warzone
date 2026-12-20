using System;
using System.Security.Cryptography;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.UI;

namespace WarZone
{
    public partial class GameUI
    {
        GameObject riflePanel, rifleLogin, rifleChoice;
        InputField rifleCode;
        Text rifleTitle;
        int rifleAttempt, rifleFailures;
        float rifleRetryAt;
        bool rifleBusy, checkingArsenal;

        void BuildRifles(RectTransform parent)
        {
            var overlay = Stretch("PrivateRifles", parent);
            riflePanel = overlay.gameObject;
            Img(overlay, new Color(.01f,.02f,.04f,.94f), null, true);
            var panel = Rt("Rifles", overlay, MapCenter, MapCenter, new Vector2(0,65), new Vector2(840,480));
            Img(panel, new Color(.045f,.085f,.135f,1f), icePanel);
            rifleTitle = Txt(Rt("Title", panel, MapCenter, MapCenter, new Vector2(0,165),
                new Vector2(790,70)), "", 34, accent);
            var login = Stretch("Login", panel);
            rifleLogin = login.gameObject;
            var box = Rt("Code", login, MapCenter, MapCenter, new Vector2(0,55), new Vector2(580,80));
            var bg = Img(box, new Color(.01f,.025f,.05f,1f), null, true);
            rifleCode = box.gameObject.AddComponent<InputField>();
            rifleCode.targetGraphic = bg;
            rifleCode.textComponent = Txt(Stretch("Hidden", box), "", 32, Color.white);
            rifleCode.contentType = InputField.ContentType.Password;
            rifleCode.characterLimit = 64;
            rifleCode.lineType = InputField.LineType.SingleLine;
            PBtn(login, "فتح", new Vector2(0,-50), new Vector2(420,77), CheckRifles, out _);
            var choices = Stretch("Choices", panel);
            rifleChoice = choices.gameObject;
            PBtn(choices, "المموهة  •  آلي  •  4×", new Vector2(0,56), new Vector2(680,86),
                () => EquipRifle("camo4"), out _);
            PBtn(choices, "الذهبية  •  فردي  •  8×", new Vector2(0,-50), new Vector2(680,86),
                () => EquipRifle("gold8"), out _);
            PBtn(panel, "رجوع", new Vector2(0,-160), new Vector2(320,75), CloseRifles, out _);
            CloseRifles();
        }

        bool CanChooseRifle() => bag && bag.activeInHierarchy && !flight && hp && !hp.IsDead &&
            ws && ws.isActiveAndEnabled && pc && !pc.Dropping && !pc.OnTransport;

        void OpenRifles() => OpenLock(false);
        void OpenArsenal() => OpenLock(true);

        void OpenLock(bool arsenal)
        {
            checkingArsenal = arsenal;
            if (!CanChooseRifle()) return;
            riflePanel.transform.SetAsLastSibling();
            riflePanel.SetActive(true);
            bool ready = !arsenal && ws.RiflesUnlocked;
            rifleLogin.SetActive(!ready);
            rifleChoice.SetActive(ready);
            SetT(rifleTitle, arsenal ? "أدخل رمز الترسانة الجديدة" : ready ? "اختر سلاحك" : "أدخل رمز الأسلحة الخاصة");
            if (!ready) rifleCode.ActivateInputField();
        }

        void CloseRifles()
        {
            rifleAttempt++;
            if (arsenalPanel) arsenalPanel.SetActive(false);
            rifleCode.text = "";
            riflePanel.SetActive(false);
        }

        async void CheckRifles()
        {
            if (rifleBusy || !CanChooseRifle() || !rifleLogin.activeInHierarchy) return;
            if (Time.unscaledTime < rifleRetryAt) { SetT(rifleTitle, "انتظر قليلاً قبل المحاولة"); return; }
            string value = rifleCode.text;
            rifleCode.text = "";
            if (string.IsNullOrEmpty(value)) return;
            int attemptId = ++rifleAttempt;
            rifleBusy = true;
            SetT(rifleTitle, "جار التحقق");
            bool arsenal = checkingArsenal;
            bool ok;
            try { ok = await Task.Run(() => MatchesRifleCode(value, arsenal)); }
            catch (CryptographicException)
            {
                if (this && attemptId == rifleAttempt) SetT(rifleTitle, "تعذر التحقق من الرمز");
                return;
            }
            finally { value = null; rifleBusy = false; }
            if (!this || attemptId != rifleAttempt || !CanChooseRifle() || !rifleLogin.activeInHierarchy) return;
            if (!ok)
            {
                if (++rifleFailures >= 4) { rifleFailures = 0; rifleRetryAt = Time.unscaledTime + 30f; }
                SetT(rifleTitle, rifleFailures == 0 ? "أعد المحاولة بعد ثلاثين ثانية" : "الرمز غير صحيح");
                return;
            }
            rifleFailures = 0;
            if (arsenal)
            {
                ws.UnlockArsenal();
                rifleLogin.SetActive(false);
                ShowArsenal();
                return;
            }
            ws.UnlockRifles();
            OpenRifles();
        }

        static bool MatchesRifleCode(string value, bool arsenal)
        {
            byte[] salt = Convert.FromBase64String(arsenal ? "X0daQKubnYfQhloDDYIAMQ==" : "O3KP7ckbVezcG3ACQrkkZA==");
            byte[] expected = Convert.FromBase64String(arsenal ? "2hS3N/GT9akBLDVz8ob8NuPbZIq+9M+8bSWC1uW21hY=" : "B2JvnHHiNAx1QM59qeHB0Ox1Wm81+8cvmraQHjoGlPU=");
            using (var kdf = new Rfc2898DeriveBytes(value, salt, 150000, HashAlgorithmName.SHA256))
            {
                byte[] actual = kdf.GetBytes(expected.Length);
                int diff = 0;
                for (int i = 0; i < actual.Length; i++) diff |= actual[i] ^ expected[i];
                Array.Clear(actual, 0, actual.Length);
                return diff == 0;
            }
        }

        void EquipRifle(string id)
        {
            if (!CanChooseRifle() || !rifleChoice.activeInHierarchy) return;
            if (!ws.RiflesUnlocked) { OpenRifles(); return; }
            for (int i = 0; i < ws.slots.Length; i++)
            {
                if (ws.slots[i]?.s?.id != id || !ws.Available(i)) continue;
                ws.Select(i);
                CloseRifles();
                bag.SetActive(false);
                return;
            }
            SetT(rifleTitle, "تعذر تحميل السلاح");
        }
    }
}
