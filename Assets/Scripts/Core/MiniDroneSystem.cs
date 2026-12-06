using System.Collections.Generic;
using UnityEngine;

namespace WarZone
{
    /// نظام 10 مسيّرات صغيرة داخل اللعبة: يحدد هدفاً أمام اللاعب، ويعرض مؤشره، ثم يطلق مسيّرة تتبعه.
    /// هذا نظام لعب خيالي مستقل عن طائرة الاستطلاع القابلة للقيادة UavFlight.
    public class MiniDroneSystem : MonoBehaviour
    {
        public int Charges { get; private set; } = 10;
        public int MaxCharges { get; private set; } = 10;

        PlayerController player;
        CameraRig cameraRig;
        Health playerHealth;
        EnemyAI selectedTarget;
        float nextTargetRefresh;
        GUIStyle markerStyle;
        string status = "";
        float statusUntil;

        void Awake()
        {
            player = GetComponent<PlayerController>();
            playerHealth = GetComponent<Health>();
        }

        void Start()
        {
            cameraRig = CameraRig.I;
            RefreshTarget();
        }

        void Update()
        {
            if (Time.time >= nextTargetRefresh)
            {
                nextTargetRefresh = Time.time + .15f;
                RefreshTarget();
            }
        }

        void RefreshTarget()
        {
            if (cameraRig == null) cameraRig = CameraRig.I;
            if (cameraRig == null || cameraRig.cam == null || player == null) return;

            Vector3 origin = cameraRig.cam.transform.position;
            Vector3 forward = cameraRig.cam.transform.forward;
            EnemyAI best = null;
            float bestScore = float.NegativeInfinity;
            foreach (var enemy in EnemyAI.All)
            {
                if (enemy == null || enemy.IsDead) continue;
                Vector3 delta = enemy.transform.position + Vector3.up * 1.1f - origin;
                float distance = delta.magnitude;
                if (distance > 115f || distance < .1f) continue;
                float alignment = Vector3.Dot(forward, delta / distance);
                if (alignment < .68f) continue;
                float score = alignment * 2f - distance / 115f;
                if (score <= bestScore) continue;
                if (Physics.Linecast(origin, enemy.transform.position + Vector3.up, out var hit, ~(1 << 2), QueryTriggerInteraction.Ignore)
                    && hit.collider.GetComponentInParent<EnemyAI>() != enemy) continue;
                best = enemy;
                bestScore = score;
            }
            selectedTarget = best;
        }

        public bool TryLaunch()
        {
            if (Charges <= 0)
            {
                ShowStatus("انتهت المسيّرات");
                return false;
            }
            if (player == null || cameraRig == null || cameraRig.cam == null)
            {
                ShowStatus("تعذر تشغيل المسيّرة");
                return false;
            }

            Vector3 forward = cameraRig.cam.transform.forward;
            Vector3 start = player.transform.position + Vector3.up * 1.45f + player.transform.right * .45f + forward * .7f;
            EnemyAI target = selectedTarget;
            Vector3 fallbackPoint = start + forward * 65f;
            if (target != null) fallbackPoint = target.transform.position + Vector3.up * 1.1f;

            MiniDroneProjectile.Create(start, target, fallbackPoint, gameObject, playerHealth);
            Charges--;
            Sfx.Play("drone_start", start, .85f, 1f, .9f);
            ShowStatus(target != null ? "تم إطلاق المسيّرة نحو الهدف" : "لا يوجد هدف واضح — المسيّرة تتجه للأمام");
            return true;
        }

        public void ResetCharges()
        {
            Charges = MaxCharges;
            ShowStatus("تم تجهيز 10 مسيّرات");
        }

        void ShowStatus(string message)
        {
            status = message;
            statusUntil = Time.unscaledTime + 2.2f;
        }

        void OnGUI()
        {
            if (player == null || cameraRig == null || cameraRig.cam == null) return;
            if (markerStyle == null)
                markerStyle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.Max(13, Screen.height / 48), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };

            float w = Screen.width, h = Screen.height;
            markerStyle.normal.textColor = new Color(1f, .28f, .16f);
            if (selectedTarget != null && !selectedTarget.IsDead)
            {
                Vector3 sp = cameraRig.cam.WorldToScreenPoint(selectedTarget.transform.position + Vector3.up * 1.5f);
                if (sp.z > 0f)
                {
                    float x = sp.x, y = h - sp.y;
                    float size = Mathf.Clamp(520f / sp.z, 24f, 62f);
                    Rect r = new Rect(x - size * .5f, y - size * .5f, size, size);
                    DrawCorner(r, size * .28f, 3f);
                    GUI.Label(new Rect(r.x - 45, r.yMax + 2, r.width + 90, 25), "هدف المسيّرة", markerStyle);
                }
            }
            if (Time.unscaledTime < statusUntil)
            {
                markerStyle.normal.textColor = Color.white;
                GUI.Label(new Rect(w * .28f, h * .17f, w * .44f, 38f), status, markerStyle);
            }
        }

        static void DrawCorner(Rect r, float len, float thickness)
        {
            Texture2D tex = Texture2D.whiteTexture;
            Color old = GUI.color;
            GUI.color = new Color(1f, .18f, .12f, .95f);
            GUI.DrawTexture(new Rect(r.x, r.y, len, thickness), tex);
            GUI.DrawTexture(new Rect(r.x, r.y, thickness, len), tex);
            GUI.DrawTexture(new Rect(r.xMax - len, r.y, len, thickness), tex);
            GUI.DrawTexture(new Rect(r.xMax - thickness, r.y, thickness, len), tex);
            GUI.DrawTexture(new Rect(r.x, r.yMax - thickness, len, thickness), tex);
            GUI.DrawTexture(new Rect(r.x, r.yMax - len, thickness, len), tex);
            GUI.DrawTexture(new Rect(r.xMax - len, r.yMax - thickness, len, thickness), tex);
            GUI.DrawTexture(new Rect(r.xMax - thickness, r.yMax - len, thickness, len), tex);
            GUI.color = old;
        }
    }

}
