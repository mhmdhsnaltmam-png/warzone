using System.Collections;
using UnityEngine;

namespace WarZone
{
    /// هدف تدريب: يومض عند الإصابة، يسقط عند الموت ثم يعود بعد أربع ثوانٍ.
    [RequireComponent(typeof(Health))]
    public class Target : MonoBehaviour
    {
        Health health;
        Renderer[] renderers;
        Color[] originalColors;
        Quaternion originalRotation;
        Coroutine flashRoutine;
        Coroutine deathRoutine;

        void Start()
        {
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
            float elapsed = 0f;
            while (elapsed < .4f)
            {
                elapsed += Time.deltaTime;
                transform.rotation = originalRotation * Quaternion.Euler(-90f * Mathf.Clamp01(elapsed / .4f), 0, 0);
                yield return null;
            }

            yield return new WaitForSeconds(4f);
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
