using System.Collections.Generic;
using UnityEngine;

namespace WarZone
{
    /// جسم المسيّرة داخل اللعبة. يلاحق الهدف المحدد أو يتجه إلى نقطة أمامية عند غياب هدف.
    public class MiniDroneProjectile : MonoBehaviour
    {
        EnemyAI target;
        Vector3 destination;
        GameObject source;
        Health sourceHealth;
        float life = 5.5f;
        float speed = 23f;
        bool detonated;

        public static void Create(Vector3 position, EnemyAI target, Vector3 destination, GameObject source, Health sourceHealth)
        {
            var root = new GameObject("MiniDrone_Interceptor");
            root.transform.position = position;
            root.transform.localScale = Vector3.one * .55f;

            var body = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            body.name = "DroneBody";
            body.transform.SetParent(root.transform, false);
            body.transform.localScale = new Vector3(.42f, .16f, .58f);
            var bodyCollider = body.GetComponent<Collider>();
            if (bodyCollider != null) Object.Destroy(bodyCollider);
            var bodyRenderer = body.GetComponent<Renderer>();
            if (bodyRenderer != null) bodyRenderer.sharedMaterial = Gfx.Mat(new Color(.16f, .2f, .17f), .35f, .65f);

            var nose = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            nose.name = "DroneLight";
            nose.transform.SetParent(root.transform, false);
            nose.transform.localPosition = new Vector3(0f, 0f, .28f);
            nose.transform.localScale = new Vector3(.12f, .12f, .12f);
            var noseCol = nose.GetComponent<Collider>();
            if (noseCol != null) Object.Destroy(noseCol);
            var noseRenderer = nose.GetComponent<Renderer>();
            if (noseRenderer != null) noseRenderer.sharedMaterial = Gfx.Mat(new Color(1f, .22f, .08f), .15f, .8f);

            var trail = root.AddComponent<TrailRenderer>();
            trail.time = .28f;
            trail.startWidth = .18f;
            trail.endWidth = .015f;
            trail.material = Gfx.Mat(new Color(1f, .48f, .16f), .1f);
            trail.startColor = new Color(1f, .72f, .35f, .8f);
            trail.endColor = new Color(1f, .25f, .08f, 0f);

            var projectile = root.AddComponent<MiniDroneProjectile>();
            projectile.target = target;
            projectile.destination = destination;
            projectile.source = source;
            projectile.sourceHealth = sourceHealth;
        }

        void Update()
        {
            if (detonated) return;
            life -= Time.deltaTime;
            Vector3 aim = target != null && !target.IsDead ? target.transform.position + Vector3.up * .9f : destination;
            Vector3 delta = aim - transform.position;
            if (delta.sqrMagnitude < 2.2f || life <= 0f)
            {
                Detonate(transform.position);
                return;
            }

            Vector3 direction = delta.normalized;
            float step = speed * Time.deltaTime;
            if (Physics.Raycast(transform.position, direction, out var hit, step + .25f, ~(1 << 2), QueryTriggerInteraction.Ignore)
                && hit.collider.GetComponentInParent<PlayerController>() == null)
            {
                Detonate(hit.point);
                return;
            }
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(direction), 1f - Mathf.Exp(-8f * Time.deltaTime));
            transform.position += direction * step;
        }

        void Detonate(Vector3 point)
        {
            if (detonated) return;
            detonated = true;
            const float radius = 5.5f;
            const float damage = 115f;
            Fx.Explosion(point, radius);
            Sfx.Play("explosion", point, .85f, 1.25f, .9f);
            var damaged = new HashSet<Health>();
            foreach (var col in Physics.OverlapSphere(point, radius))
            {
                var hp = col.GetComponentInParent<Health>();
                if (hp == null || hp == sourceHealth || !damaged.Add(hp)) continue;
                float distance = Vector3.Distance(point, col.ClosestPoint(point));
                float amount = damage * (1f - Mathf.Clamp01(distance / radius));
                if (amount > 0f) hp.Damage(amount, source);
            }
            Destroy(gameObject);
        }
    }
}
