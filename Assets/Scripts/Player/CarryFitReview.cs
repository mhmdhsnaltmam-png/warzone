#if UNITY_EDITOR
using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace WarZone
{
    // Headless geometry checks. This is not a rendered screenshot or a network session.
    public static class CarryFitReview
    {
        static void Require(bool ok,string reason)
        {
            if(!ok) throw new System.InvalidOperationException("Attachment review: "+reason);
        }
        public static void Check()
        {
            var catalog=WeaponStats.CreateAll();
            Require(catalog.Length==32 && catalog[Arsenal.GreenIndex].GreenSight && catalog[Arsenal.GreenIndex].PrivateRifle && BackPack.Models.Length==3,"catalog changed");
            for(int b=0;b<BackPack.Models.Length;b++)
            {
                var pack=GlbLoader.Clone(BackPack.Models[b],null);
                Require(pack,BackPack.Models[b]);
                var surface=RackSurface.Pack(pack.transform,b);
                Require(surface.Samples>0 && surface.Peak>0 && surface.Peak<.5f,"pack surface "+b);
                Debug.Log($"RACK_PACK {b} peak={surface.Peak:F5} samples={surface.Samples}");
                Object.DestroyImmediate(pack);
            }
            var guns=new RackSurface[catalog.Length];
            for(int i=0;i<catalog.Length;i++)
            {
                var weapon=GunModels.Build(catalog[i],out var muzzle);
                Require(weapon && muzzle,catalog[i].model);
                var rack=guns[i]=RackSurface.Gun(weapon.transform);
                Require(rack.Samples>0 && rack.Peak>0,catalog[i].id+" contact face");
                Debug.Log($"RACK_MODEL {catalog[i].model} side={rack.Peak:F5} dragon={rack.Contact(0):F5} ice={rack.Contact(1):F5} sakura={rack.Contact(2):F5}");
                Object.DestroyImmediate(weapon);
            }
            CheckActor("PlayerSoldier",catalog,guns);
            CheckActor("EnemySoldier",catalog,guns);
            for(int i=5;i<=14;i++) CheckActor("Hero"+i,catalog,guns);
            Debug.Log($"RACK_OK actors=12 packs=3 weapons={catalog.Length}");
        }

        // Verify real pack instances, including re-fitting when changing outfits.
        static void CheckStraps(string actor, float span)
        {
            Require(span>0 && span<.4f,actor+" torso measurement");
            foreach(string key in BackPack.Models)
            {
                var pack=GlbLoader.Clone(key,null);
                Require(pack,key);
                try
                {
                    pack.transform.localScale=Vector3.one*RackSurface.BagScale;
                    var filters=pack.GetComponentsInChildren<MeshFilter>(true);
                    var sources=System.Array.ConvertAll(filters,f=>f.sharedMesh);
                    var straps=pack.AddComponent<StrapFit>();
                    straps.Fit(span>.24f ? .18f : .32f);
                    straps.Fit(span);
                    float front=0;
                    int body=0;
                    for(int i=0;i<filters.Length;i++)
                    {
                        var fitted=filters[i].sharedMesh;
                        Require(fitted && fitted!=sources[i],key+" private mesh");
                        var local=pack.transform.worldToLocalMatrix*filters[i].transform.localToWorldMatrix;
                        var before=sources[i].vertices;
                        var after=fitted.vertices;
                        Require(before.Length==after.Length,key+" topology");
                        for(int j=0;j<before.Length;j++)
                        {
                            var point=local.MultiplyPoint3x4(after[j]);
                            Require(point.sqrMagnitude<4f,key+" finite position");
                            front=Mathf.Max(front,-point.z*RackSurface.BagScale);
                            if(local.MultiplyPoint3x4(before[j]).z<.001f) continue;
                            Require((after[j]-before[j]).sqrMagnitude<1e-10f,key+" cargo moved");
                            body++;
                        }
                    }
                    Require(body>0 && front>span && front<span+.04f,actor+" "+key+" harness depth");
                    Debug.Log($"RACK_STRAPS {actor} {key} span={span:F4} front={front:F4} cargo={body}");
                }
                finally { Object.DestroyImmediate(pack); }
            }
        }

        static void CheckActor(string name,WeaponStats[] stats,RackSurface[] guns)
        {
            var frame=new GameObject(name+"Review");
            var mount=new GameObject("Rack").transform;
            mount.localScale=Vector3.one*RackSurface.GunScale;
            var graph=PlayableGraph.Create("Attachment poses");
            try
            {
                var actor=Phase1CharacterFactory.Attach(name,frame.transform,Phase1CharacterFactory.StandingHeight,out var a);
                Require(actor && a && a.isHuman,name);
                a.cullingMode=AnimatorCullingMode.AlwaysAnimate;
                a.Rebind();
                Transform Bone(HumanBodyBones b)=>a.GetBoneTransform(b);
                var chest=Bone(HumanBodyBones.Chest) ?? Bone(HumanBodyBones.Spine);
                var r=Bone(HumanBodyBones.RightUpperArm);
                var l=Bone(HumanBodyBones.LeftUpperArm);
                var hands=new PowerHands(a);
                var fit=CarryFit.Bind(frame.transform,chest,Bone(HumanBodyBones.Hips),l,r);
                Require(fit.Depth>0 && hands.LeftReach>0 && hands.RightReach>0,name+" binding");
                CheckStraps(name,fit.StrapSpan);
                var output=AnimationPlayableOutput.Create(graph,"pose",a);
                graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                graph.Play();
                float maxError=0, maxWrist=0;
                int checks=0,clips=0;
                foreach(var clip in a.runtimeAnimatorController.animationClips)
                {
                    if(!clip || clip.legacy) continue;
                    var play=AnimationClipPlayable.Create(graph,clip);
                    output.SetSourcePlayable(play);
                    clips++;
                    for(int sample=0;sample<3;sample++)
                    {
                        play.SetTime(clip.length*(.15+sample*.35));
                        graph.Evaluate(0);
                        var pose=fit.Pose(frame.transform);
                        for(int i=0;i<stats.Length;i++)
                        {
                            for(int b=-1;b<BackPack.Models.Length;b++)
                            for(int side=0;side<(b<0 ? 1 : 2);side++)
                            {
                                bool left=side==1;
                                guns[i].Place(mount,pose,b,left);
                                Vector3 relative=mount.TransformPoint(guns[i].Center)-pose.position;
                                if(b>=0)
                                {
                                    float sign=left ? -1 : 1;
                                    Require(Vector3.Dot(relative,pose.right)*sign>.05f &&
                                        Vector3.Dot(mount.forward,pose.up)*sign>.999f,"vertical side rail");
                                }
                                maxError=Mathf.Max(maxError,(relative-pose.rotation*guns[i].Offset(b,left)).magnitude);
                                checks++;
                            }
                            stats[i].GetGrips(true,out var grip,out var support);
                            var aim=frame.transform.rotation;
                            var origin=SoldierModel.HoldOrigin(r.position,l.position,hands.LeftReach,aim,stats[i],support,0);
                            float Error(Transform arm,HumanBodyBones elbow,HumanBodyBones wrist,Vector3 local,float side)
                            {
                                var hand=Bone(wrist);
                                var point=origin+aim*local;
                                SoldierModel.Grip(arm,Bone(elbow),hand,point,aim,side,hands);
                                return Vector3.Distance(hand.position,hands.WristPoint(point,aim,side));
                            }
                            maxWrist=Mathf.Max(maxWrist,Error(r,HumanBodyBones.RightLowerArm,HumanBodyBones.RightHand,grip,1));
                            maxWrist=Mathf.Max(maxWrist,Error(l,HumanBodyBones.LeftLowerArm,HumanBodyBones.LeftHand,support,-1));
                        }
                    }
                    graph.DestroyPlayable(play);
                }
                Debug.Log($"RACK_ACTOR {name} depth={fit.Depth:F4} clips={clips} placements={checks} anchorError={maxError:F6} wristResidual={maxWrist:F5}");
                Require(clips>0 && maxError<.001f && !float.IsNaN(maxWrist),name+" transform");
            }
            finally
            {
                graph.Destroy();
                Object.DestroyImmediate(mount.gameObject);
                Object.DestroyImmediate(frame);
            }
        }
    }
}
#endif
