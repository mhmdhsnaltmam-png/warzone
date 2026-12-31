using UnityEngine;

namespace WarZone
{
    [DefaultExecutionOrder(180)]
    public sealed class HeroTrain : MonoBehaviour
    {
        public Transform upper, lower;
        public SkinnedMeshRenderer skin;
        TrainSpring baseMotion, tipMotion;
        Vector3 last, facing;
        bool ready;

        void OnDisable()
        {
            ready = false;
            baseMotion = tipMotion = default;
            if (upper && lower) upper.localRotation = lower.localRotation = Quaternion.identity;
        }

        void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0) return;
            if (!skin.isVisible || Fx.DistanceSquared(transform.position)>18*18 || AdaptiveGraphics.ActiveQuality==0)
            {
                if (ready) OnDisable();
                return;
            }
            Vector3 delta = transform.position-last;
            float drive = !ready || delta.sqrMagnitude > 1 ? 0 :
                Mathf.Clamp((delta.magnitude + .22f*(transform.forward-facing).magnitude)/dt,0,8);
            last = transform.position;
            facing = transform.forward;
            ready = true;
            baseMotion.Step(dt,drive);
            tipMotion.Step(dt,baseMotion.angle+.4f*(1+Mathf.Sin(Time.time*2)));
            upper.localRotation = Quaternion.AngleAxis(baseMotion.angle,Vector3.right);
            lower.localRotation = Quaternion.AngleAxis(tipMotion.angle,Vector3.right);
        }
    }
}
