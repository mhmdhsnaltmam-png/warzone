using System.Collections;
using UnityEngine;

namespace WarZone
{
    /// هدف تدريب: يومض عند الإصابة، يسقط عند الموت ثم يعود بعد أربع ثوانٍ.
    [RequireComponent(typeof(Health))]
    public class Target : MonoBehaviour
    {
        internal static readonly System.Collections.Generic.List<Target> Active =
            new System.Collections.Generic.List<Target>(8);
        bool receiving;
        internal float DownUntil { get; private set; }

        internal static Target At(Vector3 pos)
        {
            foreach (var target in Active)
                if (target != null && (target.transform.position - pos).sqrMagnitude < .01f) return target;
            return null;
        }

        internal void DropFromRoom(float remaining)
        {
            if (health == null || health.IsDead || !(remaining > 0f && remaining <= 4.4f)) return;
            receiving = true;
            DownUntil = Time.unscaledTime + remaining;
            try { health.Damage(health.health + health.armor); }
            finally { receiving = false; }
        }

        Health health;
        Renderer[] renderers;
        Color[] originalColors;
        Quaternion originalRotation;
        Coroutine flashRoutine;
        Coroutine deathRoutine;

        void Start()
        {
            Active.Add(this);
            health = GetComponent<Health>();
            renderers = GetComponentsInChildren<Renderer>();
            originalColors = new Color[renderers.Length];
            for (int i = 0; i < renderers.Length; i++)
                originalColors[i] = renderers[i].sharedMaterial != null ? renderers[i].sharedMaterial.color : Color.white;
            originalRotation = transform.rotation;
            health.Changed += OnChanged;
            health.Died += OnDied;
        }

        void OnDestroy()
        {
            Active.Remove(this);
            if (health == null) return;
            health.Changed -= OnChanged;
            health.Died -= OnDied;
        }

        void OnChanged(Health _)
        {
            if (health.IsDead) return;
            if (flashRoutine != null) StopCoroutine(flashRoutine);
            flashRoutine = StartCoroutine(Flash());
        }

        void OnDied(Health _, GameObject __)
        {
            if (!receiving)
            {
                DownUntil = Time.unscaledTime + 4.4f;
                Net.NetWorldSync.TargetDown(transform.position);
            }
            if (deathRoutine != null) StopCoroutine(deathRoutine);
            deathRoutine = StartCoroutine(DieRoutine());
        }

        IEnumerator Flash()
        {
            SetColor(Color.red);
            yield return new WaitForSeconds(.08f);
            RestoreColors();
            flashRoutine = null;
        }

        IEnumerator DieRoutine()
        {
            float elapsed = Mathf.Max(0f, 4.4f - (DownUntil - Time.unscaledTime));
            if (elapsed >= .4f) transform.rotation = originalRotation * Quaternion.Euler(-90f, 0f, 0f);
            while (elapsed < .4f)
            {
                elapsed += Net.NetLobby.InRoom ? Time.unscaledDeltaTime : Time.deltaTime;
                transform.rotation = originalRotation * Quaternion.Euler(-90f * Mathf.Clamp01(elapsed / .4f), 0, 0);
                yield return null;
            }

            if (Net.NetLobby.InRoom) { while (Time.unscaledTime < DownUntil) yield return null; }
            else yield return new WaitForSeconds(4f);
            DownUntil = 0f;
            transform.rotation = originalRotation;
            RestoreColors();
            health.Init(health.maxHealth, health.maxArmor);
            deathRoutine = null;
        }

        void SetColor(Color color)
        {
            foreach (var renderer in renderers)
                if (renderer != null) renderer.material.color = color;
        }

        void RestoreColors()
        {
            if (renderers == null || originalColors == null) return;
            for (int i = 0; i < renderers.Length; i++)
                if (renderers[i] != null) renderers[i].material.color = originalColors[i];
        }
    }
}
