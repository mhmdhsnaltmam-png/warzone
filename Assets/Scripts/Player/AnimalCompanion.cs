using UnityEngine;

namespace WarZone
{
    [DefaultExecutionOrder(700)]
    public sealed class AnimalCompanion : MonoBehaviour
    {
        PlayerController player;
        CameraRig cameraRig;
        Health health;
        Transform shoulder;
        bool remote, hidden, prone, positioned, pendingCall;
        Transform visual;
        Transform[] joints;
        SkinnedMeshRenderer skin;
        AudioSource voice;
        byte kind, sequence;
        float still, phase, elapsed, stride, perch, nextSound, nextSurface, surface;
        Vector3 previous;
        readonly Vector3[] hipRest = new Vector3[4];
        // Repeat the choice for late joiners without replaying an old call.
        float callUntil;
        internal byte State => kind == 0 ? (byte)0 :
            (byte)(kind | (Time.unscaledTime < callUntil ? sequence << 2 : 0));
        internal byte Kind => kind;

        internal void Init(PlayerController owner, CameraRig camera, Health hp)
        {
            player = owner;
            cameraRig = camera;
            health = hp;
        }

        internal void Suspend(bool value) => hidden = value;

        internal void Receive(byte state, Transform anchor, bool hide, bool lying)
        {
            remote = true;
            shoulder = anchor;
            hidden = hide;
            prone = lying;
            byte id = (byte)(state & 3);
            if (kind != id && !Select(id, false)) return;
            byte serial = (byte)(state >> 2);
            if (serial == 0 || sequence == serial) return;
            sequence = serial;
            pendingCall = !hide && kind != 0;
        }

        void CreateVisual()
        {
            visual = new GameObject("Companion").transform;
            visual.gameObject.SetActive(false);
            skin = visual.gameObject.AddComponent<SkinnedMeshRenderer>();
            joints = new Transform[15];
            for (int i = 0; i < joints.Length; i++) joints[i] = new GameObject("Joint").transform;
            voice = visual.gameObject.AddComponent<AudioSource>();
            voice.playOnAwake = false;
            voice.spatialBlend = 1f;
            voice.dopplerLevel = 0f;
            voice.rolloffMode = AudioRolloffMode.Linear;
            voice.minDistance = 2f;
            voice.maxDistance = 32f;
        }

        internal bool Select(byte id, bool announce = true)
        {
            if (kind == id) return true;
            if (id > 3) return false;
            var asset = CompanionRig.Get(id);
            if (id != 0 && asset == null) return false;
            Hide();
            kind = id;
            callUntil = 0f;
            pendingCall = false;
            if (kind == 0) return true;
            if (!visual) CreateVisual();
            asset.Bind(skin, joints);
            if (kind != 3)
                for (int i = 0; i < 4; i++) hipRest[i] = joints[3 + 3 * i].localPosition;
            skin.enabled = true;
            voice.clip = asset.call;
            voice.pitch = id == 2 ? 1.16f : 1f;
            voice.volume = id == 3 ? .42f : .74f;
            still = phase = elapsed = stride = perch = 0f;
            if (announce && asset.call) Call();
            return true;
        }

        internal bool Call()
        {
            if (remote || !voice || !voice.clip || kind == 0 || Time.unscaledTime < nextSound) return false;
            sequence = (byte)(sequence % 63 + 1);
            callUntil = Time.unscaledTime + .65f;
            pendingCall = true;
            return true;
        }

        void Hide()
        {
            if (visual && visual.gameObject.activeSelf) visual.gameObject.SetActive(false);
            positioned = false;
            pendingCall = false;
        }

        void OnDisable() => Hide();
        void OnDestroy() { if (visual) Destroy(visual.gameObject); }

        void LateUpdate()
        {
            if (kind == 0 || !visual) return;
            if (!remote)
            {
                if (!player || !health || health.IsDead || !player.isActiveAndEnabled || player.Dropping ||
                    player.OnTransport || !cameraRig || !cameraRig.isActiveAndEnabled)
                { Hide(); return; }
                shoulder = cameraRig.body ? cameraRig.body.CompanionShoulder : null;
                prone = player.stance == Stance.Prone;
            }
            if (hidden) { Hide(); return; }
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            Vector3 here = transform.position;
            float distance = (here - previous).magnitude;
            previous = here;
            bool snap = !positioned || distance > 4f;
            if (snap) still = perch = 0f;
            still = distance > .1f * dt ? 0f : still + dt;
            elapsed += dt;
            if (kind == 3) Fly(here, dt, snap);
            else if (!Follow(here, dt, snap)) { Hide(); return; }
            positioned = true;
            if (!visual.gameObject.activeSelf) visual.gameObject.SetActive(true);
            if (pendingCall)
            {
                pendingCall = false;
                if (voice.clip && Time.unscaledTime >= nextSound)
                {
                    voice.Play();
                    nextSound = Time.unscaledTime + 7f;
                }
            }
        }

