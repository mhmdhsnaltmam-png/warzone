using UnityEngine;

namespace WarZone
{
    // Curved ram-air canopy with stitched cells and suspension lines, shared by all actors.
    public sealed class ParachuteView : MonoBehaviour
    {
        static Mesh canopy;
        static Material fabric, trim;
        Transform sail;
        float inflation, flightTime;
        Vector3 previous, drift;
        void Update()
        {
            if (!sail || !sail.gameObject.activeSelf) return;
            float dt = Time.deltaTime;
            if (dt <= 0) return;
            flightTime += dt;
            Vector3 shift = transform.position - previous;
            previous = transform.position;
            shift.y = 0;
            Vector3 target = shift.sqrMagnitude < 9f ? Vector3.ClampMagnitude(shift/dt,14f) : Vector3.zero;
            drift = Vector3.Lerp(drift,target,1f-Mathf.Exp(-4.5f*dt));
            if (inflation < 1f)
            {
                inflation = Mathf.MoveTowards(inflation,1f,dt*1.45f);
                float width = Mathf.SmoothStep(.12f,1f,inflation);
                sail.localScale = new Vector3(width,Mathf.Lerp(.6f,1f,width),width);
            }
            if (Fx.DistanceSquared(transform.position) > 110f*110f) return;
            float settle = Mathf.Exp(-flightTime*3.4f)*Mathf.Sin(flightTime*8f);
            float roll = 1.6f*Mathf.Sin(flightTime*1.74f)*inflation;
            // Rotate around the harness so the suspension lines stay attached.
            Vector3 slip = transform.InverseTransformDirection(drift)*inflation;
            var sway = Quaternion.Euler(7f*settle-.43f*slip.z,0,roll+.52f*slip.x);
            var harness = Vector3.up*(1.42f*sail.localScale.y);
            sail.SetLocalPositionAndRotation(harness-sway*harness,sway);
        }

        public void Show(bool visible)
        {
            bool opening=visible && (!sail || !sail.gameObject.activeSelf);
            if (sail == null)
            {
                if (!visible) return;
                if (canopy == null) canopy = Build();
                if (fabric == null) fabric = Gfx.NewMat(new Color(.09f, .21f, .24f));
                if (trim == null) trim = Gfx.NewMat(new Color(.92f, .59f, .18f));
                sail = new GameObject("RamAir").transform;
                sail.SetParent(transform, false);
                sail.gameObject.layer = 2;
                sail.gameObject.AddComponent<MeshFilter>().sharedMesh = canopy;
                sail.gameObject.AddComponent<MeshRenderer>().sharedMaterials = new[] { fabric, trim };
            }
            if (opening) Sfx.Play("fabric",transform.position,.68f,.91f,1f);
            if (opening)
            {
                flightTime = 0;
                previous = transform.position;
                drift = Vector3.zero;
                sail.SetLocalPositionAndRotation(Vector3.zero,Quaternion.identity);
            }
            if (!visible) inflation = 0f;
            if (visible && inflation == 0f) sail.localScale = new Vector3(.12f,.65f,.12f);
            if (sail.gameObject.activeSelf != visible) sail.gameObject.SetActive(visible);
        }

        static Mesh Build()
        {
            var vertices = new System.Collections.Generic.List<Vector3>();
            var main = new System.Collections.Generic.List<int>();
            var edge = new System.Collections.Generic.List<int>();
            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, bool accent)
            {
                var indices = accent ? edge : main;
                for (int side = 0; side < 2; side++)
                {
                    int k = vertices.Count;
                    vertices.Add(a); vertices.Add(side == 0 ? b : d);
                    vertices.Add(c); vertices.Add(side == 0 ? d : b);
                    indices.Add(k); indices.Add(k+1); indices.Add(k+2);
                    indices.Add(k); indices.Add(k+2); indices.Add(k+3);
                }
            }
            Vector3 Point(int i, int j)
            {
                float x = (i - 18) / 18f, z = (j - 4) / 4f;
                float ridge = .13f * Mathf.Abs(Mathf.Sin(i * Mathf.PI / 4f));
                return new Vector3(x * 3.6f, 5.6f - x*x*1.32f - z*z*.43f + ridge,
                    z * (1.5f - x*x*.28f) - .27f*x*x);
            }
            for (int i = 0; i < 36; i++)
                for (int j = 0; j < 8; j++)
                    Quad(Point(i,j), Point(i+1,j), Point(i+1,j+1), Point(i,j+1),
                        i < 4 || i >= 32 || j == 7 || i / 4 == 4);
            for (int i = 0; i <= 36; i += 4)
                for (int j = 1; j <= 7; j += 6)
                {
                    var a = new Vector3(i < 18 ? -.24f : .24f, 1.42f, 0f);
                    var b = Point(i,j);
                    var w = Vector3.right * .009f;
                    Quad(a-w, a+w, b+w, b-w, false);
                }
            var mesh = new Mesh { name = "Nine cell glider" };
            mesh.SetVertices(vertices);
            mesh.subMeshCount = 2;
            mesh.SetTriangles(main, 0);
            mesh.SetTriangles(edge, 1);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
