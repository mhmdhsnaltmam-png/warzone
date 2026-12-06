using System.Collections.Generic;
using UnityEngine;

namespace WarZone
{
    public class MiniDroneProjectile : MonoBehaviour
    {
        EnemyAI target;
        Vector3 destination;
        GameObject source;
        Health sourceHealth;
        float life = 5.5f;
        float speed = 23f;
        bool detonated;

        Transform[] rotors = new Transform[4];
        AudioSource motorAudio;

        public static void Create(
            Vector3 position,
            EnemyAI target,
            Vector3 destination,
            GameObject source,
            Health sourceHealth)
        {
            var root = new GameObject("MiniDrone_Quadcopter");
            root.transform.position = position;

            var dark = Gfx.Mat(new Color(.10f, .14f, .12f), .55f, .7f);
            var metal = Gfx.Mat(new Color(.32f, .36f, .34f), .6f, .75f);
            var red = Gfx.Mat(new Color(1f, .16f, .06f), .25f, .3f);
            var black = Gfx.Mat(new Color(.035f, .04f, .04f), .25f, .2f);

            // جسم الطائرة
            var body = Gfx.Prim(
                PrimitiveType.Cube, root.transform,
                Vector3.zero, new Vector3(.38f, .13f, .48f),
                new Color(.12f, .17f, .14f), false, .5f, .65f);

            // مقدمة مضيئة
            Gfx.Prim(
                PrimitiveType.Sphere, root.transform,
                new Vector3(0, 0, .27f),
                new Vector3(.12f, .10f, .12f),
                new Color(1f, .18f, .05f), false);

            // أربعة أذرع ومحركات ومراوح
            float[] sides = { -1f, 1f };

            var drone = root.AddComponent<MiniDroneProjectile>();

            int index = 0;
            foreach (float x in sides)
            {
                foreach (float z in sides)
                {
                    Vector3 motorPos = new Vector3(x * .43f, 0, z * .38f);

                    Vector3 armMid = motorPos * .5f;
                    var arm = Gfx.Prim(
                        PrimitiveType.Cube, root.transform,
                        armMid, new Vector3(.075f, .065f, .075f),
                        new Color(.18f, .21f, .19f), false);

                    arm.transform.localRotation =
                        Quaternion.LookRotation(new Vector3(x, 0, z));

                    Gfx.Prim(
                        PrimitiveType.Cylinder, root.transform,
                        motorPos, new Vector3(.13f, .055f, .13f),
                        new Color(.3f, .33f, .3f), false, .5f, .7f);

                    var rotor = new GameObject("Spinning_Propeller");
                    rotor.transform.SetParent(root.transform, false);
                    rotor.transform.localPosition = motorPos + Vector3.up * .065f;

                    Gfx.Prim(
                        PrimitiveType.Cube, rotor.transform,
                        Vector3.zero, new Vector3(.68f, .018f, .055f),
                        new Color(.07f, .08f, .07f), false);

                    Gfx.Prim(
                        PrimitiveType.Cube, rotor.transform,
                        Vector3.zero, new Vector3(.055f, .018f, .68f),
                        new Color(.07f, .08f, .07f), false);

                    drone.rotors[index++] = rotor.transform;
                }
            }

            // ضوء خلفي
            Gfx.Prim(
                PrimitiveType.Sphere, root.transform,
                new Vector3(0, -.02f, -.27f),
                Vector3.one * .09f,
                new Color(.1f, .4f, 1f), false);

            // أثر الطيران
            var trail = root.AddComponent<TrailRenderer>();
            trail.time = .25f;
            trail.startWidth = .08f;
            trail.endWidth = .005f;
            trail.material = Gfx.Mat(new Color(1f, .55f, .18f), .1f);
            trail.startColor = new Color(1f, .65f, .3f, .65f);
            trail.endColor = new Color(1f, .3f, .08f, 0f);

            drone.target = target;
            drone.destination = destination;
            drone.source = source;
            drone.sourceHealth = sourceHealth;

            // صوت المراوح المستمر
            drone.motorAudio = root.AddComponent<AudioSource>();
            drone.motorAudio.clip = Sfx.Get("drone_motor");
            drone.motorAudio.loop = true;
            drone.motorAudio.volume = .55f;
            drone.motorAudio.pitch = 1f;
            drone.motorAudio.spatialBlend = .9f;
            drone.motorAudio.minDistance = 3f;
            drone.motorAudio.maxDistance = 110f;
            drone.motorAudio.Play();
        }

        void Update()
        {
            if (detonated) return;

            // دوران المراوح الأربع
            foreach (var rotor in rotors)
            {
                if (rotor != null)
                    rotor.Rotate(Vector3.up, 1800f * Time.deltaTime, Space.Self);
            }

            life -= Time.deltaTime;

            Vector3 aim =
                target != null && !target.IsDead
                ? target.transform.position + Vector3.up * .9f
                : destination;

            Vector3 delta = aim - transform.position;

            if (delta.sqrMagnitude < 2.2f || life <= 0f)
            {
                Detonate(transform.position);
                return;
            }

            Vector3 direction = delta.normalized;
            float step = speed * Time.deltaTime;

            if (Physics.Raycast(
                transform.position, direction,
                out var hit, step + .25f,
                ~(1 << 2), QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.GetComponentInParent<PlayerController>() == null)
                {
                    Detonate(hit.point);
                    return;
                }
            }

            transform.rotation = Quaternion.Slerp(
                transform.rotation,
                Quaternion.LookRotation(direction),
                1f - Mathf.Exp(-8f * Time.deltaTime));

            transform.position += direction * step;
        }

        void Detonate(Vector3 point)
        {
            if (detonated) return;
            detonated = true;

            if (motorAudio != null)
            {
                motorAudio.Stop();
                motorAudio.enabled = false;
            }

            const float radius = 5.5f;
            const float damage = 115f;

            Fx.Explosion(point, radius);
            Sfx.Play("explosion", point, .85f, 1.25f, .9f);

            var damaged = new HashSet<Health>();

            foreach (var col in Physics.OverlapSphere(point, radius))
            {
                var hp = col.GetComponentInParent<Health>();

                if (hp == null || hp == sourceHealth || !damaged.Add(hp))
                    continue;

                float distance =
                    Vector3.Distance(point, col.ClosestPoint(point));

                float amount =
                    damage * (1f - Mathf.Clamp01(distance / radius));

                if (amount > 0f)
                    hp.Damage(amount, source);
            }

            Destroy(gameObject);
        }
    }
}
