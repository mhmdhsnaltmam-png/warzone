using UnityEngine;

namespace WarZone
{
    /// نظام قيادة المسيّرات الصغيرة يدوياً، مستقل عن UavFlight.
    public class MiniDroneSystem : MonoBehaviour
    {
        public int Charges { get; private set; } = 10;
        public int MaxCharges { get; private set; } = 10;

        PlayerController player;
        CameraRig cameraRig;
        WeaponSystem weapons;
        Health playerHealth;
        GameObject weaponHolder;
        MiniDroneProjectile activeDrone;
        GameUI gameUI;

        string status = "";
        float statusUntil;
        GUIStyle statusStyle;
        int statusStyleFontSize;

        void Awake()
        {
            player = GetComponent<PlayerController>();
            playerHealth = GetComponent<Health>();
        }

        void Start()
        {
            FindReferences();
        }

        void FindReferences()
        {
            if (player == null)
                player = GetComponent<PlayerController>();

            if (cameraRig == null)
                cameraRig = CameraRig.I;

            if (weapons == null && player != null)
                weapons = player.GetComponent<WeaponSystem>();

            if (playerHealth == null && player != null)
                playerHealth = player.GetComponent<Health>();

            if (weaponHolder == null)
                weaponHolder = GameObject.Find("WeaponHolder");

            if (gameUI == null)
                gameUI = Object.FindFirstObjectByType<GameUI>();
        }

        public bool TryLaunch()
        {
            FindReferences();

            if (activeDrone != null)
            {
                ShowStatus("أنت تقود المسيّرة بالفعل");
                return false;
            }

            if (Charges <= 0)
            {
                ShowStatus("انتهت المسيّرات");
                return false;
            }

            if (player == null || cameraRig == null ||
                cameraRig.cam == null || player.joystick == null)
            {
                ShowStatus("تعذر تشغيل المسيّرة");
                return false;
            }

            if (!player.isActiveAndEnabled || player.Dropping || !player.GroundedNow ||
                (playerHealth && playerHealth.IsDead)) return false;
            Vector3 forward = cameraRig.cam.transform.forward;
            Vector3 start =
                player.transform.position +
                Vector3.up * 1.8f +
                forward * 1.5f;

            float initialYaw = player.transform.eulerAngles.y;

            activeDrone = MiniDroneProjectile.Create(
                start,
                initialYaw,
                player,
                cameraRig,
                player.joystick,
                playerHealth,
                this
            );

            if (activeDrone == null)
            {
                ShowStatus("فشل إنشاء المسيّرة");
                return false;
            }

            Charges--;
            player.BeginRemote(activeDrone.transform);

            if (weapons != null)
            {
                weapons.PressFire(false);
                weapons.enabled = false;
            }

            if (weaponHolder != null)
                weaponHolder.SetActive(false);

            if (gameUI != null)
                gameUI.SetFlight(true);

            if (cameraRig.body != null)
                cameraRig.body.SetVisible(true);

            cameraRig.enabled = false;

            ShowStatus("أنت الآن تتحكم بالمسيّرة");
            return true;
        }

        internal void StopControl()
        {
            if (activeDrone) activeDrone.ExitFlight();
        }

        public void OnDroneExit(MiniDroneProjectile drone)
        {
            if (activeDrone != drone) return;
            activeDrone = null;
            bool alive = !playerHealth || !playerHealth.IsDead;
            if (player) player.EndRemote(alive);
            if (weapons) weapons.enabled = alive;

            if (weaponHolder != null)
                weaponHolder.SetActive(true);

            if (gameUI != null)
                gameUI.SetFlight(false);

            if (cameraRig != null)
            {
                cameraRig.enabled = true;


                if (cameraRig.body != null)
                    cameraRig.body.SetVisible(!cameraRig.firstPerson);
            }

            ShowStatus("عدت إلى الجندي");
        }

        public void ResetCharges()
        {
            Charges = MaxCharges;
            ShowStatus("تم تجهيز 10 مسيّرات");
        }

        void ShowStatus(string message)
        {
            status = message;
            statusUntil = Time.unscaledTime + 2.5f;
        }

        void OnGUI()
        {
            if (GameUI.SettingsOpen) return;
            if (Time.unscaledTime > statusUntil || string.IsNullOrEmpty(status))
                return;

            int size = Mathf.Clamp(Screen.height / 38, 18, 30);

            // لا تنشئ GUIStyle جديداً في كل OnGUI؛ إعادة الاستخدام تمنع
            // ضغطاً غير ضروري على GC أثناء قيادة المسيّرة على الهاتف.
            if (statusStyle == null || statusStyleFontSize != size)
            {
                statusStyle = new GUIStyle(GUI.skin.label);
                statusStyle.fontSize = size;
                statusStyle.alignment = TextAnchor.MiddleCenter;
                statusStyle.fontStyle = FontStyle.Bold;
                statusStyle.normal.textColor = Color.white;
                statusStyleFontSize = size;
            }

            GUI.Label(
                new Rect(Screen.width * .2f, Screen.height * .12f,
                Screen.width * .6f, 55f),
                ArabicText.Fix(status),
                statusStyle
            );
        }
    }
}
