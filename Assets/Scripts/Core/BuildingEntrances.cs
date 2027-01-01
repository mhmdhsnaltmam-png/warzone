using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace WarZone
{
    // The same expansion maps the detailed building, distant shell and loot coordinates.
    // Site dimensions in Layout and WeaponCrates are the original authored metres.
    internal static class BuildingEntrances
    {
        internal const float Rise = 1.12f;
        internal static float Expansion(string key) =>
            key.StartsWith("Nb_Hangar",StringComparison.Ordinal) ? 1.10f : 1.16f;
        internal static Vector3 LayoutScale(string key)
        {
            float width = Expansion(key);
            return new Vector3(width,Rise,width);
        }
        internal static Vector3 ModelScale(string key)
        {
            float width = (key == "Bld_Tower" ? 1f : 1.08f) * Expansion(key);
            return new Vector3(width,Rise,width);
        }

        struct Entry
        {
            public Mesh surface;
            public float units;
        }
        static readonly Dictionary<string,Entry> entries = new Dictionary<string,Entry>();
        static byte[] data;

        // Called on the shared template after baked vertex lighting and before any colliders.
        // No booleans, wall detection or material imports during gameplay.
        internal static void Apply(string key, int sourceLength, List<MeshFilter> parts)
        {
            if (!key.StartsWith("Nb_",StringComparison.Ordinal) && !key.StartsWith("Bld_",StringComparison.Ordinal)) return;
            if (data == null)
            {
                var asset = Resources.Load<TextAsset>("Headlands/Entrances");
                if (!asset) throw new InvalidDataException("Missing building entrances");
                data = asset.bytes;
                Resources.UnloadAsset(asset);
            }
            using (var input = new BinaryReader(new MemoryStream(data,false)))
            {
                if (input.ReadUInt32()!=0x32445a57) throw new InvalidDataException("Entrances WZD2");
                int count = input.ReadByte();
                for (int i=0; i<count; i++)
                {
                    string name = input.ReadString();
                    int length = input.ReadInt32(), meshes = input.ReadByte(), changes = input.ReadByte();
                    int bytes = input.ReadInt32();
                    long end = input.BaseStream.Position + bytes;
                    if (bytes<0 || end>data.Length) throw new InvalidDataException(name);
                    if (name!=key) { input.BaseStream.Position=end; continue; }
                    if (length!=sourceLength || meshes!=parts.Count)
                        throw new InvalidDataException("Rebake entrances for "+name);
                    Paint(key,parts,input);
                    for (int j=0; j<changes; j++)
                        Cut(parts[input.ReadByte()].sharedMesh, input);
                    float units = input.ReadSingle();
                    int n = input.ReadUInt16(), indices = input.ReadUInt16();
                    var vertices = new Vector3[n];
                    var uv = new Vector2[n];
                    for (int j=0; j<n; j++)
                    {
                        vertices[j]=new Vector3(input.ReadSingle(),input.ReadSingle(),input.ReadSingle());
                        uv[j]=new Vector2(input.ReadSingle(),input.ReadSingle());
                    }
                    var tris = ReadTriangles(input,indices,n);
                    if (input.BaseStream.Position!=end || !(units>0f)) throw new InvalidDataException(name);
                    var surface = new Mesh { name=key+" entry", vertices=vertices, uv=uv, triangles=tris };
                    surface.RecalculateNormals();
                    surface.RecalculateTangents();
                    entries[key]=new Entry { surface=surface, units=units };
                    return;
                }
            }
            throw new InvalidDataException("Entry missing for "+key);
        }

        static Color Finish(string key)
        {
            switch (key)
            {
                case "Nb_Green": case "Nb_Garden": case "Nb_Clinic":
                case "Nb_HangarGreen": case "Bld_House2": case "Nb_Villa":
                    return new Color(.66f,.79f,.70f); // sage
                case "Nb_Blue": case "Nb_Navy": case "Bld_Office": case "Bld_Tower":
                case "Nb_HangarTeal": case "Nb_HangarGray": case "Nb_Outpost": case "Bld_House3":
                    return new Color(.62f,.76f,.85f); // coastal blue
                case "Nb_Terracotta": case "Nb_Restaurant": case "Bld_Brick":
                case "Nb_HangarRust": case "Nb_HangarRed": case "Bld_House4":
                    return new Color(.90f,.70f,.56f); // clay
                default: return new Color(.93f,.86f,.72f); // ivory
            }
        }

        static void Paint(string key, List<MeshFilter> parts, BinaryReader input)
        {
            int count=input.ReadByte();
            for (int i=0; i<count; i++)
            {
                var part=parts[input.ReadByte()];
                var mesh=part.sharedMesh;
                int n=input.ReadUInt16();
                if (mesh.vertexCount!=n) throw new InvalidDataException(key+" wall mask");
                var colors=mesh.colors32;
                if (colors.Length==0) colors=new Color32[n];
                for (int j=0; j<n; j++)
                {
                    colors[j].b=input.ReadByte();
                    colors[j].a=255;
                }
                mesh.colors32=colors;
                var material=part.GetComponent<MeshRenderer>().sharedMaterial;
                if (material && material.HasProperty("_WZInterior"))
                    material.SetColor("_WZInterior",Finish(key));
            }
        }

        static int[] ReadTriangles(BinaryReader input, int count, int vertices)
        {
            if (count<0 || count%3!=0 || count>(input.BaseStream.Length-input.BaseStream.Position)/2)
                throw new InvalidDataException("Invalid entry topology");
            var tris = new int[count];
            for (int i=0; i<count; i++)
            {
                tris[i] = input.ReadUInt16();
                if (tris[i]>=vertices) throw new InvalidDataException("Entry index");
            }
            return tris;
        }

        static void Cut(Mesh mesh, BinaryReader input)
        {
            int old = input.ReadUInt16(), originalIndices = input.ReadInt32();
            int count = input.ReadInt32(), added = input.ReadUInt16();
            if (old!=mesh.vertexCount || originalIndices!=mesh.GetIndexCount(0) || old+added>65535)
                throw new InvalidDataException("Entry geometry changed");
            if (added>0)
            {
                var v=mesh.vertices;
                var normal=mesh.normals;
                var uv=mesh.uv;
                var color=mesh.colors32;
                bool tangents=mesh.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.Tangent);
                Array.Resize(ref v,old+added);
                Array.Resize(ref normal,old+added);
                if (uv.Length!=0) Array.Resize(ref uv,old+added);
                if (color.Length!=0) Array.Resize(ref color,old+added);
                for (int i=old; i<v.Length; i++)
                {
                    int a=input.ReadUInt16(), b=input.ReadUInt16(), c=input.ReadUInt16();
                    float y=input.ReadSingle(), z=input.ReadSingle(), x=1f-y-z;
                    if (a>=old || b>=old || c>=old || !(x>=-.0001f && y>=-.0001f && z>=-.0001f))
                        throw new InvalidDataException("Entry interpolation");
                    v[i]=v[a]*x + v[b]*y + v[c]*z;
                    normal[i]=(normal[a]*x + normal[b]*y + normal[c]*z).normalized;
                    if (uv.Length!=0) uv[i]=uv[a]*x + uv[b]*y + uv[c]*z;
                    if (color.Length!=0) color[i]=(Color)color[a]*x+(Color)color[b]*y+(Color)color[c]*z;
                }
                mesh.vertices=v;
                mesh.normals=normal;
                if (uv.Length!=0) mesh.uv=uv;
                if (color.Length!=0) mesh.colors32=color;
                mesh.SetTriangles(ReadTriangles(input,count,v.Length),0,false);
                if (tangents && count>0) mesh.RecalculateTangents();
            }
            else mesh.SetTriangles(ReadTriangles(input,count,old),0,false);
        }

        // Add after measuring the original bounds. The ramp must never resize or recenter the GLB.
        internal static void Attach(string key, Transform root, float scale, bool solid)
        {
            if (!entries.TryGetValue(key,out var entry)) return;
            var go = new GameObject("Entry");
            go.transform.SetParent(root,false);
            go.transform.localScale=Vector3.one*(entry.units*scale);
            go.AddComponent<MeshFilter>().sharedMesh=entry.surface;
            var concrete=WorldSurface.Load("Concrete_Floor_Worn_001");
            go.AddComponent<MeshRenderer>().sharedMaterial=concrete ? concrete : Gfx.Mat(new Color(.54f,.51f,.45f));
            if (solid) go.AddComponent<MeshCollider>().sharedMesh=entry.surface;
        }
    }
}
