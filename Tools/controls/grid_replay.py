"""Exercise the actual IslandGrid.Sample cursor with deterministic sampling doubles."""
from pathlib import Path
import re,subprocess,tempfile
source=Path('Assets/Scripts/Core/IslandTerrainStreamer.cs').read_text()
start=source.index('int cursor;',source.index('sealed class IslandGrid'))
code=source[start:source.index('internal Chunk Publish',start)]
n=int(re.search(r'const int Segments = (\d+)',source)[1])
with tempfile.TemporaryDirectory() as temp:
    d=Path(temp)
    (d/'Grid.csproj').write_text('''<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup>
<OutputType>Exe</OutputType><TargetFramework>net8.0</TargetFramework><NuGetAudit>false</NuGetAudit>
</PropertyGroup></Project>''')
    (d/'Grid.cs').write_text('''using System;
class Grid {
    const int segments='''+str(n)+''', total=(segments+1)*(segments+1);
    const float CellSize=500;
    record struct Vector3(float x,float y,float z);
    Vector3 origin=new(-500f,0,500f);
    Vector3[] vertices=new Vector3[total],uv=new Vector3[total];
    int calls;
    float VertexHeight(float a,float b,int x,int z,int n) {
        if(calls++ != z*(n+1)+x) throw new Exception("duplicate or missing");
        return a+b;
    }
    Vector3 SurfaceUv(float a,float b)=>new(a,b,1);
    '''+code+'''
    static void Main(){
        Grid full=new Grid();
        if(!full.Sample(int.MaxValue)) throw new Exception();
        for(int urgent=0;urgent<=4;urgent++){
            Grid g=new Grid();
            int i=0;
            while(!g.Sample(i++>=urgent?int.MaxValue:1700)){}
            if(!g.Sample(int.MaxValue)||g.calls!=total||i>4) throw new Exception();
            for(int k=0;k<total;k++)
                if(g.vertices[k]!=full.vertices[k]||g.uv[k]!=full.uv[k]) throw new Exception();
            Console.WriteLine($"urgency={urgent}, samples={g.calls}, passes={i}, same positions and UV with doubles");
        }
    }
}''')
    subprocess.run(['dotnet','run','--project',temp],check=True)
