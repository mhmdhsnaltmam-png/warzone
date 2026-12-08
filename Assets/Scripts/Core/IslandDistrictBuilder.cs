using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace WarZone
{
    /// Populates the streamed island with six readable districts and connecting roads.
    /// Uses supplied Kit OBJ models when present; low-poly fallback keeps the world playable.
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
        readonly System.Collections.Generic.List<(GameObject root, Vector2 center, float radius)> districtRoots =
            new System.Collections.Generic.List<(GameObject, Vector2, float)>();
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
            const float renderDistance = 900f;
            float renderSqr = renderDistance * renderDistance;
            for (int i = 0; i < streamedRenderers.Count; i++)
            {
                Renderer r = streamedRenderers[i];
                if (r == null) continue;
                bool visible = (r.bounds.center - p).sqrMagnitude <= renderSqr;
                if (r.enabled != visible) r.enabled = visible;
            }
            for (int i = 0; i < districtRoots.Count; i++)
            {
                var d = districtRoots[i];
                if (d.root == null) continue;
                float range = d.radius + 760f;
                bool active = (new Vector2(p.x,p.z) - d.center).sqrMagnitude <= range * range;
                if (d.root.activeSelf != active) d.root.SetActive(active);
            }
        }

        void BuildRoadNetwork()
        {
            var roadMat = Gfx.Mat(new Color(.105f,.115f,.12f), .12f);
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
            float yaw=Mathf.Atan2(delta.x,delta.y)*Mathf.Rad2Deg;
            int pieces=Mathf.Max(1,Mathf.CeilToInt(length/34f));
            float pieceLength=length/pieces;
            for(int i=0;i<pieces;i++)
            {
                Vector2 p=Vector2.Lerp(a,b,(i+.5f)/pieces);
                float y=IslandTerrainStreamer.SampleHeight(p.x,p.y)+.16f;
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

        void BuildNature()
        {
            var rnd=new System.Random(2412);
            var leafA=Gfx.Mat(new Color(.13f,.29f,.13f),.04f);
            var leafB=Gfx.Mat(new Color(.20f,.36f,.16f),.04f);
            var rockMat=Gfx.Mat(new Color(.34f,.35f,.33f),.06f);
            int placed=0, attempts=0;
            while(placed<52 && attempts<500)
            {
                attempts++;
                float x=(float)(rnd.NextDouble()*3500.0-1750.0);
                float z=(float)(rnd.NextDouble()*3500.0-1750.0);
                float y=IslandTerrainStreamer.SampleHeight(x,z);
                if(y<1.2f || y>42f || (Mathf.Abs(x)<270f && Mathf.Abs(z)<270f)) continue;
                bool nearDistrict=false;
                for(int i=0;i<Districts.Length;i++)
                    if(Vector2.Distance(new Vector2(x,z),Districts[i].center)<Districts[i].radius*.68f){nearDistrict=true;break;}
                if(nearDistrict) continue;
                float size=2.4f+(float)rnd.NextDouble()*2.2f;
                string treeName=placed%3==0?"tree_small":"tree_large";
                GameObject treeModel=KitModels.Spawn("Buildings",treeName,size*2.2f,transform,new Vector3(x,y,z),
                    (float)rnd.NextDouble()*360f,false);
                if(treeModel!=null)
                {
                    streamedRenderers.AddRange(treeModel.GetComponentsInChildren<Renderer>(true));
                }
                else
                {
                    var tree=new GameObject("IslandTree").transform;
                    tree.SetParent(transform,false);
                    tree.position=new Vector3(x,y,z);
                    Gfx.Prim(PrimitiveType.Cylinder,tree,new Vector3(0,size*.62f,0),
                        new Vector3(.22f,size*.62f,.22f),new Color(.25f,.16f,.09f),false);
                    var crown=Gfx.Prim(PrimitiveType.Sphere,tree,new Vector3(0,size*1.55f,0),
                        new Vector3(size*1.05f,size*1.35f,size*1.05f),placed%2==0?new Color(.13f,.29f,.13f):new Color(.20f,.36f,.16f),false);
                    crown.GetComponent<Renderer>().sharedMaterial=placed%2==0?leafA:leafB;
                    streamedRenderers.AddRange(tree.GetComponentsInChildren<Renderer>(true));
                }
                placed++;
            }

            for(int i=0;i<28;i++)
            {
                float x=(float)(rnd.NextDouble()*3300.0-1650.0);
                float z=(float)(rnd.NextDouble()*3300.0-1650.0);
                float y=IslandTerrainStreamer.SampleHeight(x,z);
                if(y<.8f || y>35f) continue;
                float s=1.2f+(float)rnd.NextDouble()*3.5f;
                var rock=Gfx.Prim(PrimitiveType.Sphere,transform,new Vector3(x,y+s*.22f,z),
                    new Vector3(s*1.4f,s*.65f,s),new Color(.34f,.35f,.33f),false);
                rock.GetComponent<Renderer>().sharedMaterial=rockMat;
                streamedRenderers.Add(rock.GetComponent<Renderer>());
            }
        }

        void BuildDistrict(District district,int seed)
        {
            var rnd=new System.Random(700+seed*97);
            var root=new GameObject(district.name).transform;
            root.SetParent(transform,false);
            root.position=new Vector3(district.center.x,0,district.center.y);
            districtRoots.Add((root.gameObject,district.center,district.radius));
            var houseNames=new string[21]; for(int h=0;h<houseNames.Length;h++) houseNames[h]="house_type"+(h+1).ToString("00");
            for(int i=0;i<district.buildings;i++)
            {
                float angle=(float)rnd.NextDouble()*Mathf.PI*2f;
                float radius=Mathf.Sqrt((float)rnd.NextDouble())*district.radius;
                float x=district.center.x+Mathf.Cos(angle)*radius;
                float z=district.center.y+Mathf.Sin(angle)*radius;
                // Leave a clear road corridor through each district.
                if(Mathf.Abs(x)<22f || Mathf.Abs(z)<22f) continue;
                float y=IslandTerrainStreamer.SampleHeight(x,z);
                float size= district.name=="CentralCity" ? 22f+(float)rnd.NextDouble()*24f : 18f+(float)rnd.NextDouble()*15f;
                float yaw=(float)rnd.NextDouble()*360f;
                bool spawned=false;
                if(KitModels.Available("Buildings",houseNames[i%houseNames.Length]))
                    spawned=KitModels.Spawn("Buildings",houseNames[i%houseNames.Length],size,root,
                        new Vector3(x,y,z),yaw,true)!=null;
                if(!spawned) BuildFallback(root,x,y,z,size,district.wall,yaw,rnd);
            }
            BuildLandmark(root,district,seed);
            BuildDistrictVehicles(root,district,seed);
        }

        void BuildFallback(Transform parent,float x,float y,float z,float size,Color wall,float yaw,System.Random rnd)
        {
            float h=8f+(float)rnd.NextDouble()*(size>.30f?25f:10f);
            var building=new GameObject("Building_LowPoly").transform;
            building.SetParent(parent,false);
            building.position=new Vector3(x,y,z);
            building.rotation=Quaternion.Euler(0,yaw,0);
            var body=Gfx.Prim(PrimitiveType.Cube,building,new Vector3(0,h*.5f,0),
                new Vector3(size*.82f,h,size*.72f),wall,true,.15f);
            body.name="Facade";
            var roof=Gfx.Prim(PrimitiveType.Cube,building,new Vector3(0,h+.35f,0),
                new Vector3(size*.9f,.7f,size*.8f),new Color(.18f,.2f,.22f),false,.1f);
            roof.name="Roof";
            var glass=new Color(.12f,.2f,.25f);
            int floors=Mathf.Clamp(Mathf.FloorToInt(h/3.2f),2,8);
            for(int floor=0;floor<floors;floor++)
            {
                float fy=1.6f+floor*3.2f;
                for(int side=-1;side<=1;side+=2)
                {
                    Gfx.Prim(PrimitiveType.Cube,building,new Vector3(side*size*.414f,fy,0),
                        new Vector3(.045f,1.25f,size*.34f),glass,false);
                    Gfx.Prim(PrimitiveType.Cube,building,new Vector3(0,fy,side*size*.365f),
                        new Vector3(size*.4f,1.25f,.045f),glass,false);
                }
            }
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

        void BuildLandmark(Transform parent,District d,int seed)
        {
            float x=0f, z=0f, y=IslandTerrainStreamer.SampleHeight(d.center.x,d.center.y);
            Color accent=d.name=="MilitaryBase"?new Color(.25f,.34f,.24f):new Color(.25f,.32f,.38f);
            if(d.name=="Airport")
            {
                Gfx.Prim(PrimitiveType.Cube,parent,new Vector3(x,y+2,z),new Vector3(150,4,48),new Color(.48f,.5f,.52f),true);
                Gfx.Prim(PrimitiveType.Cube,parent,new Vector3(x+100,y+1,z-100),new Vector3(520,.18f,55),new Color(.16f,.17f,.18f),false);
            }
            else if(d.name=="Harbor")
            {
                Gfx.Prim(PrimitiveType.Cube,parent,new Vector3(x,y+1,z),new Vector3(180,2,90),new Color(.43f,.39f,.32f),true);
                for(int i=0;i<5;i++) Gfx.Prim(PrimitiveType.Cube,parent,
                    new Vector3(x-55+i*27,y+8,z-18),new Vector3(12,14,12),accent,true);
            }
            else if(d.name=="MilitaryBase")
            {
                for(int i=0;i<4;i++)
                {
                    float px=x-45+i*30;
                    Gfx.Prim(PrimitiveType.Cube,parent,new Vector3(px,y+1.5f,z),new Vector3(25,3,34),accent,true);
                    Gfx.Prim(PrimitiveType.Cube,parent,new Vector3(px,y+3.3f,z),new Vector3(26,.6f,35),new Color(.17f,.2f,.17f),false);
                }
                for(int i=0;i<8;i++)
                    Gfx.Prim(PrimitiveType.Cylinder,parent,new Vector3(x-80+i*23,y+3,z+65),new Vector3(1.3f,3,1.3f),new Color(.35f,.38f,.34f),true);
            }
            else if(d.name=="CentralCity")
            {
                Gfx.Prim(PrimitiveType.Cube,parent,new Vector3(x,y+1,z),new Vector3(30,2,30),new Color(.3f,.32f,.34f),true);
            }
            else
            {
                Gfx.Prim(PrimitiveType.Cylinder,parent,new Vector3(x,y+2,z),new Vector3(5,2,5),new Color(.65f,.58f,.42f),true);
            }
        }
    }
}
