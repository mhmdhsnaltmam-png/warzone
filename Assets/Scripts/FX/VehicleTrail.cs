using UnityEngine;

namespace WarZone
{
    // The same transform is driven by the local driver or by received vehicle poses.
    internal sealed class VehicleTrail : MonoBehaviour
    {
        bool water;
        Vector3 previous;
        float nextSpray,nextRoll,pace;
        AudioSource motor;

        internal void Init(bool boat)
        {
            water=boat;
            motor=gameObject.AddComponent<AudioSource>();
            motor.playOnAwake=false;
            motor.loop=true;
            motor.spatialBlend=1;
            motor.minDistance=4;
            motor.maxDistance=94;
            motor.rolloffMode=AudioRolloffMode.Linear;
            motor.dopplerLevel=.25f;
            motor.volume=0;
            motor.clip=Resources.Load<AudioClip>(water ? "Audio/Details/marine" : "Audio/Details/diesel");
        }

        void OnEnable() { previous=transform.position; }
        void OnDisable()
        {
            pace=0;
            if (motor) { motor.Stop(); motor.volume=0; }
        }

        void LateUpdate()
        {
            Vector3 at=transform.position;
            Vector3 delta=at-previous;
            previous=at;
            float dt=Time.deltaTime;
            if (!motor || dt<=0) return;
            delta.y=0;
            float speed=delta.magnitude/dt;
            if (speed>32 || Fx.DistanceSquared(at)>94*94)
            {
                if (motor.isPlaying) motor.Stop();
                pace=0;
                return;
            }
            if (speed<.1f && pace==0 && !motor.isPlaying) return;
            pace=Mathf.MoveTowards(pace,Mathf.Clamp01(speed/(water ? 12f : 16f)),dt*3);
            if (pace<.01f) { motor.Stop(); return; }
            if (!motor.isPlaying && motor.clip && Application.isFocused) motor.Play();
            motor.pitch=.7f+.83f*pace;
            motor.volume=Mathf.Min(.58f,pace*1.3f);
            if (speed<3 || Time.time<nextSpray || Fx.DistanceSquared(at)>38*38) return;
            nextSpray=Time.time+(AdaptiveGraphics.ActiveQuality>=2 ? .12f : .24f);
            var back=at-delta.normalized*1.7f;
            bool road=!water && ForestField.HardSurface(at.x,at.z);
            if (!road)
            {
                Vector3 side=Vector3.Cross(Vector3.up,delta.normalized)*.73f;
                GroundContactFx.Spray(back+side,water,.8f+pace);
                if (AdaptiveGraphics.ActiveQuality>=2) GroundContactFx.Spray(back-side,water,.8f+pace);
            }
            if ((water || road && speed>11f) && Time.time>=nextRoll)
            {
                nextRoll=Time.time+.35f;
                Sfx.Play(water ? "water" : "tyre",back,.18f*pace,.77f+pace*.3f,1f);
            }
        }
    }
}
