using UnityEngine;
using UnityEngine.Rendering;

namespace WarZone
{
    // Bound once to the equipped body, whether local or replicated. Only the material instances
    // created by Phase1CharacterFactory are touched. The first-person arm meshes are excluded.
    [DefaultExecutionOrder(145)]
    internal sealed class OutfitFlow : MonoBehaviour
    {
        static readonly int Flow = Shader.PropertyToID("_WZFlow");
        static readonly int Tip = Shader.PropertyToID("_WZTip");
        static readonly int Trim = Shader.PropertyToID("_WZTrim");
        Transform actor, chest;
        Quaternion chestToActor;
        SkinnedMeshRenderer skin;
        Material[] materials;
        TrailRenderer trail;
        Vector3 previous, heading, inertia, tip, speed, tipSpeed, filteredVelocity;
        float filteredTurn;
        bool warm, valid, flowing;
        float nextSpark;
        int side = 1;

        internal static void Bind(string key, Transform frame, Animator animator, SkinnedMeshRenderer[] skins)
        {
            if (key != "Hero6" && key != "Hero9" && key != "Hero10" && key != "Hero14") return;
            if (!animator || !animator.isHuman || !frame || skins == null) return;
            var anchor = animator.GetBoneTransform(HumanBodyBones.Chest);
            if (!anchor) return;
            foreach (var body in skins)
            {
                if (!body || !body.sharedMesh || body.name.StartsWith("FirstPersonArmsMesh_") ||
                    !body.sharedMesh.HasVertexAttribute(VertexAttribute.TexCoord3)) continue;
                var flow = body.gameObject.AddComponent<OutfitFlow>();
                flow.actor = frame;
                flow.chest = anchor;
                // Capture the fitted skeleton's basis once. Imported chests may use
                // different bone axes. Preserve a metric offset when the actor bends.
                flow.chestToActor = Quaternion.Inverse(anchor.rotation) * frame.rotation;
                flow.skin = body;
                // Expand only after the factory measured the original outfit and fitted its scale.
                var bounds = body.localBounds;
                float unit = Mathf.Max(.001f,Mathf.Abs(body.transform.lossyScale.y));
                bounds.Expand(.30f/unit);
                body.localBounds = bounds;
                flow.materials = body.sharedMaterials;
                flow.warm = key == "Hero14";
                var tint = flow.warm ? new Vector4(1,.20f,.035f,3f) : key == "Hero10" ?
                    Vector4.zero : new Vector4(.075f,.36f,.64f,.75f);
                for (int i=0; i<flow.materials.Length; i++)
                {
                    var mat = flow.materials[i];
                    if (mat && mat.HasProperty(Flow)) mat.SetVector(Trim,tint);
                    else flow.materials[i] = null;
                }
                if (tint.w > 0 && Fx.Mat) flow.CreateTrail();
                return;
            }
        }

        void CreateTrail()
        {
            var go = new GameObject("Mantle wake");
            go.transform.SetParent(transform,false);
            trail = go.AddComponent<TrailRenderer>();
            trail.sharedMaterial = Fx.Mat;
            trail.time = .24f;
            trail.minVertexDistance = .075f;
            trail.startWidth = .085f;
            trail.endWidth = 0;
            trail.startColor = warm ? new Color(1,.48f,.12f,.66f) : new Color(.48f,.9f,1,.5f);
            trail.endColor = new Color(.64f,.18f,.05f,0);
            trail.emitting = false;
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.receiveShadows = false;
        }

        // Closed form of the critically damped spring for a fixed target during this step.
        internal static void Follow(ref Vector3 offset, ref Vector3 rate, Vector3 goal, float frequency, float dt)
        {
            Vector3 error = offset - goal;
            Vector3 tangent = rate + error*frequency;
            float decay = Mathf.Exp(-frequency * dt);
            offset = goal + (error + tangent*dt) * decay;
            rate = (rate - tangent*(frequency*dt))*decay;
        }

        static Vector3 Outside(Vector3 value, Vector3 forward, float radius)
        {
            value -= forward * Mathf.Max(0f,Vector3.Dot(value,forward));
            return Vector3.ClampMagnitude(value,radius);
        }

