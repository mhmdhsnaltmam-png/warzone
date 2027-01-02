using System.Collections;
using UnityEngine;

namespace WarZone
{
    // Slot zero is the ship. Its control point is also the boarding destination.
    internal sealed class Fleet : MonoBehaviour
    {
        internal static Fleet Live;
        internal static readonly Vector3 Shore = new Vector3(-1093.75f,0,-1756.25f);
        // Keep the scene ship hull slightly immersed, with its entire footprint over water.
        internal static readonly Vector3 Ship = new Vector3(-1093.75f,River.Ocean-.8f,-1856.25f);
        internal static readonly Vector3[] Points = {
            Ship + new Vector3(0,16,0),
            new Vector3(-831.25f,0,881.25f), new Vector3(806.25f,0,775),
            new Vector3(650,0,-912.5f), new Vector3(-937.5f,0,-612.5f),
            new Vector3(306.25f,0,56.25f), new Vector3(-587.5f,0,375),
            new Vector3(1193.75f,0,-12.5f), new Vector3(-1060f,0,-1100f),
            new Vector3(0f,0,90f)
        };
        readonly string[] models={"aircraft_carrier","ground_launcher","truck_camo_8x8","truck_desert_8x8","truck_crane_8x8"};
        internal readonly byte[] rounds = new byte[Points.Length];
        internal readonly float[] ready = new float[Points.Length];
        internal readonly bool[] built = new bool[Points.Length];
        internal int generation;
        readonly int[] resolved=new int[Points.Length];

        internal void FinishIntercept(int slot,int shot,Vector3 point,bool hit)
        {
            if(resolved[slot]==shot+1) return;
            resolved[slot]=shot+1;
            bool watching=GameUI.Instance && GameUI.Instance.DefenceResult(slot,shot,point,hit);
            if(!hit) return;
            Fx.FleetBlast(point,true);
            if(!watching) Sfx.Play("uav_impact",point,1f,1f,.9f);
        }
        internal static bool ClearOfTrees(float x,float z)
        {
            if(Mathf.Abs(x-Shore.x)<5 && Mathf.Abs(z-Shore.z)<5) return true;
            for(int i=1;i<Points.Length;i++)
                if(Mathf.Abs(x-Points[i].x)<8 && Mathf.Abs(z-Points[i].z)<5) return true;
            return false;
        }
        internal void ResetAmmo()
        {
            if(GameUI.Instance) GameUI.Instance.EndStrikeView();
            generation++;
            System.Array.Clear(resolved,0,resolved.Length);
            for (int i=0;i<rounds.Length;i++) { rounds[i]=(byte)(i==0?20:10); ready[i]=0; }
        }
        void Awake()
        {
            Live=this;
            ResetAmmo();
            for(int i=1;i<Points.Length;i++) Points[i].y=IslandTerrainStreamer.MeshHeight(Points[i].x,Points[i].z);
        }
        internal static Vector3 Pier => Shore + Vector3.up*IslandTerrainStreamer.MeshHeight(Shore.x,Shore.z);

        IEnumerator Start()
        {
            for (int i=0;i<Points.Length;i++)
            {
                yield return null;
                int model=i==0?0:1+(i-1)%4;
                var go=GlbLoader.Spawn(models[model],i==0?160:model==1?6:11,
                    transform,i==0?Ship:Points[i],0,true,false,i==0);
                if (!go) continue;
                if(i==0)
                {
                    // The visible flight deck is 3.2 model units above the keel.
                    var deck=go.AddComponent<BoxCollider>();
                    deck.size=new Vector3(138,.4f,13);
                    deck.center=new Vector3(0,15.35f,0);
                }
                else
                {
                    var lod=go.AddComponent<LODGroup>();
                    lod.SetLODs(new[]{new LOD(.018f,go.GetComponentsInChildren<Renderer>())});
                    lod.RecalculateBounds();
                }
                built[i]=true;
            }
        }

        internal static Vector3 Building(int id)
        {
            var b=GameBootstrap.Layout[id];
            return new Vector3(b.x,IslandTerrainStreamer.MeshHeight(b.x,b.z)+1,b.z);
        }

        // Sample the relief once rather than snapping the camera over every ridge.
        static float ArcHeight(Vector3 start,Vector3 end)
        {
            float peak=180f;
            for(int i=1;i<48;i++)
            {
                float t=i/48f;
                Vector3 p=Vector3.Lerp(start,end,Mathf.SmoothStep(0,1,t));
                float margin=35*Mathf.Clamp01(6*Mathf.Min(t,1-t));
                float ground=IslandTerrainStreamer.MeshHeight(p.x,p.z);
                peak=Mathf.Max(peak,(ground+margin-p.y)/(4*t*(1-t)));
            }
            return peak;
        }

