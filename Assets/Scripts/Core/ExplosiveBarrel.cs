using System.Collections.Generic;
using UnityEngine;

namespace WarZone
{
    /// ينفجر عند نفاد صحته ويؤثر في الأهداف واللاعب والبراميل القريبة.
    [RequireComponent(typeof(Health))]
    public class ExplosiveBarrel : MonoBehaviour
    {
        public float radius = 7f;
        public float maxDamage = 160f;

        Health health;

        void OnEnable()
        {
            health = GetComponent<Health>();
            if (health != null) health.Died += Explode;
        }

        void OnDisable()
        {
            if (health != null) health.Died -= Explode;
        }

        void Explode(Health self, GameObject source)
        {
            Vector3 position = transform.position + Vector3.up * .5f;
            Fx.Explosion(position, radius);
            Sfx.Play("explosion", position, 1f, Random.Range(.9f, 1.05f), .9f);

            var seen = new HashSet<Health>();
            foreach (var collider in Physics.OverlapSphere(position, radius))
            {
                Health target = collider.GetComponentInParent<Health>();
                if (target == null || target == self || !seen.Add(target)) continue;

                float distance = Vector3.Distance(position, collider.bounds.ClosestPoint(position));
                float damage = maxDamage * (1f - Mathf.Clamp01(distance / radius));
                target.Damage(damage, source);
            }

            if (CameraRig.I != null)
            {
                float intensity = Mathf.Clamp01(1f - Vector3.Distance(position, CameraRig.I.transform.position) / 40f) * 1.5f;
                CameraRig.Shake(intensity);
            }

            Net.NetWorldSync.BarrelBlown(transform.position);
            Destroy(gameObject);
        }
    }
}
