using UnityEngine;

namespace WarZone
{
    // Presentation-only cabin for the fictional transport. The network position
    // stays at the route origin; the seats never change player collision or scale.
    internal sealed class CabinPresentation
    {
        GameObject root;
        readonly System.Collections.Generic.List<Mesh> combined=new System.Collections.Generic.List<Mesh>(4);
        Material shell, trim, fabric, floor;
        internal static Vector3 Seat(int index)=>CabinLayout.Seat(index);
        internal static float SeatYaw(int index)=>CabinLayout.Yaw(index);

        internal void Show(Transform parent, Vector3 position)
        {
            if (!root)
            {
                root = new GameObject("SharedFlightCabin_VisualOnly");
                root.transform.SetParent(parent, false);
                root.SetActive(false);
                var shader = Shader.Find("Universal Render Pipeline/Lit");
                if (!shader) shader = Shader.Find("Standard");
                shell = Make(shader, new Color(.21f,.26f,.29f), .35f);
                trim = Make(shader, new Color(.09f,.13f,.15f), .65f);
                fabric = Make(shader, new Color(.16f,.23f,.28f), .15f);
                floor = Make(shader, new Color(.11f,.15f,.17f), .2f);
                Box("Floor", new Vector3(0,-.10f,0), new Vector3(3.55f,.20f,6.5f), floor);
                Box("Roof", new Vector3(0,2.55f,0), new Vector3(3.55f,.18f,6.5f), shell);
                Box("Forward bulkhead", new Vector3(0,1.25f,3.2f), new Vector3(3.55f,2.5f,.18f), shell);
                Box("Rear bulkhead", new Vector3(0,1.25f,-3.2f), new Vector3(3.55f,2.5f,.18f), shell);
                foreach (int side in new[]{-1,1})
                {
                    float x=side*1.76f;
                    Box("Window sill", new Vector3(x,.47f,0), new Vector3(.12f,.94f,6.5f), shell);
                    Box("Overhead panels", new Vector3(x,2.19f,0), new Vector3(.12f,.63f,6.5f), shell);
                    for (int i=0;i<5;i++)
                        Box("Window pillar", new Vector3(x,1.38f,-2.95f+i*1.45f), new Vector3(.12f,1.25f,.14f), trim);
                    Box("Overhead rail", new Vector3(side*1.30f,2.36f,0), new Vector3(.13f,.12f,6.2f), trim);
                }
                for (int i=0;i<4;i++)
                {
                    Vector3 seat=Seat(i);
                    float side=Mathf.Sign(seat.x);
                    Box("Seat frame", seat+new Vector3(0,.22f,0), new Vector3(.62f,.38f,.76f), trim);
                    Box("Seat cushion", seat+new Vector3(0,.465f,0), new Vector3(.72f,.15f,.78f), fabric);
                    Box("Seat back", seat+new Vector3(.38f*side,.94f,0), new Vector3(.13f,1.02f,.78f), fabric);
                    Box("Seat headrest", seat+new Vector3(.38f*side,1.48f,0), new Vector3(.15f,.26f,.47f), fabric);
                }
                Batch(shell); Batch(trim); Batch(fabric); Batch(floor);
            }
            root.transform.SetPositionAndRotation(position,Quaternion.identity);
            if (!root.activeSelf) root.SetActive(true);
        }
        static Material Make(Shader shader, Color color, float smooth)
        {
            var m=new Material(shader) { color=color };
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness",smooth);
            return m;
        }
        void Box(string name, Vector3 local, Vector3 scale, Material material)
        {
            var b=GameObject.CreatePrimitive(PrimitiveType.Cube);
            b.name=name;
            var c=b.GetComponent<Collider>(); c.enabled=false; Object.Destroy(c);
            b.transform.SetParent(root.transform,false);
            b.transform.localPosition=local; b.transform.localScale=scale;
            var r=b.GetComponent<MeshRenderer>();
            r.sharedMaterial=material;
            r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        void Batch(Material material)
        {
            var parts=new System.Collections.Generic.List<CombineInstance>(24);
            var originals=new System.Collections.Generic.List<GameObject>(24);
            foreach(var filter in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var renderer=filter.GetComponent<MeshRenderer>();
                if(!renderer || renderer.sharedMaterial!=material || !filter.sharedMesh) continue;
                if(!filter.sharedMesh.isReadable) return;
                originals.Add(filter.gameObject);
                parts.Add(new CombineInstance {
                    mesh=filter.sharedMesh,
                    transform=root.transform.worldToLocalMatrix*filter.transform.localToWorldMatrix
                });
            }
            if(parts.Count==0) return;
            var mesh=new Mesh { name="Cabin visual batch" };
            try { mesh.CombineMeshes(parts.ToArray(),true,true); }
            catch(System.Exception e) { Object.Destroy(mesh); Debug.LogWarning("Cabin batching fallback: "+e.Message); return; }
            combined.Add(mesh);
            var go=new GameObject("CabinBatch");
            go.transform.SetParent(root.transform,false);
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var r=go.AddComponent<MeshRenderer>(); r.sharedMaterial=material;
            r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            foreach(var original in originals) { original.SetActive(false); Object.Destroy(original); }
        }
        internal void Hide() { if(root) root.SetActive(false); }
        internal void Clear()
        {
            if(root) Object.Destroy(root);
            if(shell) Object.Destroy(shell);
            if(trim) Object.Destroy(trim);
            if(fabric) Object.Destroy(fabric);
            if(floor) Object.Destroy(floor);
            foreach(var mesh in combined) if(mesh) Object.Destroy(mesh);
            combined.Clear();
            root=null;
        }

        // Bone positioning is a visual pose only. Preserve the imported rig and
        // let its existing Animator resume on exit instead of replacing it.
        internal static void PoseSeated(Animator a, Transform visual, Transform seatFrame)
        {
            if (!a || !a.isHuman || !visual) return;
            var hips=a.GetBoneTransform(HumanBodyBones.Hips);
            if (!hips) return;
            visual.localPosition=Vector3.zero;
            visual.localRotation=Quaternion.identity;
            Vector3 f=seatFrame.forward, down=-seatFrame.up;
            AimBone(a,HumanBodyBones.LeftUpperLeg,HumanBodyBones.LeftLowerLeg,f);
            AimBone(a,HumanBodyBones.RightUpperLeg,HumanBodyBones.RightLowerLeg,f);
            AimBone(a,HumanBodyBones.LeftLowerLeg,HumanBodyBones.LeftFoot,down);
            AimBone(a,HumanBodyBones.RightLowerLeg,HumanBodyBones.RightFoot,down);
            AimBone(a,HumanBodyBones.LeftUpperArm,HumanBodyBones.LeftLowerArm,down);
            AimBone(a,HumanBodyBones.RightUpperArm,HumanBodyBones.RightLowerArm,down);
            AimBone(a,HumanBodyBones.LeftLowerArm,HumanBodyBones.LeftHand,(f+down*.38f).normalized);
            AimBone(a,HumanBodyBones.RightLowerArm,HumanBodyBones.RightHand,(f+down*.38f).normalized);
            float correction=seatFrame.position.y+.66f-hips.position.y;
            visual.localPosition+=Vector3.up*Mathf.Clamp(correction,-.85f,.25f);
        }
        static void AimBone(Animator a,HumanBodyBones proximal,HumanBodyBones distal,Vector3 direction)
        {
            Transform p=a.GetBoneTransform(proximal), d=a.GetBoneTransform(distal);
            if (!p || !d) return;
            Vector3 axis=d.position-p.position;
            if (axis.sqrMagnitude > .000001f) p.rotation=Quaternion.FromToRotation(axis,direction)*p.rotation;
        }
    }
}