        // Both GLBs point along +Y. Centre their length on the existing flight pivot.
        internal static GameObject AttachMissile(Transform pivot,bool blue,float length)
        {
            var visual=GlbLoader.Spawn(blue?"missile_blue":"missile_black",length,
                null,Vector3.zero,0f,false,true);
            if(!visual)
            {
                Debug.LogError("Missing missile model, using fallback");
                visual=GameObject.CreatePrimitive(PrimitiveType.Capsule);
                visual.GetComponent<Collider>().enabled=false;
                visual.transform.localScale=new Vector3(.4f,length*.5f,.4f);
                visual.GetComponent<Renderer>().sharedMaterial=Gfx.Mat(blue?Color.blue:Color.black);
            }
            else visual.transform.localPosition=Vector3.down*(length*.5f);
            visual.transform.SetParent(pivot,false);
            return visual;
        }

        internal IEnumerator Fly(int slot,int target,ulong pilot,WeaponSystem weapons,bool authority,bool follow)
        {
            int epoch=generation;
            byte shot=rounds[slot];
            Vector3 start=Points[slot]+Vector3.up*5;
            Vector3 end=slot==0?Building(target):start;
            var rocket=new GameObject(slot==0?"CarrierBlue":"DefenceBlack");
            rocket.transform.position=start;
            rocket.transform.SetParent(transform,true);
            AttachMissile(rocket.transform,slot==0,3.2f);
            var viewer=follow ? GameUI.Instance : null;
            int view=viewer ? (slot==0 ? viewer.BeginStrikeView(end) : viewer.FollowDefence(slot,shot)) : 0;
            if(slot==0 && view!=0) viewer.TrackStrike(view,start,start,0);
            Fx.Ignite(start-Vector3.up*1.6f,true);
            if(view!=0) Sfx.Play2D("uav_launch",.9f);
            else Sfx.Play("uav_launch",start,.9f,1f,.8f);
            float duration=slot==0?5f:3.4f;
            float peak=slot==0 ? ArcHeight(start,end) : 25f;
            Vector3 contact=end;
            bool checkedRoof=false;
            for(float elapsed=0;elapsed<duration;elapsed+=Time.deltaTime)
            {
                if(epoch!=generation || (slot!=0 && resolved[slot]==shot+1))
                { Destroy(rocket); yield break; }
                if(slot!=0)
                {
                    if(Net.NetLobby.DronePosition(pilot,out var current)) end=current;
                    else if(authority)
                    {
                        Destroy(rocket);
                        Net.NetLobby.ResolveIntercept(pilot,(byte)slot,shot,false);
                        yield break;
                    }
                }
                float t=elapsed/duration;
                // Ease into launch and approach while preserving the five-second impact time.
                float u=Mathf.SmoothStep(0,1,t);
                if(slot==0 && !checkedRoof && t>=.90f)
                {
                    checkedRoof=true;
                    // Only the visible contact point moves to the roof. Damage stays authoritative.
                    if(Physics.Raycast(end+Vector3.up*48,Vector3.down,out var roof,48f,
                        Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore) &&
                        !roof.collider.GetComponentInParent<Health>()) contact=roof.point;
                    if(viewer && viewer.Following(view)) viewer.SetStrikeContact(contact);
                }
                Vector3 p=Vector3.Lerp(start,end,u)+Vector3.up*peak*4*t*(1-t);
                if(slot==0)
                {
                    p+=(contact-end)*Mathf.SmoothStep(0,1,Mathf.InverseLerp(.90f,1,t));
                    if(viewer && view!=0) viewer.TrackStrike(view,start,p,t);
                }
                else
                {
                    p.y=Mathf.Max(p.y,IslandTerrainStreamer.MeshHeight(p.x,p.z)+3*(1-t));
                    if(viewer && view!=0) viewer.FollowBlack(view,start,p,end,t);
                }
                Vector3 delta=p-rocket.transform.position;
                if(delta.sqrMagnitude>.00001f) rocket.transform.up=delta;
                Fx.Motor(rocket.transform.position,p,1.6f);
                rocket.transform.position=p;
                yield return null;
            }
            Destroy(rocket);
            if(epoch!=generation) yield break;
            if(slot!=0)
            {
                if(resolved[slot]==shot+1) yield break;
                if(authority) Net.NetLobby.ResolveIntercept(pilot,(byte)slot,shot,true);
                if(viewer && viewer.Following(view) && resolved[slot]!=shot+1)
                {
                    yield return new WaitForSeconds(4);
                    if(viewer && viewer.Following(view) && resolved[slot]!=shot+1) viewer.EndStrikeView();
                }
                yield break;
            }
            if(viewer && view!=0) viewer.TrackStrike(view,start,contact,1);
            if(authority && weapons) weapons.NavalImpact(end);
            if(viewer && viewer.Following(view))
            {
                yield return new WaitForSeconds(2.6f);
                if(viewer && viewer.Following(view)) viewer.EndStrikeView();
            }
        }
    }
}
