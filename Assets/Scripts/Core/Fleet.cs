using System.Collections;
using UnityEngine;

namespace WarZone
{
    // Slot zero is the ship. Its control point is also the boarding destination.
    internal sealed class Fleet : MonoBehaviour
    {
        internal static Fleet Live;
        internal static readonly Vector3 Shore = new Vector3(-1093.75f,0,-1756.25f);
        internal static readonly Vector3 Ship = new Vector3(-1093.75f,-4,-1806.25f);
        internal static readonly Vector3[] Points = {
            Ship + new Vector3(0,16,0),
            new Vector3(-831.25f,0,881.25f), new Vector3(806.25f,0,775),
            new Vector3(650,0,-912.5f), new Vector3(-937.5f,0,-612.5f),
            new Vector3(306.25f,0,56.25f), new Vector3(-587.5f,0,375),
            new Vector3(1193.75f,0,-12.5f), new Vector3(-1187.5f,0,0)
        };
        readonly string[] models={"aircraft_carrier","ground_launcher","truck_camo_8x8","truck_desert_8x8","truck_crane_8x8"};
        internal readonly byte[] rounds = new byte[Points.Length];
        internal readonly float[] ready = new float[Points.Length];
        internal readonly bool[] built = new bool[Points.Length];
        internal int generation;
        internal static bool ClearOfTrees(float x,float z)
        {
            if(Mathf.Abs(x-Shore.x)<5 && Mathf.Abs(z-Shore.z)<5) return true;
            for(int i=1;i<Points.Length;i++)
                if(Mathf.Abs(x-Points[i].x)<8 && Mathf.Abs(z-Points[i].z)<5) return true;
            return false;
        }
        internal void ResetAmmo()
        {
            generation++;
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

        internal IEnumerator Fly(int slot,int target,ulong pilot,WeaponSystem weapons,bool authority)
        {
            int epoch=generation;
            Vector3 start=Points[slot]+Vector3.up*5;
            Vector3 end=slot==0?Building(target):start;
            var rocket=GameObject.CreatePrimitive(PrimitiveType.Capsule);
            rocket.name=slot==0?"CarrierBlue":"DefenceBlack";
            rocket.GetComponent<Collider>().enabled=false;
            rocket.transform.localScale=new Vector3(.4f,1.6f,.4f);
            rocket.transform.position=start;
            rocket.transform.SetParent(transform,true);
            rocket.GetComponent<Renderer>().sharedMaterial=Gfx.Mat(slot==0?new Color(.02f,.22f,1):new Color(.03f,.03f,.04f),.55f,.4f);
            Fx.Ignite(start-Vector3.up*1.6f,true);
            Sfx.Play("uav_launch",start,.9f,1f,.8f);
            float duration=slot==0?5f:2f;
            for(float elapsed=0;elapsed<duration;elapsed+=Time.deltaTime)
            {
                if(epoch!=generation || (slot!=0 && !Net.NetLobby.DronePosition(pilot,out end)))
                { Destroy(rocket); yield break; }
                float t=elapsed/duration;
                Vector3 p=Vector3.Lerp(start,end,t)+Vector3.up*(slot==0?180:25)*4*t*(1-t);
                Vector3 delta=p-rocket.transform.position;
                if(delta.sqrMagnitude>.00001f) rocket.transform.up=delta;
                Fx.Motor(rocket.transform.position,p,1.6f);
                rocket.transform.position=p;
                yield return null;
            }
            Destroy(rocket);
            if(!authority || epoch!=generation) yield break;
            if(slot==0) { if(weapons) weapons.NavalImpact(end); }
            else Net.NetLobby.ConfirmIntercept(pilot);
        }
    }
}
