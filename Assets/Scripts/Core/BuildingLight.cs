using System;
using System.Collections.Generic;
using UnityEngine;

namespace WarZone
{
    // Vertex accessibility is baked once from the same GLBs. Each instance shares its template.
    internal static class BuildingLight
    {
        static readonly int Access = Shader.PropertyToID("_WZBuilding");
        static byte[] table;

        internal static void Apply(string key, int length, List<MeshFilter> parts)
        {
            if (!key.StartsWith("Bld_",StringComparison.Ordinal) || !BitConverter.IsLittleEndian) return;
            if (table == null)
            {
                var data = Resources.Load<TextAsset>("Real/IslandAccess");
                table = data ? data.bytes : Array.Empty<byte>();
                if (data) Resources.UnloadAsset(data);
            }
            if (table.Length < 5 || BitConverter.ToUInt32(table,0)!=0x31415A57) return;
            int p=5;
            for (int i=0; i<table[4]; i++)
            {
                if (p>=table.Length) return;
                int size=table[p++];
                if (table.Length-p < size+6) return;
                bool match = key.Length==size;
                for (int j=0; j<size && match; j++) match=key[j]==table[p+j];
                p+=size;
                int sourceLength=BitConverter.ToInt32(table,p);
                int count=BitConverter.ToUInt16(table,p+4);
                p+=6;
                if (table.Length-p < count*2) return;
                if (match && (length!=sourceLength || parts.Count!=count)) return;
                int start=p+2*count, end=start;
                for (int j=0; j<count; j++)
                {
                    int n=BitConverter.ToUInt16(table,p+2*j);
                    if (n>(table.Length-end)/2) return;
                    if (match && (!parts[j] || !parts[j].sharedMesh || parts[j].sharedMesh.vertexCount!=n)) return;
                    end+=n*2;
                }
                p=end;
                if (!match) continue;
                foreach (var part in parts)
                {
                    var mesh=part.sharedMesh;
                    var colors=new Color32[mesh.vertexCount];
                    for (int j=0; j<colors.Length; j++)
                        colors[j]=new Color32(table[start++],table[start++],0,255);
                    var view=part.GetComponent<MeshRenderer>();
                    var mat=view ? view.sharedMaterial : null;
                    if (!mat || !mat.HasProperty(Access)) continue;
                    mesh.colors32=colors;
                    mat.SetFloat(Access,1f);
                }
                return;
            }
        }
    }
}
