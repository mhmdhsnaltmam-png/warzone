#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

namespace WarZone.EditorTools
{
    // Run after Prepare Phase 1 Characters. Never invokes an importer or build.
    public static class LocalRoadmapReview
    {
        [MenuItem("War Zone/Review/Validate prepared characters")]
        public static void Check()
        {
            var shader=AssetDatabase.LoadAssetAtPath<Shader>("Assets/Shaders/WarZoneLit.shader");
            if (!shader || ShaderUtil.ShaderHasError(shader))
                throw new InvalidOperationException("Inspect WarZoneLit import errors");
            CheckPrefab("PlayerSoldier");
            CheckPrefab("EnemySoldier");
            for (int i=5;i<=14;i++) CheckPrefab("Hero"+i);
        }

        static void CheckPrefab(string id)
        {
            var asset=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Resources/WarZonePhase1/"+id+".prefab");
            if (!asset) throw new InvalidOperationException("Prepare "+id);
            var actor=UnityEngine.Object.Instantiate(asset);
            try
            {
                var animator=actor.GetComponentInChildren<Animator>(true);
                if (!animator || !animator.avatar || !animator.avatar.isValid || !animator.isHuman ||
                    !animator.runtimeAnimatorController || animator.applyRootMotion)
                    throw new InvalidOperationException(id+" animator");
                animator.Rebind();
                int fingers=0;
                for(int i=0;i<30;i++)
                    if (animator.GetBoneTransform((HumanBodyBones)((int)HumanBodyBones.LeftThumbProximal+i))) fingers++;
                var skins=actor.GetComponentsInChildren<SkinnedMeshRenderer>(true);
                bool portrait=false;
                foreach (var skin in skins)
                {
                    if (!skin.sharedMesh || skin.sharedMesh.bindposes.Length!=skin.bones.Length ||
                        Array.Exists(skin.bones,b=>!b)) throw new InvalidOperationException(id+" bindposes");
                    foreach(var m in skin.sharedMaterials)
                    {
                        if (!m) throw new InvalidOperationException(id+" material");
                        var mask=m.HasProperty("_MetallicGlossMap") ? m.GetTexture("_MetallicGlossMap") : null;
                        if (mask && mask.name=="Hero9Surface") portrait=true;
                    }
                }
                if (skins.Length==0 || portrait!=(id=="Hero9")) throw new InvalidOperationException(id+" skin/mask");
                bool train=actor.GetComponent<HeroTrain>()!=null;
#if WZ_TRAIN_PREVIEW
                if (train!=(id=="Hero9")) throw new InvalidOperationException(id+" train");
#else
                if (train) throw new InvalidOperationException("Re-prepare without train preview");
#endif
                Debug.Log($"{id} fingers={fingers}/30 clips={animator.runtimeAnimatorController.animationClips.Length} skins={skins.Length} train={train}");
            }
            finally { UnityEngine.Object.DestroyImmediate(actor); }
        }
    }
}
#endif
