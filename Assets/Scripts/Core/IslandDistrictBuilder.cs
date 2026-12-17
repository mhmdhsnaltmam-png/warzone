using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace WarZone
{
    /// Island roads, parked vehicles and rocks. The old low-poly houses, landmark boxes and trees
    /// were removed on purpose; real building/tree models can be added back per district later.
    public sealed class IslandDistrictBuilder : MonoBehaviour
    {
        struct District
        {
            public string name;
            public Vector2 center;
            public int buildings;
            public float radius;
            public Color wall;
        }

        readonly System.Collections.Generic.List<Renderer> streamedRenderers = new System.Collections.Generic.List<Renderer>();
        readonly System.Collections.Generic.List<Collider> streamedColliders =
            new System.Collections.Generic.List<Collider>();
        // Road segments (ax, az, bx, bz), recorded so rocks can stay off the roads.
        readonly System.Collections.Generic.List<Vector4> roadSegs = new System.Collections.Generic.List<Vector4>();
        Transform player;
        float nextCull;

        static readonly District[] Districts =
        {
            new District { name="CentralCity", center=new Vector2(0,0), buildings=34, radius=430, wall=new Color(.62f,.65f,.68f) },
            new District { name="Airport", center=new Vector2(-1250,900), buildings=12, radius=330, wall=new Color(.72f,.72f,.66f) },
            new District { name="Harbor", center=new Vector2(1450,-1050), buildings=14, radius=300, wall=new Color(.66f,.62f,.53f) },
            new District { name="MilitaryBase", center=new Vector2(-1450,-1150), buildings=18, radius=330, wall=new Color(.42f,.48f,.39f) },
            new District { name="EastVillage", center=new Vector2(1050,1050), buildings=12, radius=270, wall=new Color(.72f,.58f,.43f) },
            new District { name="WestVillage", center=new Vector2(-950,-250), buildings=10, radius=245, wall=new Color(.68f,.62f,.52f) }
        };

        void Start()
        {
            player = GameObject.Find("Player")?.transform;
            BuildRoadNetwork();
            BuildNature();
            for (int i = 0; i < Districts.Length; i++) BuildDistrict(Districts[i], i);
            UpdateStreaming();
        }

        void Update()
        {
            if (player == null)
            {
                var found = GameObject.Find("Player");
                if (found == null) return;
                player = found.transform;
            }
            if (Time.unscaledTime < nextCull) return;
            nextCull = Time.unscaledTime + .5f;
            UpdateStreaming();
        }

        void UpdateStreaming()
        {
            if (player == null) return;
            Vector3 p = player.position;
            const float renderDistance = 760f;
            float renderSqr = renderDistance * renderDistance;
            for (int i = 0; i < streamedRenderers.Count; i++)
            {
                Renderer r = streamedRenderers[i];
                if (r == null) continue;
                bool visible = (r.transform.position - p).sqrMagnitude <= renderSqr;
                if (r.enabled != visible) r.enabled = visible;
            }
            for (int i = 0; i < streamedColliders.Count; i++)
            {
                Collider col = streamedColliders[i];
                if (col == null) continue;
                bool active = (col.transform.position - p).sqrMagnitude <= renderSqr;
                if (col.enabled != active) col.enabled = active;
            }
        }

        void BuildRoadNetwork()
        {
            var asphalt = Resources.Load<Texture2D>("Tex/road");
            var roadMat = Gfx.Mat(new Color(.105f,.115f,.12f), .12f);
            if (asphalt != null)
            {
                roadMat = Gfx.NewMat(new Color(.8f,.8f,.8f), .12f);
                roadMat.mainTexture = asphalt;
                roadMat.mainTextureScale = new Vector2(2f, 6f);
            }
            var lineMat = Gfx.Mat(new Color(.78f,.72f,.48f), .18f);
            Vector2 hub = Vector2.zero;
            for (int i = 1; i < Districts.Length; i++)
            {
                Vector2 end = Districts[i].center;
                Vector2 mid = new Vector2(end.x, 0f);
                RoadSegment(hub, mid, 13f, roadMat, lineMat);
                RoadSegment(mid, end, 13f, roadMat, lineMat);
            }
            // Main coastal ring road, split into short straight sections for mobile-friendly geometry.
            Vector2[] ring = {
                new Vector2(-1500,-1500), new Vector2(0,-1750),
                new Vector2(1500,-1500), new Vector2(1750,0),
                new Vector2(1500,1500), new Vector2(0,1750),
                new Vector2(-1500,1500), new Vector2(-1750,0)
            };
            for (int i=0;i<ring.Length;i++) RoadSegment(ring[i],ring[(i+1)%ring.Length],10f,roadMat,lineMat);
        }

        void RoadSegment(Vector2 a, Vector2 b, float width, Material road, Material marking)
        {
            Vector2 delta=b-a;
            float length=delta.magnitude;
            if(length<1f) return;
            roadSegs.Add(new Vector4(a.x,a.y,b.x,b.y));
            float yaw=Mathf.Atan2(delta.x,delta.y)*Mathf.Rad2Deg;
            int pieces=Mathf.Max(1,Mathf.CeilToInt(length/34f));
            float pieceLength=length/pieces;
            for(int i=0;i<pieces;i++)
            {
                Vector2 p=Vector2.Lerp(a,b,(i+.5f)/pieces);
                float y=(River.Distance(p.x,p.y)<20f?0f:IslandTerrainStreamer.SampleHeight(p.x,p.y))+(River.Distance(p.x,p.y)<20f?-.06f:.16f);
                var slab=Gfx.Prim(PrimitiveType.Cube,transform,new Vector3(p.x,y,p.y),
                    new Vector3(width,.2f,pieceLength+.65f),new Color(.11f,.12f,.13f),false,.1f);
                slab.transform.rotation=Quaternion.Euler(0,yaw,0);
                var sr=slab.GetComponent<Renderer>();
                if(sr!=null) { if(road!=null) sr.sharedMaterial=road; streamedRenderers.Add(sr); }
                if(i%2==0)
                {
                    var dash=Gfx.Prim(PrimitiveType.Cube,transform,new Vector3(p.x,y+.115f,p.y),
                        new Vector3(.2f,.035f,Mathf.Min(7f,pieceLength*.42f)),new Color(.82f,.75f,.48f),false);
                    dash.transform.rotation=Quaternion.Euler(0,yaw,0);
                    var dr=dash.GetComponent<Renderer>();
                    if(dr!=null) { if(marking!=null) dr.sharedMaterial=marking; streamedRenderers.Add(dr); }
                }
            }
        }

        /// Rocks live in IslandNature; the forest is streamed by ForestField.
        void BuildNature()
        {
            var avoid = new System.Collections.Generic.List<Vector3>();
            for (int i = 0; i < Districts.Length; i++)
            {
                float k = Districts[i].name == "Airport" ? 1.4f : .78f;
                avoid.Add(new Vector3(Districts[i].center.x, Districts[i].center.y, Districts[i].radius * k));
            }
            IslandNature.Build(transform, streamedRenderers, streamedColliders, roadSegs, avoid);
            gameObject.AddComponent<ForestField>();
            gameObject.AddComponent<GrassField>();
            River.BuildBridges(transform, ForestField.Roads);
        }

        /// Districts are empty now (houses and landmark boxes removed); only parked vehicles remain.
        void BuildDistrict(District district,int seed)
        {
            var root=new GameObject(district.name).transform;
            root.SetParent(transform,false);
            root.position=new Vector3(district.center.x,0,district.center.y);
            BuildDistrictVehicles(root,district,seed);
            streamedRenderers.AddRange(root.GetComponentsInChildren<Renderer>(true));
            streamedColliders.AddRange(root.GetComponentsInChildren<Collider>(true));
        }

        void BuildDistrictVehicles(Transform parent,District d,int seed)
        {
            string[] names;
            if(d.name=="Airport") names=new[]{"ambulance","firetruck","van","truck"};
            else if(d.name=="Harbor") names=new[]{"truck","delivery","van","suv"};
            else if(d.name=="MilitaryBase") names=new[]{"suv","police","truck","van"};
            else if(d.name=="CentralCity") names=new[]{"sedan","taxi","police"};
            else names=new[]{"sedan","hatchback-sports"};
            for(int i=0;i<names.Length;i++)
            {
                if(!KitModels.Available("Cars",names[i])) continue;
                float x=d.center.x+(i%2==0?-28f:28f);
                float z=d.center.y+34f+i*13f;
                float y=IslandTerrainStreamer.SampleHeight(x,z);
                KitModels.Spawn("Cars",names[i],names[i]=="truck"||names[i]=="firetruck"?6.5f:5f,
                    parent,new Vector3(x,y,z),i%2==0?90f:270f,true);
            }
        }
    }
}
