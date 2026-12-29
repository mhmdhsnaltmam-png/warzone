using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace WarZone
{
    /// Island roads and rocks. The old low-poly houses, landmark boxes and trees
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
        PlayerController controller;
        Transform player;
        internal void BindPlayer(PlayerController owner)
        {
            controller = owner;
            player = owner ? owner.transform : null;
        }

        float nextCull;
        int firstRock;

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
            BuildRoadNetwork();
            BuildNature();
            UpdateStreaming();
        }

        void Update()
        {
            if (!player) return;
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
            int tier = AdaptiveGraphics.ActiveQuality;
            float roadRange = tier >= 3 ? 1250f : tier == 2 ? 980f : renderDistance;
            float shadowRange = QualitySettings.shadowDistance + 12f;
            for (int i = 0; i < streamedRenderers.Count; i++)
            {
                Renderer r = streamedRenderers[i];
                if (r == null) continue;
                float d2 = (r.transform.position - p).sqrMagnitude;
                bool rock = i >= firstRock;
                bool visible = d2 <= (rock ? renderSqr : roadRange * roadRange);
                if (rock)
                {
                    var mode = tier >= 2 && d2 < shadowRange * shadowRange ?
                        UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
                    if (r.shadowCastingMode != mode) r.shadowCastingMode = mode;
                }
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
            var roadMat = WorldSurface.Load("Asphalt_02");
            var asphalt = roadMat ? null : Resources.Load<Texture2D>("Tex/road");
            if (asphalt)
            {
                roadMat = Gfx.NewMat(new Color(.8f,.8f,.8f), .12f);
                roadMat.mainTexture = asphalt;
                roadMat.mainTextureScale = new Vector2(2f, 6f);
            }
            var lineMat = Gfx.Mat(new Color(.78f,.72f,.48f), .18f);
            // The first entries are the existing GameBootstrap city grid.
            var roads = ForestField.Roads;
            for (int i = GameBootstrap.RoadCoords.Length*2; i < roads.Length; i++)
            {
                var r = roads[i];
                bool coastal = r.x != r.z && r.y != r.w;
                RoadSegment(new Vector2(r.x,r.y),new Vector2(r.z,r.w),coastal ? 10f : 13f,roadMat,lineMat);
            }
        }

        // Match the existing district pads. The central grid and coastal loop stay level.
        static readonly float[] PadHeights = { 0, 8, 1.5f, 6, 4, 3 };
        static float RoadHeight(Vector2 point)
        {
            for (int i=1;i<Districts.Length;i++)
                if (Districts[i].center == point) return PadHeights[i];
            return 0f;
        }

        internal static float RoadBed(float x, float z, float ground)
        {
            float nearest = 95f*95f, level = 0;
            var point = new Vector2(x,z);
            foreach (var road in ForestField.Roads)
            {
                if (x < Mathf.Min(road.x,road.z)-95 || x > Mathf.Max(road.x,road.z)+95 ||
                    z < Mathf.Min(road.y,road.w)-95 || z > Mathf.Max(road.y,road.w)+95) continue;
                var a = new Vector2(road.x,road.y);
                var b = new Vector2(road.z,road.w);
                var axis = b-a;
                float t = Mathf.Clamp01(Vector2.Dot(point-a,axis)/axis.sqrMagnitude);
                float distance = (point-a-axis*t).sqrMagnitude;
                if (distance >= nearest) continue;
                nearest = distance;
                level = Mathf.Lerp(RoadHeight(a),RoadHeight(b),t);
            }
            if (nearest >= 95f*95f || River.Distance(x,z)<13f) return ground;
            float blend = Mathf.InverseLerp(37,95,Mathf.Sqrt(nearest));
            return Mathf.SmoothStep(level,ground,blend);
        }

        void RoadSegment(Vector2 a, Vector2 b, float width, Material road, Material marking)
        {
            Vector2 delta=b-a;
            float length=delta.magnitude;
            if(length<1f) return;
            roadSegs.Add(new Vector4(a.x,a.y,b.x,b.y));
            float start = RoadHeight(a), end = RoadHeight(b);
            int pieces=Mathf.Max(1,Mathf.CeilToInt(length/34f));
            float pieceLength=length/pieces;
            for(int i=0;i<pieces;i++)
            {
                Vector2 p=Vector2.Lerp(a,b,(i+.5f)/pieces);
                float lo = Mathf.Lerp(start,end,(float)i/pieces);
                float hi = Mathf.Lerp(start,end,(float)(i+1)/pieces);
                var axis = new Vector3(delta.x/pieces,hi-lo,delta.y/pieces);
                var rotation = Quaternion.LookRotation(axis);
                var top = new Vector3(p.x,(lo+hi)*.5f+.045f,p.y);
                var up = rotation * Vector3.up;
                float overlap = width == 10f ? 4f : .02f;
                var slab=Gfx.Prim(PrimitiveType.Cube,transform,top-up*.1f,
                    new Vector3(width,.2f,axis.magnitude+overlap),new Color(.11f,.12f,.13f),true,.1f);
                slab.transform.rotation=rotation;
                streamedColliders.Add(slab.GetComponent<Collider>());
                var sr=slab.GetComponent<Renderer>();
                if(sr!=null) { if(road!=null) sr.sharedMaterial=road; streamedRenderers.Add(sr); }
                if(i%2==0)
                {
                    var dash=Gfx.Prim(PrimitiveType.Cube,transform,top+up*.015f,
                        new Vector3(.2f,.035f,Mathf.Min(7f,pieceLength*.42f)),new Color(.82f,.75f,.48f),false);
                    dash.transform.rotation=rotation;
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
            firstRock = streamedRenderers.Count;
            IslandNature.Build(transform, streamedRenderers, streamedColliders, roadSegs, avoid);
            gameObject.AddComponent<ForestField>().BindPlayer(controller);
            gameObject.AddComponent<GrassField>().BindPlayer(controller);
            River.BuildBridges(transform, ForestField.Roads);
        }
    }
}