        bool Follow(Vector3 here, float dt, bool snap)
        {
            Vector3 offset = -transform.right * 1.16f - transform.forward * .2f;
            if (Physics.Raycast(here + Vector3.up * .55f, offset.normalized, out var wall,
                offset.magnitude, ~(1 << 2), QueryTriggerInteraction.Ignore) && !wall.transform.IsChildOf(transform))
                offset = -transform.forward * 1.23f;
            Vector3 target = here + offset;
            Vector3 delta = target - visual.position;
            delta.y = 0f;
            // A stationary companion should not creep towards a moving target forever.
            if (delta.sqrMagnitude < .0001f && !snap) delta = Vector3.zero;
            Vector3 step = snap ? delta : Vector3.ClampMagnitude(delta * (1f - Mathf.Exp(-10f * dt)), 10f * dt);
            Vector3 next = visual.position + step;
            if (snap || Time.time >= nextSurface)
            {
                nextSurface = Time.time + .055f;
                Vector3 from = new Vector3(next.x, here.y + .9f, next.z);
                if (!Physics.Raycast(from, Vector3.down, out var hit, 4f, ~(1 << 2), QueryTriggerInteraction.Ignore)
                    || hit.normal.y < .48f) return false;
                surface = hit.point.y;
            }
            next.y = snap ? surface : Mathf.MoveTowards(next.y, surface, 6f * dt);
            float travel = snap ? 0f : step.magnitude;
            float speed = travel / dt;
            Vector3 facing = speed > .46f ? step : transform.forward;
            Quaternion turn = Quaternion.LookRotation(facing);
            visual.SetPositionAndRotation(next, snap ? turn : Quaternion.Slerp(visual.rotation, turn, 1f - Mathf.Exp(-10f * dt)));
            stride = Mathf.MoveTowards(stride, Mathf.Clamp01(speed / 2.6f), 6f * dt);
            phase = Mathf.Repeat(phase + Mathf.Min(travel * 5.7f, dt * 20f), Mathf.PI * 2f);
            Walk();
            return true;
        }

        void Walk()
        {
            joints[1].localRotation = Quaternion.Euler(2f * Mathf.Sin(elapsed * 2f) + stride * 3f * Mathf.Cos(phase * 2f),
                5f * Mathf.Sin(elapsed * 1.5f), 0f);
            joints[2].localRotation = Quaternion.Euler(0f, 18f * Mathf.Sin(elapsed * 2.5f), 0f);
            for (int i = 0; i < 4; i++)
            {
                int leg = 3 + 3 * i;
                float t = phase + (i == 1 || i == 2 ? Mathf.PI : 0f) + (i >= 2 ? .32f : 0f);
                float lift = Mathf.Max(0f, Mathf.Sin(t)) * stride;
                float bend = (i < 2 ? 36f : -42f) * lift;
                float swing = 24f * stride * Mathf.Cos(t) - .5f * bend;
                // Keep the supporting paw at its rest height, then lift on the forward swing.
                Quaternion upper = Quaternion.Euler(swing, 0f, 0f);
                Quaternion lower = Quaternion.Euler(bend, 0f, 0f);
                Vector3 thigh = joints[leg + 1].localPosition;
                Vector3 shin = joints[leg + 2].localPosition;
                float rise = (upper * (thigh + lower * shin)).y - thigh.y - shin.y;
                joints[leg].localPosition = hipRest[i] + Vector3.up * (.064f * lift - rise);
                joints[leg].localRotation = upper;
                joints[leg + 1].localRotation = lower;
                joints[leg + 2].localRotation = Quaternion.Euler(-swing - bend + 7f * lift, 0f, 0f);
            }
        }

        void Fly(Vector3 here, float dt, bool snap)
        {
            bool land = still > 2f && !prone && shoulder;
            perch = Mathf.MoveTowards(perch, land ? 1f : 0f, dt * (land ? 1.2f : 3.5f));
            float k = Mathf.SmoothStep(0f, 1f, perch);
            Vector3 air = here - transform.right * .94f + transform.forward * .22f
                + Vector3.up * (1.99f + .09f * Mathf.Sin(elapsed * 3.4f));
            Vector3 seat = shoulder ? shoulder.position - transform.right * .045f + Vector3.up * .075f : air;
            Vector3 target = Vector3.Lerp(air, seat, k) + Vector3.up * (.14f * Mathf.Sin(k * Mathf.PI));
            Vector3 pos = snap ? target : Vector3.Lerp(visual.position, target,
                Mathf.Lerp(1f - Mathf.Exp(-11f * dt), 1f, k));
            Quaternion rot = transform.rotation * Quaternion.Euler(38f * (1f - k), 0f, 0f);
            visual.SetPositionAndRotation(pos, snap ? rot : Quaternion.Slerp(visual.rotation, rot, 1f - Mathf.Exp(-12f * dt)));
            float spread = (74f + 30f * Mathf.Sin(elapsed * 19f)) * (1f - k);
            joints[3].localRotation = Quaternion.Euler(0f, 0f, -spread);
            joints[4].localRotation = Quaternion.Euler(0f, 0f, spread);
            joints[1].localRotation = Quaternion.Euler(-27f * (1f - k), 10f * Mathf.Sin(elapsed * 2f), 0f);
            bool show = remote || !cameraRig.aiming && (!cameraRig.firstPerson || k < .25f);
            if (skin.enabled != show) skin.enabled = show;
        }
    }
}
