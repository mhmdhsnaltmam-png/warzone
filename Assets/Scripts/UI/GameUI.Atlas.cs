using System.Collections;
using UnityEngine;
using UnityEngine.UI;

namespace WarZone
{
    public partial class GameUI
    {
        static readonly Vector2 MapCenter = Vector2.one * .5f;
        const float MiniScale = 118f / 225f;
        Texture2D relief;
        RawImage miniRelief, fullRelief;
        RectTransform smallZone;
        Sprite mapArrow, zoneLine;
        MapPanZoom mapZoom;
        readonly RectTransform[] miniVehicles = new RectTransform[TrainingCar.VehicleCount];

        RawImage ReliefLayer(Transform parent, float side)
        {
            var rt = Rt("Topography", parent, MapCenter, MapCenter, Vector2.zero, Vector2.one * side);
            var layer = rt.gameObject.AddComponent<RawImage>();
            layer.raycastTarget = false;
            layer.enabled = false;
            return layer;
        }

        // Sample the same elevation function as the island. Share a single raster between maps.
        IEnumerator DrawRelief()
        {
            const int n = 384;
            var pixels = new Color32[n*n];
            var row = new float[n];
            Color ocean = new Color32(53,86,94,255), shallows = new Color32(108,146,151,255);
            Color field = new Color32(186,162,115,255), woods = new Color32(102,115,70,255);
            Color rock = new Color32(138,124,103,255);
            float budgetStart = Time.realtimeSinceStartup;
            for (int y = 0; y < n; ++y)
            {
                float z = ((y+.5f)/n-.5f)*4000f, previous = -14f;
                for (int x = 0; x < n; ++x)
                {
                    float wx = ((x+.5f)/n-.5f)*4000f;
                    float h = IslandTerrainStreamer.NaturalHeight(wx,z);
                    float shade = Mathf.Clamp(1f + (previous - row[x]) * .08f, .72f, 1.28f);
                    previous = row[x] = h;
                    Color c;
                    if (h < River.SurfaceAt(new Vector3(wx,h,z)))
                        c = Color.Lerp(ocean, shallows, Mathf.InverseLerp(-14f, -2f, h));
                    else if (h < -.08f) c = new Color32(204,186,137,255);
                    else
                    {
                        c = Color.Lerp(field, woods, (HeadlandSurvey.Cover(wx,z)&127)/127f);
                        c = Color.Lerp(c, rock, Mathf.InverseLerp(42f,145f,h));
                        if (h > 16f && h % 10f < 1.1f) shade *= .81f;
                        c *= shade;
                        c.a = 1f;
                    }
                    pixels[y*n+x] = c;
                }
                if (Time.realtimeSinceStartup - budgetStart > .0015f)
                {
                    yield return null;
                    budgetStart = Time.realtimeSinceStartup;
                }
            }
            relief = new Texture2D(n,n,TextureFormat.RGBA32,false) { wrapMode = TextureWrapMode.Clamp };
            relief.SetPixels32(pixels);
            relief.Apply(false,true);
            miniRelief.texture = fullRelief.texture = relief;
            miniRelief.enabled = fullRelief.enabled = true;
        }

        static Sprite MapSymbol(bool arrow)
        {
            int n = arrow ? 64 : 256;
            var tex = new Texture2D(n,n,TextureFormat.RGBA32,false) { wrapMode = TextureWrapMode.Clamp };
            var pixels = new Color32[n*n];
            for (int y=0;y<n;y++)
                for (int x=0;x<n;x++)
                {
                    float a = Mathf.Abs(x+.5f-n*.5f), b = y+.5f;
                    bool fill = arrow ? a < (n-b)*.42f && b > 15f-a*.54f :
                        Mathf.Abs(Mathf.Sqrt(a*a+(b-n*.5f)*(b-n*.5f))-125f)<2f;
                    if (fill) pixels[y*n+x] = Color.white;
                }
            tex.SetPixels32(pixels);
            tex.Apply(false,true);
            return Sprite.Create(tex,new Rect(0,0,n,n),Vector2.one*.5f,100f,0,SpriteMeshType.FullRect);
        }

        void AddAtlasRoads(Transform parent, float scale)
        {
            foreach (var segment in ForestField.Roads)
            {
                var a = new Vector2(segment.x,segment.y);
                var b = new Vector2(segment.z,segment.w);
                Vector2 delta = b-a;
                var road = Rt("Road",parent,MapCenter,MapCenter,(a+b)*(.5f*scale),
                    new Vector2(delta.magnitude*scale,Mathf.Max(1.4f,11f*scale)));
                road.localRotation = Quaternion.Euler(0,0,Mathf.Atan2(delta.y,delta.x)*Mathf.Rad2Deg);
                Img(road,new Color32(224,199,146,255));
            }
        }

        void AddFootprints(Transform parent, float scale)
        {
            foreach (var building in GameBootstrap.Layout)
            {
                float span = Mathf.Clamp(building.size * BuildingEntrances.ModelScale(building.res).x * scale, 4f, 13f);
                var mark = Rt("Building",parent,MapCenter,MapCenter,new Vector2(building.x,building.z)*scale,new Vector2(span,span*.8f));
                mark.localRotation = Quaternion.Euler(0,0,-building.yaw);
                Img(mark,building.res == "Bld_Tower" ? new Color32(134,220,240,255) : new Color32(115,72,49,255));
            }
        }

        static void PositionVehicle(RectTransform dot, int i, float scale)
        {
            var car = TrainingCar.At(i);
            bool show = car != null && car.isActiveAndEnabled && car != TrainingCar.Instance && Net.NetLobby.SeatFree(i);
            if (dot.gameObject.activeSelf != show) dot.gameObject.SetActive(show);
            if (!show) return;
            Vector3 p = car.transform.position;
            dot.anchoredPosition = new Vector2(p.x,p.z)*scale;
        }

        void FreeAtlas()
        {
            if (relief) Destroy(relief);
            if (mapArrow) { Destroy(mapArrow.texture); Destroy(mapArrow); }
            if (zoneLine) { Destroy(zoneLine.texture); Destroy(zoneLine); }
        }
    }
}
