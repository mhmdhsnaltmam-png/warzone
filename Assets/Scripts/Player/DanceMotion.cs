using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;

namespace WarZone
{
    // Retarget the selected clip to the current outfit without replacing its controller.
    internal sealed class DanceMotion
    {
        internal const int Count = 179;
        internal static readonly string[] Labels = {
            "1", "2", "3", "4", "5", "6", "7", "8", "وضعية 9", "وضعية 10",
            "11", "12", "13", "14", "15", "16", "وضعية 17", "18", "19", "20",
            "21", "وضعية 22", "وضعية 23", "24", "25", "وضعية 26", "27", "28", "وضعية 29", "وضعية 30",
            "31", "32", "33", "وضعية 34", "وضعية 35", "36", "37", "38", "39", "40",
            "41", "42", "43", "44", "45", "46", "47", "48", "49", "50",
            "51", "52", "53", "54", "55", "56", "57", "58", "59", "60",
            "61", "62", "63", "64", "65", "66", "67", "68", "69", "70",
            "71", "72", "73", "74", "75", "76", "77", "78", "79", "80",
            "81", "82", "83", "84", "85", "86", "87", "88", "89", "90",
            "91", "92", "93", "94", "95", "96", "97", "98", "99", "100",
            "101", "102", "103", "104", "105", "106", "107", "108", "109", "110",
            "111", "112", "113", "114", "115", "116", "117", "118", "119", "120",
            "121", "122", "123", "124", "125", "126", "127", "128", "129", "130",
            "131", "132", "133", "134", "135", "136", "137", "138", "139", "140",
            "141", "142", "143", "144", "145", "146", "147", "148", "149", "150",
            "151", "152", "153", "154", "155", "156", "157", "158", "159", "160",
            "161", "162", "163", "164", "165", "166", "167", "168", "169", "170",
            "171", "172", "173", "174", "175", "176", "177", "178", "179"
        };
        Transform firstHand, secondHand;
        internal byte Id { get; private set; }
        internal uint Started { get; private set; }
        Animator target;
        Transform hips;
        Vector3 startHips;
        PlayableGraph graph;
        AnimationClipPlayable move;
        float duration;
        // Let Unity reclaim previously played clips when unused assets are unloaded.
        static readonly string[] paths = BuildPaths();
        static string[] BuildPaths()
        {
            var result = new string[Count + 1];
            for (int i = 1; i <= Count; i++) result[i] = "Dances/D" + i.ToString("D3", System.Globalization.CultureInfo.InvariantCulture);
            return result;
        }
        internal static uint Clock
        {
            get
            {
                var nm = Unity.Netcode.NetworkManager.Singleton;
                double now = nm != null && nm.IsListening ? nm.ServerTime.Time : Time.timeAsDouble;
                return unchecked((uint)(long)(now * 1000));
            }
        }

        internal bool Sample(Animator animator, byte id, uint started)
        {
            if (id == 0 || id > Count || !animator || !animator.isActiveAndEnabled || !animator.isHuman)
            {
                Stop();
                return false;
            }
            if (Id != id || target != animator || Started != started)
            {
                Stop();
                var clip = Resources.Load<AnimationClip>(paths[id]);
                if (!clip || !clip.humanMotion) return false;
                Id = id;
                Started = started;
                target = animator;
                hips = animator.GetBoneTransform(HumanBodyBones.Hips);
                if (hips) startHips = animator.transform.InverseTransformPoint(hips.position);
                duration = clip.length;
                graph = PlayableGraph.Create("Dance");
                graph.SetTimeUpdateMode(DirectorUpdateMode.Manual);
                move = AnimationClipPlayable.Create(graph, clip);
                move.SetApplyFootIK(false);
                var output = AnimationPlayableOutput.Create(graph, "Pose", animator);
                output.SetSourcePlayable(move);
                graph.Play();
                if (unchecked((int)(Clock-started))<400 && Fx.DistanceSquared(animator.transform.position)<24*24)
                {
                    Vector3 at=animator.transform.position+Vector3.up*.14f;
                    Sfx.Play("spark",at,.22f,1f,1f);
                    if (AdaptiveGraphics.ActiveQuality>=2)
                    {
                        firstHand=animator.GetBoneTransform(HumanBodyBones.LeftHand);
                        secondHand=animator.GetBoneTransform(HumanBodyBones.RightHand);
                    }
                    if (AdaptiveGraphics.ActiveQuality>0)
                        Fx.Burst(at,Vector3.up,new Color(.27f,.8f,1,.7f),new Color(1,.8f,.37f,.65f),
                            8,1.75f,.046f,.6f,.13f,38,false);
                }
            }
            if (!graph.IsValid()) return false;
            float elapsed = Mathf.Max(0, unchecked((int)(Clock - Started))) * .001f;
            if (elapsed >= (duration < .1f ? 3f : duration))
            {
                graph.Destroy();
                return false;
            }
            move.SetTime(Mathf.Min(duration, elapsed));
            // Retarget only the skeleton. Never let a clip move the model away from its actor.
            Transform model = animator.transform;
            Vector3 position = model.localPosition;
            Quaternion rotation = model.localRotation;
            Vector3 scale = model.localScale;
            graph.Evaluate(0);
            model.localScale = scale;
            model.SetLocalPositionAndRotation(position, rotation);
            if (hips)
            {
                Vector3 center = model.TransformPoint(startHips);
                Vector3 drift = hips.position - center;
                float rise = Mathf.Clamp(drift.y, -1.1f, 1.35f);
                drift.y = 0f;
                if (drift.sqrMagnitude > .81f || Mathf.Abs(hips.position.y - center.y - rise) > .001f)
                    hips.position = center + Vector3.ClampMagnitude(drift, .9f) + Vector3.up * rise;
            }
            if (firstHand && elapsed>=.12f)
            {
                if (elapsed<.4f) Fx.DanceAccent(firstHand.position,-animator.transform.right,id);
                firstHand=null;
            }
            if (secondHand && elapsed>=.4f)
            {
                if (elapsed<.68f) Fx.DanceAccent(secondHand.position,animator.transform.right,id);
                secondHand=null;
            }
            return true;
        }

        internal void Stop()
        {
            if (graph.IsValid()) graph.Destroy();
            firstHand=secondHand=null;
            hips = null;
            target = null;
            Id = 0;
        }
    }
}
