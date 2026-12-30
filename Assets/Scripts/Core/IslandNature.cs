using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WarZone
{
    // Draw groups follow the camera. Physics follows the driver even when a drone owns the view.
    internal sealed class IslandNature
    {
        struct Ledge
        {
            internal Vector3 centre, scale;
            internal Quaternion turn;
            internal Matrix4x4 matrix;
            internal int model;
            internal MeshCollider solid;
        }
        readonly Stack<MeshCollider> idle = new Stack<MeshCollider>();
        readonly Mesh[] meshes = new Mesh[4];
        readonly Matrix4x4[][] batches = new Matrix4x4[4][];
        readonly int[] counts = new int[4];
        readonly Transform parent;
        readonly Ledge[] rocks;
        readonly Material material;
        float next;

        internal IslandNature(Transform parent)
        {
            this.parent=parent;
            material=WorldSurface.Load("HeadlandSlate");
            if(!material) material=Gfx.TexturedMat(Color.white,Resources.Load<Texture2D>("Forest/slate"));
            for (int i=0;i<4;i++) meshes[i]=ModelLoader.Load("slate"+i);
            var data=Resources.Load<TextAsset>("Headlands/Talus").bytes;
            if(data.Length%20!=0) throw new System.IO.InvalidDataException("Invalid ledge stride");
            rocks=new Ledge[data.Length/20];
            for (int i=0;i<rocks.Length;i++)
            {
                int index=i*20;
                float x=System.BitConverter.ToSingle(data,index),z=System.BitConverter.ToSingle(data,index+4);
                float size=System.BitConverter.ToSingle(data,index+8);
                var p=new Vector3(x,IslandTerrainStreamer.MeshHeight(x,z)+size*.085f,z);
                var rotation=Quaternion.Euler(i%9-4,System.BitConverter.ToSingle(data,index+12),i%17-8);
                var scale=new Vector3(size,size*(.82f+.08f*(i%6)),size);
                int model=(int)System.BitConverter.ToSingle(data,index+16);
                rocks[i]=new Ledge { centre=p,turn=rotation,scale=scale,model=model,matrix=Matrix4x4.TRS(p,rotation,scale) };
                counts[model]++;
            }
            for(int i=0;i<4;i++) batches[i]=new Matrix4x4[counts[i]];
        }

        internal void Draw(Vector3 player)
        {
            if(Time.unscaledTime>=next)
            {
                next=Time.unscaledTime+.20f;
                System.Array.Clear(counts,0,4);
                Vector3 eye=CameraRig.I && CameraRig.I.cam ? CameraRig.I.cam.transform.position : player;
                for(int i=0;i<rocks.Length;i++)
                {
                    ref Ledge rock=ref rocks[i];
                    float range=180f+Mathf.Min(840f,rock.scale.x*105f);
                    if ((eye-rock.centre).sqrMagnitude<range*range)
                        batches[rock.model][counts[rock.model]++]=rock.matrix;
                    float distance=(player-rock.centre).sqrMagnitude;
                    if(!rock.solid && distance<250f*250f)
                    {
                        MeshCollider c=idle.Count>0 ? idle.Pop() : new GameObject("Slate").AddComponent<MeshCollider>();
                        c.transform.SetParent(parent,false);
                        c.transform.SetPositionAndRotation(rock.centre,rock.turn);
                        c.transform.localScale=rock.scale;
                        c.sharedMesh=meshes[rock.model];
                        c.enabled=true;
                        rock.solid=c;
                    }
                    else if(rock.solid && distance>300f*300f)
                    {
                        rock.solid.enabled=false;
                        idle.Push(rock.solid);
                        rock.solid=null;
                    }
                }
            }
            for(int i=0;i<4;i++)
            {
                if(counts[i]==0) continue;
                if(SystemInfo.supportsInstancing && material.enableInstancing && counts[i]<=1023)
                    Graphics.DrawMeshInstanced(meshes[i],0,material,batches[i],counts[i],null,
                        ShadowCastingMode.On,true,0,null,LightProbeUsage.Off);
                else
                    for(int j=0;j<counts[i];j++) Graphics.DrawMesh(meshes[i],batches[i][j],material,0);
            }
        }

        internal void Release()
        {
            foreach(var m in meshes) if(m) Object.Destroy(m);
        }
    }
}