        void Write(Vector4 motion)
        {
            for (int i = 0; i < materials.Length; i++)
            {
                var mat = materials[i];
                if (!mat) continue;
                mat.SetVector(Flow,motion);
                mat.SetVector(Tip,new Vector4(tip.x,tip.y,tip.z,0f));
            }
        }

        void OnDisable() => ClearFlow();

        void ClearFlow()
        {
            valid = false;
            tip = inertia = speed = tipSpeed = filteredVelocity = Vector3.zero;
            filteredTurn = 0f;
            if (trail) { trail.emitting = false; trail.Clear(); }
            if (flowing) Write(Vector4.zero);
            flowing = false;
        }

        void LateUpdate()
        {
            if (!actor || !skin || !chest)
            {
                if (flowing) ClearFlow();
                return;
            }
            if (Time.deltaTime <= 0) return;
            float d2 = Fx.DistanceSquared(actor.position);
            int tier = AdaptiveGraphics.ActiveQuality;
            if (!skin.enabled || !skin.isVisible || skin.shadowCastingMode == ShadowCastingMode.ShadowsOnly || tier < 1 || d2 > 1600f)
            {
                if (flowing) ClearFlow();
                return;
            }

            float dt = Time.deltaTime;
            Vector3 delta = actor.position-previous;
            previous = actor.position;
            if (!valid || delta.sqrMagnitude > 9f || dt > .2f)
            {
                tip = inertia = delta = speed = tipSpeed = filteredVelocity = Vector3.zero;
                filteredTurn = 0f;
                heading = actor.forward;
                if (trail) trail.Clear();
            }
            valid = flowing = true;
            float response = 1f-Mathf.Exp(-18f*dt);
            filteredVelocity = Vector3.Lerp(filteredVelocity,Vector3.ClampMagnitude(delta/dt,16f),response);
            Vector3 velocity = filteredVelocity;
            Vector3 facing = actor.forward;
            float angular = Mathf.Clamp(Vector3.SignedAngle(heading,facing,actor.up)/dt,-260f,260f);
            heading = facing;
            filteredTurn = Mathf.Lerp(filteredTurn,angular,response);
            // Rear hem lags the torso turn. Keep separation even on a backward step.
            float lift = Mathf.Clamp01(-velocity.y*.12f);
            Vector3 drag = -velocity*.005f + actor.right*(filteredTurn*.00014f)
                - facing*(.008f + .022f*lift);
            drag.y = Mathf.Clamp(drag.y,-.016f,.056f);
            drag = Outside(drag,facing,.083f);
            Follow(ref inertia,ref speed,drag,20f,dt);
            inertia = Outside(inertia,facing,.085f);
            Follow(ref tip,ref tipSpeed,inertia*1.18f,14f,dt);
            tip = Outside(tip,facing,.097f);
            float intensity = (tier >= 2 ? 1f : .52f)*(1f-Mathf.InverseLerp(400,1600,d2));
            Write(new Vector4(inertia.x,inertia.y,inertia.z,intensity));
            if (!trail) return;
            Quaternion back = chest.rotation * chestToActor;
            Vector3 anchor = chest.position - back*Vector3.forward*.235f + inertia*.28f;
            // Move the trail origin first, then enable emission. No bridge across a teleport.
            Vector3 axis = back*Vector3.right;
            trail.transform.position = anchor + axis*.18f + tip*.36f;
            if (trail.shadowCastingMode != ShadowCastingMode.Off) trail.shadowCastingMode = ShadowCastingMode.Off;
            bool close = tier >= 2 && d2 < 24f*24f;
            float trigger = trail.emitting ? 14f : 21f;
            bool emit = close && velocity.sqrMagnitude > trigger;
            if (trail.emitting != emit) trail.emitting = emit;
            if (!close || Time.time < nextSpark) return;
            nextSpark = Time.time + (trail.emitting ? .19f : .48f);
            side = -side;
            Fx.Mantle(anchor + axis*(side*.165f) + tip*.36f,warm,velocity);
        }
    }
}
